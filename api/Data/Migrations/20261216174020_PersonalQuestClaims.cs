using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PersonalQuestClaims : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClaimedAtUtc",
                table: "quest_gold_awards",
                type: "timestamp with time zone",
                nullable: true,
                defaultValueSql: "CURRENT_TIMESTAMP");

            // All historical approvals already credited the wallet. Preserve
            // their original payout time and never make them claimable again.
            migrationBuilder.Sql("""
                UPDATE quest_gold_awards SET "ClaimedAtUtc" = "AwardedAtUtc";
                """);

            migrationBuilder.AddColumn<string>(
                name: "Title",
                table: "quest_gold_awards",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping outstanding receipts would silently lose the gold and
            // turn pending XP into paid XP in the old application.
            migrationBuilder.Sql("""
                DO $guard$
                BEGIN
                    IF EXISTS (SELECT 1 FROM quest_gold_awards WHERE "ClaimedAtUtc" IS NULL) THEN
                        RAISE EXCEPTION 'Cannot downgrade with outstanding quest rewards';
                    END IF;
                END $guard$;
                """);

            migrationBuilder.DropColumn(
                name: "ClaimedAtUtc",
                table: "quest_gold_awards");

            migrationBuilder.DropColumn(
                name: "Title",
                table: "quest_gold_awards");
        }
    }
}
