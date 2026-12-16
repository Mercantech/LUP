using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AutomaticProjectQuests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutomaticProjectQuest",
                table: "submission_feedback",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ReadmeBaselineSha",
                table: "project_repositories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProjectMinWords",
                table: "learning_quests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProjectRequirement",
                table: "learning_quests",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ProjectRuleEnabled",
                table: "learning_quests",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProjectRuleVersion",
                table: "learning_quests",
                type: "integer",
                nullable: true);

            // A README pulled by the server has no student author. The award service
            // credits the roster rather than minting a badge for the system identity.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION lup_submission_badge() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."SubmittedBySub" = '00000000-0000-0000-0000-000000000000'::uuid THEN
                        RETURN NEW;
                    END IF;
                    PERFORM lup_record_badge(NEW."SubmittedBySub", 'first-submission', 'Du afleverede dit arbejde på en quest.', NEW."SubmittedAtUtc");
                    RETURN NEW;
                END;
                $$;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_learning_quests_HoldId_ProjectRequirement",
                table: "learning_quests",
                columns: new[] { "HoldId", "ProjectRequirement" },
                unique: true,
                filter: "\"ProjectRequirement\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION lup_submission_badge() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    PERFORM lup_record_badge(NEW."SubmittedBySub", 'first-submission', 'Du afleverede dit arbejde på en quest.', NEW."SubmittedAtUtc");
                    RETURN NEW;
                END;
                $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_learning_quests_HoldId_ProjectRequirement",
                table: "learning_quests");

            migrationBuilder.DropColumn(
                name: "AutomaticProjectQuest",
                table: "submission_feedback");

            migrationBuilder.DropColumn(
                name: "ReadmeBaselineSha",
                table: "project_repositories");

            migrationBuilder.DropColumn(
                name: "ProjectMinWords",
                table: "learning_quests");

            migrationBuilder.DropColumn(
                name: "ProjectRequirement",
                table: "learning_quests");

            migrationBuilder.DropColumn(
                name: "ProjectRuleEnabled",
                table: "learning_quests");

            migrationBuilder.DropColumn(
                name: "ProjectRuleVersion",
                table: "learning_quests");
        }
    }
}
