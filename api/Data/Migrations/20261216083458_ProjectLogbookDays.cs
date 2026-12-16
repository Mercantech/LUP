using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProjectLogbookDays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_learning_quests_HoldId_ProjectRequirement",
                table: "learning_quests");

            migrationBuilder.AddColumn<Guid>(
                name: "LogbookProjectId",
                table: "learning_quests",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "project_log_entries",
                columns: table => new
                {
                    PageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    AuthorSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Text = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    QuestId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_log_entries", x => new { x.PageId, x.Day });
                    table.ForeignKey(
                        name: "FK_project_log_entries_learning_quests_QuestId",
                        column: x => x.QuestId,
                        principalTable: "learning_quests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_log_entries_notebook_documents_PageId",
                        column: x => x.PageId,
                        principalTable: "notebook_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_learning_quests_HoldId_ProjectRequirement",
                table: "learning_quests",
                columns: new[] { "HoldId", "ProjectRequirement" },
                unique: true,
                filter: "\"ProjectRequirement\" IS NOT NULL AND \"LogbookProjectId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_learning_quests_LogbookProjectId_OccurrenceDate",
                table: "learning_quests",
                columns: new[] { "LogbookProjectId", "OccurrenceDate" },
                unique: true,
                filter: "\"LogbookProjectId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_project_log_entries_AuthorSub",
                table: "project_log_entries",
                column: "AuthorSub");

            migrationBuilder.CreateIndex(
                name: "IX_project_log_entries_QuestId",
                table: "project_log_entries",
                column: "QuestId");

            migrationBuilder.AddForeignKey(
                name: "FK_learning_quests_group_projects_LogbookProjectId",
                table: "learning_quests",
                column: "LogbookProjectId",
                principalTable: "group_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_learning_quests_group_projects_LogbookProjectId",
                table: "learning_quests");

            migrationBuilder.DropTable(
                name: "project_log_entries");

            migrationBuilder.DropIndex(
                name: "IX_learning_quests_HoldId_ProjectRequirement",
                table: "learning_quests");

            migrationBuilder.DropIndex(
                name: "IX_learning_quests_LogbookProjectId_OccurrenceDate",
                table: "learning_quests");

            // The previous model supports only one rule of each kind per hold.
            // Retire dated tasks without deleting the original submissions or rewards.
            migrationBuilder.Sql("""
                UPDATE learning_quests
                   SET "ProjectRequirement" = NULL, "Published" = FALSE
                 WHERE "LogbookProjectId" IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "LogbookProjectId",
                table: "learning_quests");

            migrationBuilder.CreateIndex(
                name: "IX_learning_quests_HoldId_ProjectRequirement",
                table: "learning_quests",
                columns: new[] { "HoldId", "ProjectRequirement" },
                unique: true,
                filter: "\"ProjectRequirement\" IS NOT NULL");
        }
    }
}
