using Login.Infrastructure.Model;
using Login.Infrastructure.Model.Common;
using Login.Infrastructure.Model.Parametros;
using Login.WebApi.Controllers.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Login.WebApi.Controllers;

// Lectura abierta a cualquier usuario autenticado: un usuario con el
// rol-demandante "Davivienda" necesita este catálogo para elegir coordinador
// al crear un caso de restitución (ver case-create.ts), aunque no administre
// el catálogo. Solo r-admin puede crear/editar/eliminar coordinadores — la
// paramétrica en sí (pantalla de Seguridad/Paramétricas) es exclusiva de
// administrador (ver sidebar.html y parametrics.routing.module.ts).
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CoordinadoresController : ControllerBase
{
    private readonly DataContext _db;
    public CoordinadoresController(DataContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ParametricDto>>> GetAll()
        => Ok(await _db.Coordinadores
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new ParametricDto(x.Id, x.Name, x.Description, x.Active, x.CreatedAt))
            .ToListAsync());

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ParametricDto>> GetById(Guid id)
    {
        var x = await _db.Coordinadores.FindAsync(id);
        if (x is null) return NotFound();
        return Ok(new ParametricDto(x.Id, x.Name, x.Description, x.Active, x.CreatedAt));
    }

    [HttpPost]
    [Authorize(Roles = "r-admin")]
    public async Task<ActionResult<ParametricDto>> Create(CreateParametricRequest req)
    {
        var name = req.Name.Trim();
        if (await _db.Coordinadores.AnyAsync(x => x.Name.ToLower() == name.ToLower()))
            return Conflict(new { message = "Ya existe un registro con ese nombre" });

        var entity = new Coordinador
        {
            Name = name,
            Description = req.Description?.Trim(),
            Active = req.Active,
            CreatedAt = DateTime.UtcNow
        };

        _db.Coordinadores.Add(entity);
        await _db.SaveChangesAsync();

        return Ok(new ParametricDto(entity.Id, entity.Name, entity.Description, entity.Active, entity.CreatedAt));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "r-admin")]
    public async Task<IActionResult> Update(Guid id, UpdateParametricRequest req)
    {
        var entity = await _db.Coordinadores.FindAsync(id);
        if (entity is null) return NotFound();

        var name = req.Name.Trim();
        if (await _db.Coordinadores.AnyAsync(x => x.Id != id && x.Name.ToLower() == name.ToLower()))
            return Conflict(new { message = "Ya existe un registro con ese nombre" });

        entity.Name = name;
        entity.Description = req.Description?.Trim();
        entity.Active = req.Active;

        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPatch("{id:guid}/toggle-active")]
    [Authorize(Roles = "r-admin")]
    public async Task<IActionResult> ToggleActive(Guid id)
    {
        var entity = await _db.Coordinadores.FindAsync(id);
        if (entity is null) return NotFound();

        entity.Active = !entity.Active;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "r-admin")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var entity = await _db.Coordinadores.FindAsync(id);
        if (entity is null) return NotFound();

        _db.Coordinadores.Remove(entity);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
