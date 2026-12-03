using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class StandardQuestPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "standard_quest_plans",
                columns: table => new
                {
                    StandardQuestId = table.Column<Guid>(type: "uuid", nullable: false),
                    TemplateSlug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_standard_quest_plans", x => new { x.StandardQuestId, x.TemplateSlug });
                    table.ForeignKey(
                        name: "FK_standard_quest_plans_standard_quests_StandardQuestId",
                        column: x => x.StandardQuestId,
                        principalTable: "standard_quests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_standard_quest_plans_TemplateSlug",
                table: "standard_quest_plans",
                column: "TemplateSlug");

            migrationBuilder.Sql("""
                INSERT INTO standard_quest_plans ("StandardQuestId", "TemplateSlug")
                SELECT "Id", "TemplateSlug" FROM standard_quests;
                """);

            migrationBuilder.DropIndex(
                name: "IX_standard_quests_TemplateSlug",
                table: "standard_quests");

            migrationBuilder.DropColumn(
                name: "TemplateSlug",
                table: "standard_quests");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TemplateSlug",
                table: "standard_quests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            // The previous schema stored one quest row for each plan.
            migrationBuilder.Sql("""
                UPDATE standard_quests AS quest
                SET "TemplateSlug" = (
                    SELECT MIN(plan."TemplateSlug")
                    FROM standard_quest_plans AS plan
                    WHERE plan."StandardQuestId" = quest."Id"
                );

                INSERT INTO standard_quests
                    ("Id", "Title", "Description", "SubmissionMode", "Kind", "Required", "Version", "TemplateSlug")
                SELECT gen_random_uuid(), quest."Title", quest."Description", quest."SubmissionMode",
                    quest."Kind", quest."Required", quest."Version", plan."TemplateSlug"
                FROM standard_quest_plans AS plan
                JOIN standard_quests AS quest ON quest."Id" = plan."StandardQuestId"
                WHERE plan."TemplateSlug" <> quest."TemplateSlug";
                """);

            migrationBuilder.AlterColumn<string>(
                name: "TemplateSlug",
                table: "standard_quests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.DropTable(
                name: "standard_quest_plans");

            migrationBuilder.CreateIndex(
                name: "IX_standard_quests_TemplateSlug",
                table: "standard_quests",
                column: "TemplateSlug");
        }
    }
}
