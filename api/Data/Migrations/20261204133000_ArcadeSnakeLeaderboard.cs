using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    public partial class ArcadeSnakeLeaderboard : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "arcade_snake_runs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Seed = table.Column<long>(type: "bigint", nullable: false),
                    RulesVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PublishedProfileSub = table.Column<Guid>(type: "uuid", nullable: true),
                    Score = table.Column<int>(type: "integer", nullable: true),
                    DurationMs = table.Column<long>(type: "bigint", nullable: true),
                    Won = table.Column<bool>(type: "boolean", nullable: true),
                    ReplayHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_arcade_snake_runs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_arcade_snake_runs_profile_names_PublishedProfileSub",
                        column: x => x.PublishedProfileSub,
                        principalTable: "profile_names",
                        principalColumn: "UserSub",
                        onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(name: "IX_arcade_snake_runs_UserSub_CreatedAtUtc", table: "arcade_snake_runs", columns: new[] { "UserSub", "CreatedAtUtc" });
            migrationBuilder.CreateIndex(name: "IX_arcade_snake_runs_RulesVersion_Score_Won_DurationMs", table: "arcade_snake_runs", columns: new[] { "RulesVersion", "Score", "Won", "DurationMs" });
            migrationBuilder.CreateIndex(name: "IX_arcade_snake_runs_PublishedProfileSub", table: "arcade_snake_runs", column: "PublishedProfileSub");
        }

        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "arcade_snake_runs");
    }
}
