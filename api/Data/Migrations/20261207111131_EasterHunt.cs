using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class EasterHunt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "easter_hunt_players",
                columns: table => new
                {
                    UserSub = table.Column<Guid>(type: "uuid", nullable: false),
                    ActiveEncounterId = table.Column<Guid>(type: "uuid", nullable: true),
                    NextSpawnAtUnixSeconds = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_easter_hunt_players", x => x.UserSub);
                });

            migrationBuilder.CreateTable(
                name: "easter_hunt_encounters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Month = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    Rarity = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Points = table.Column<int>(type: "integer", nullable: false),
                    IssuedAtUnixSeconds = table.Column<long>(type: "bigint", nullable: false),
                    ExpiresAtUnixSeconds = table.Column<long>(type: "bigint", nullable: false),
                    ClaimedAtUnixSeconds = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_easter_hunt_encounters", x => x.Id);
                    table.CheckConstraint("CK_easter_hunt_value", "(\"Rarity\" = 'common' AND \"Points\" = 1) OR (\"Rarity\" = 'rare' AND \"Points\" = 3) OR (\"Rarity\" = 'epic' AND \"Points\" = 8) OR (\"Rarity\" = 'golden' AND \"Points\" = 20)");
                    table.ForeignKey(
                        name: "FK_easter_hunt_encounters_easter_hunt_players_UserSub",
                        column: x => x.UserSub,
                        principalTable: "easter_hunt_players",
                        principalColumn: "UserSub",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_easter_hunt_encounters_Month_ClaimedAtUnixSeconds",
                table: "easter_hunt_encounters",
                columns: new[] { "Month", "ClaimedAtUnixSeconds" });

            migrationBuilder.CreateIndex(
                name: "IX_easter_hunt_encounters_UserSub_Month_ClaimedAtUnixSeconds",
                table: "easter_hunt_encounters",
                columns: new[] { "UserSub", "Month", "ClaimedAtUnixSeconds" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "easter_hunt_encounters");

            migrationBuilder.DropTable(
                name: "easter_hunt_players");
        }
    }
}
