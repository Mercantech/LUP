using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    public partial class ArcadeGameLeaderboards : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "arcade_game_runs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Game = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Seed = table.Column<long>(type: "bigint", nullable: false),
                    RulesVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PublishedProfileSub = table.Column<Guid>(type: "uuid", nullable: true),
                    Score = table.Column<int>(type: "integer", nullable: true),
                    DurationMs = table.Column<long>(type: "bigint", nullable: true),
                    Level = table.Column<int>(type: "integer", nullable: true),
                    ReplayHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_arcade_game_runs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_arcade_game_runs_profile_names_PublishedProfileSub",
                        column: x => x.PublishedProfileSub,
                        principalTable: "profile_names",
                        principalColumn: "UserSub",
                        onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(name: "IX_arcade_game_runs_UserSub_Game_CreatedAtUtc", table: "arcade_game_runs", columns: new[] { "UserSub", "Game", "CreatedAtUtc" });
            migrationBuilder.CreateIndex(name: "IX_arcade_game_runs_Game_RulesVersion_Score_DurationMs", table: "arcade_game_runs", columns: new[] { "Game", "RulesVersion", "Score", "DurationMs" });
            migrationBuilder.CreateIndex(name: "IX_arcade_game_runs_PublishedProfileSub", table: "arcade_game_runs", column: "PublishedProfileSub");
        }

        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "arcade_game_runs");
    }
}
