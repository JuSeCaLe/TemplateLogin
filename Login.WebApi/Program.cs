using Login.Infrastructure.Data.Identity;
using Login.Infrastructure.Model;
using Login.Infrastructure.Model.Parametros;
using Login.Infrastructure.Services;
using Login.WebApi.Seeding;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// Sin efecto si se corre como consola (dev); si el proceso lo lanza el SCM
// de Windows (instalación local vía Servicio de Windows), lo hace correr
// correctamente como servicio en vez de fallar al no tener consola.
builder.Host.UseWindowsService();

var corsAllowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Value?.
    Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    ?? Array.Empty<string>();
var connectionString = builder.Configuration.GetConnectionString("DefaultConection");
// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Login API", Version = "v1" });

    //  Define Bearer token auth
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Ingresa: Bearer {tu_token}"
    });

    // Aplica Bearer a las operaciones
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

builder.Services.AddDbContext<DataContext>(options =>
    options.UseMySql(
        connectionString,
        new MariaDbServerVersion(new Version(10, 6, 20)),
        mysqlOptions =>
        {
            mysqlOptions.MigrationsAssembly("Login.Infrastructure");
            mysqlOptions.EnableRetryOnFailure(
                maxRetryCount: 5,
                maxRetryDelay: TimeSpan.FromSeconds(10),
                errorNumbersToAdd: null);
        }));
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(
        policy => policy
            .WithOrigins(corsAllowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            // Sin esto el frontend no puede leer el nombre de archivo
            // sugerido (memoriales, export a Excel) en peticiones cross-origin.
            .WithExposedHeaders("Content-Disposition"));
});
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).
    AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                System.Text.Encoding.UTF8.GetBytes(
                    builder.Configuration["Jwt:Key"] ?? string.Empty
                )
            ),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization();
builder.Services
    .AddIdentityCore<AppUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<AppRole>()
    .AddEntityFrameworkStores<DataContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddScoped<DemandanteAuthService>();

builder.Services.Configure<GoogleDriveOptions>(builder.Configuration.GetSection("GoogleDrive"));
// Scoped (no Singleton): ahora depende de DataContext, que es Scoped.
builder.Services.AddScoped<GoogleDriveService>();
builder.Services.AddMemoryCache();

builder.Services.AddSingleton<MemorialGenerationService>();


var app = builder.Build();

// Configure the HTTP request pipeline.
//if (app.Environment.IsDevelopment())
//{
    app.UseSwagger();
    app.UseSwaggerUI();
//}

