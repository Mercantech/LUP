using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class HoldStandardQuestCopies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "StandardQuestId",
                table: "learning_quests",
                type: "uuid",
                nullable: true);

            // Older copies have no source ID. Link only an unambiguous exact match within the hold's plan.
            migrationBuilder.Sql("""
                WITH matches AS (
                    SELECT quest."Id" AS "QuestId", preset."Id" AS "StandardQuestId",
                        COUNT(*) OVER (PARTITION BY quest."Id") AS preset_matches,
                        COUNT(*) OVER (PARTITION BY quest."HoldId", preset."Id") AS quest_matches
                    FROM learning_quests AS quest
                    JOIN hold AS course_hold ON course_hold."Id" = quest."HoldId"
                    JOIN standard_quest_plans AS plan ON plan."TemplateSlug" = course_hold."TemplateSlug"
                    JOIN standard_quests AS preset ON preset."Id" = plan."StandardQuestId"
                        AND preset."Title" = quest."Title"
                        AND preset."Description" = quest."Description"
                        AND preset."SubmissionMode" = quest."SubmissionMode"
                        AND preset."Kind" = quest."Kind"
                        AND preset."Required" = quest."Required"
                        AND preset."RewardXp" = quest."RewardXp"
                        AND preset."RewardGold" = quest."RewardGold"
                    WHERE quest."SeriesId" IS NULL AND quest."OccurrenceDate" IS NULL
                )
                UPDATE learning_quests AS quest
                SET "StandardQuestId" = matches."StandardQuestId"
                FROM matches
                WHERE quest."Id" = matches."QuestId" AND matches.preset_matches = 1 AND matches.quest_matches = 1;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_learning_quests_HoldId_StandardQuestId",
                table: "learning_quests",
                columns: new[] { "HoldId", "StandardQuestId" },
                unique: true,
                filter: "\"StandardQuestId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_learning_quests_HoldId_StandardQuestId",
                table: "learning_quests");

            migrationBuilder.DropColumn(
                name: "StandardQuestId",
                table: "learning_quests");
        }
    }
}
