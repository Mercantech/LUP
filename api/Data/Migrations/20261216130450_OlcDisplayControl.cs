using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class OlcDisplayControl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "olc_display",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Theme = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ShowSchedule = table.Column<bool>(type: "boolean", nullable: false),
                    ShowTeachers = table.Column<bool>(type: "boolean", nullable: false),
                    ShowDeployments = table.Column<bool>(type: "boolean", nullable: false),
                    Message = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    MessageUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PageSeconds = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_olc_display", x => x.Id);
                    table.CheckConstraint("ck_olc_display_singleton", "\"Id\" = 1");
                });

            migrationBuilder.InsertData(
                table: "olc_display",
                columns: new[] { "Id", "Message", "MessageUntil", "PageSeconds", "Revision", "ShowDeployments", "ShowSchedule", "ShowTeachers", "Theme" },
                values: new object[] { 1, null, null, 15, 0L, true, true, true, "local" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "olc_display");
        }
    }
}