// Sirve el build de Angular (wwwroot) cuando existe — instalación local vía
// Servicio de Windows, un solo proceso para API + frontend. No afecta el
// despliegue normal (API + Static Web App separados): sin wwwroot poblado,
// estas líneas simplemente no encuentran nada que servir.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseRouting();
app.UseCors();
// Sin redirección forzada a HTTPS: la instalación local escucha solo en
// http://localhost (ver appsettings.Production.json), sin certificado.
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Fallback SPA: cualquier ruta que no sea /api/* ni un archivo estático
// (ej. /cases/5/edit recargada con F5) sirve index.html y Angular Router
// toma el control. Si no hay wwwroot poblado, MapFallbackToFile no interfiere.
app.MapFallbackToFile("index.html");

// Migraciones y seed corren DESPUÉS de que el host ya le avisó "Running" a
// Windows (ApplicationStarted), no antes de app.Run() como estaba antes. Si
// esto corre antes y se demora (antivirus escaneando el publish
// self-contained la primera vez que arranca, latencia a la base remota,
// etc.), el Service Control Manager mata el servicio con el error 1053
// ("no respondió a tiempo") — el límite por defecto son ~30s, y ya pasó en
// instalaciones reales en varios equipos.
app.Lifetime.ApplicationStarted.Register(() => _ = RunStartupTasksAsync(app.Services));

app.Run();

static async Task RunStartupTasksAsync(IServiceProvider services)
{
    using var scope = services.CreateScope();

    try
    {
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<AppRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        await db.Database.MigrateAsync();

        string[] roles = ["r-admin", "r-user"];

        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new AppRole
                {
                    Name = role,
                    Description = role == "r-admin" ? "Administrador del sistema" : "Usuario estándar",
                    Active = true,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        // Demandantes = roles marcados IsDemandante. Un usuario con uno de estos
        // roles solo ve/crea casos de ese demandante (ver CasesController).
        string[] demandanteRoles = ["Bancolombia", "BBVA", "Davivienda"];

        foreach (var name in demandanteRoles)
        {
            if (!await roleManager.RoleExistsAsync(name))
            {
                await roleManager.CreateAsync(new AppRole
                {
                    Name = name,
                    Description = $"Demandante: {name}",
                    Active = true,
                    IsDemandante = true,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        var adminEmail = "admin@abogapp.com";
        var adminPassword = "Admin123!";
        var adminFirstName = "admin";
        var adminLastName = "abogapp";

        var adminUser = await userManager.FindByEmailAsync(adminEmail);
        if (adminUser == null)
        {
            adminUser = new AppUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                FirstName = adminFirstName,
                LastName = adminLastName,
                EmailConfirmed = true,
                Active = true,
                CreatedAt = DateTime.UtcNow
            };

            var result = await userManager.CreateAsync(adminUser, adminPassword);
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(adminUser, "r-admin");
            }
        }

        var userEmail = "user@abogapp.com";
        var userPassword = "User123!";
        var userFirstName = "user";
        var userLastName = "abogapp";

        var normalUser = await userManager.FindByEmailAsync(userEmail);
        if (normalUser == null)
        {
            normalUser = new AppUser
            {
                UserName = userEmail,
                Email = userEmail,
                FirstName = userFirstName,
                LastName = userLastName,
                EmailConfirmed = true,
                Active = true,
                CreatedAt = DateTime.UtcNow
            };

            var result = await userManager.CreateAsync(normalUser, userPassword);
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(normalUser, "r-user");
            }
        }

        string[] obligationTypes = ["PAGARE", "CONTRATO", "LETRA"];
        foreach (var name in obligationTypes)
        {
            var exists = await db.TiposObligacion.AnyAsync(x => x.Name.ToLower() == name.ToLower());
            if (!exists)
            {
                db.TiposObligacion.Add(new TipoObligacion
                {
                    Name = name,
                    Description = name,
                    Active = true,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        string[] processTypes =
        [
            "EJECUTIVO SINGULAR",
            "EJECUTIVO HIPOTECARIO",
            "EJECUTIVO MIXTO",
            "EJECUTIVO PRENDARIO",
            "RESTITUCIÓN",
            "LEASING"
        ];

        foreach (var name in processTypes)
        {
            var exists = await db.TiposProceso.AnyAsync(x => x.Name.ToLower() == name.ToLower());
            if (!exists)
            {
                db.TiposProceso.Add(new TipoProceso
                {
                    Name = name,
                    Description = name,
                    Active = true,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        string[] courts =
        [
            "Juzgado 01 Civil Municipal",
            "Juzgado 10 Civil del Circuito"
        ];

        foreach (var name in courts)
        {
            var exists = await db.Juzgado.AnyAsync(x => x.Name.ToLower() == name.ToLower());
            if (!exists)
            {
                db.Juzgado.Add(new Juzgado
                {
                    Name = name,
                    Description = name,
                    City = name.Contains("Municipal") ? "Bogotá" : "Medellín",
                    Active = true,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        await db.SaveChangesAsync();

        // Un usuario demo por cada rol-demandante, para poder probar el filtrado
        // por rol (ver CasesController.AuthorizedQuery). "demandante@abogapp.com"
        // se conserva tal cual para Bancolombia por compatibilidad con logins ya
        // existentes; los demás siguen el patrón demandante.{rol}@abogapp.com.
        var demandanteUserPassword = "Demandante123!";

        foreach (var name in demandanteRoles)
        {
            var demandanteUserEmail = name == "Bancolombia"
                ? "demandante@abogapp.com"
                : $"demandante.{name.ToLowerInvariant()}@abogapp.com";

            if (await userManager.FindByEmailAsync(demandanteUserEmail) is null)
            {
                var demandanteUser = new AppUser
                {
                    UserName = demandanteUserEmail,
                    Email = demandanteUserEmail,
                    FirstName = "Usuario",
                    LastName = name,
                    EmailConfirmed = true,
                    Active = true,
                    CreatedAt = DateTime.UtcNow
                };

                var result = await userManager.CreateAsync(demandanteUser, demandanteUserPassword);
                if (result.Succeeded)
                {
                    await userManager.AddToRoleAsync(demandanteUser, name);
                }
            }
        }

        await CatalogSeeder.SeedAsync(db);
        await CatalogSeeder.EnsureInsolvenciaUpdatesAsync(db);

        // Plantillas de memoriales heredadas de antes del módulo admin
        // (Templates/Memoriales + MemorialGenerationService): se siembran o
        // se les completa el contenido en BD una sola vez, leyendo el
        // archivo del disco. De acá en adelante, crear/reemplazar plantillas
        // se hace desde el módulo admin (MemorialTemplatesController), que
        // guarda el .docx directo en la base de datos — no en esta carpeta.
        var templatesDir = Path.Combine(AppContext.BaseDirectory, "Templates", "Memoriales");
        (string FileName, string Name)[] legacyMemorialTemplates =
        [
            ("ACEPTA CURADURIA.docx", "Acepta curaduría"),
            ("APORTO AVALUO COMERCIAL.docx", "Aporto avalúo comercial"),
            ("APORTO LIQUIDACION DE CREDITO.docx", "Aporto liquidación de crédito"),
            ("MEMORIAL SEGUIR ADELANTE SINGULAR .docx", "Memorial seguir adelante (singular)"),
            ("MODELO.docx", "Modelo genérico"),
            ("REPORTE TITULOS JUDICIALES.docx", "Reporte títulos judiciales"),
            ("SOLICITO DAR TRAMITE .docx", "Solicito dar trámite"),
            ("SOLICITO DEVOLUCION DESPACHO COMISORIO.docx", "Solicito devolución despacho comisorio"),
            ("SOLICITO EMBARGO BILLETERAS.docx", "Solicito embargo billeteras digitales"),
            ("SOLICITO EMBARGO COOPERATIVAS.docx", "Solicito embargo cooperativas"),
            ("SOLICITO EMBARGO VEHICULO.docx", "Solicito embargo vehículo"),
            ("SOLICITO FECHA REMATE.docx", "Solicito fecha de remate"),
            ("SOLICITO LIBRAR MANDAMIENTO Y RADICADO.docx", "Solicito librar mandamiento y radicado"),
            ("SOLICITO REPROGRAMAR AUDIENCIA.docx", "Solicito reprogramar audiencia"),
            ("SOLICITO TERMINACION PAGO TOTAL.docx", "Solicito terminación por pago total"),
            ("SUBSANACION DEMANDA.docx", "Subsanación de demanda"),
            ("TERMINACIÓN POR NORMALIZACIÓN.docx", "Terminación por normalización"),
        ];

        foreach (var (fileName, name) in legacyMemorialTemplates)
        {
            var existing = await db.MemorialTemplates.FirstOrDefaultAsync(x => x.FileName == fileName);
            var path = Path.Combine(templatesDir, fileName);
            var hasFile = File.Exists(path);

            if (existing is null)
            {
                if (!hasFile) continue; // instalación nueva sin esa plantilla heredada, nada que sembrar

                var content = await File.ReadAllBytesAsync(path);
                db.MemorialTemplates.Add(new MemorialTemplate
                {
                    Name = name,
                    FileName = fileName,
                    Content = content,
                    DetectedPlaceholders = string.Join(", ", MemorialGenerationService.ExtractPlaceholders(content)),
                    Active = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });
            }
            else if ((existing.Content is null || existing.Content.Length == 0) && hasFile)
            {
                // Backfill: la fila ya existía (de una instalación anterior
                // a este módulo) pero todavía sin el contenido en BD.
                var content = await File.ReadAllBytesAsync(path);
                existing.Content = content;
                existing.DetectedPlaceholders = string.Join(", ", MemorialGenerationService.ExtractPlaceholders(content));
                existing.UpdatedAt = DateTime.UtcNow;
            }
        }
        await db.SaveChangesAsync();
    }
    catch (Exception ex)
    {
        // Para un servicio de Windows, Console.WriteLine no se ve en ningún
        // lado (sin consola adjunta) — queda además en un archivo junto al
        // ejecutable para poder diagnosticar sin tener que ir al Visor de
        // eventos a adivinar.
        var entry = $"[{DateTime.UtcNow:O}] Startup/seed error:{Environment.NewLine}{ex}{Environment.NewLine}{new string('-', 80)}{Environment.NewLine}";
        Console.WriteLine(entry);
        try
        {
            await File.AppendAllTextAsync(Path.Combine(AppContext.BaseDirectory, "startup-errors.log"), entry);
        }
        catch
        {
            // si ni el log se puede escribir, no hay más que hacer acá
        }
    }
}