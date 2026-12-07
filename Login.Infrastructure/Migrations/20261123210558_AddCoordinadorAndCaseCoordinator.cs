using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Login.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCoordinadorAndCaseCoordinator : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CoordinatorId",
                table: "Case",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateTable(
                name: "Coordinador",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Description = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Active = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Coordinador", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Case_CoordinatorId",
                table: "Case",
                column: "CoordinatorId");

            migrationBuilder.CreateIndex(
                name: "IX_Coordinador_Name",
                table: "Coordinador",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Case_Coordinador_CoordinatorId",
                table: "Case",
                column: "CoordinatorId",
                principalTable: "Coordinador",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Case_Coordinador_CoordinatorId",
                table: "Case");

            migrationBuilder.DropTable(
                name: "Coordinador");

            migrationBuilder.DropIndex(
                name: "IX_Case_CoordinatorId",
                table: "Case");

            migrationBuilder.DropColumn(
                name: "CoordinatorId",
                table: "Case");
        }
    }
}
