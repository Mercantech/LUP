using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class OlcPanelLayout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DeploymentCount",
                table: "olc_display",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<string>(
                name: "LayoutJson",
                table: "olc_display",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScheduleCount",
                table: "olc_display",
                type: "integer",
                nullable: false,
                defaultValue: 6);

            migrationBuilder.AddColumn<bool>(
                name: "ShowCommitMessages",
                table: "olc_display",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeploymentCount",
                table: "olc_display");

            migrationBuilder.DropColumn(
                name: "LayoutJson",
                table: "olc_display");

            migrationBuilder.DropColumn(
                name: "ScheduleCount",
                table: "olc_display");

            migrationBuilder.DropColumn(
                name: "ShowCommitMessages",
                table: "olc_display");
        }
    }
}
