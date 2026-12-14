using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProjectHoldTeachers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project_hold_teachers",
                columns: table => new
                {
                    HoldId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherSub = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_hold_teachers", x => new { x.HoldId, x.TeacherSub });
                    table.ForeignKey(
                        name: "FK_project_hold_teachers_hold_HoldId",
                        column: x => x.HoldId,
                        principalTable: "hold",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $protect$
                BEGIN
                    IF EXISTS (SELECT 1 FROM project_hold_teachers) THEN
                        RAISE EXCEPTION 'Bevar medundervisernes adgang ved tilbagerulning.';
                    END IF;
                END $protect$;
                """);
            migrationBuilder.DropTable(
                name: "project_hold_teachers");
        }
    }
}
