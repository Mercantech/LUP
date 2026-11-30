using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class BadgeProofAndGameDesignQuests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_learning_quests_HoldId",
                table: "learning_quests");

            migrationBuilder.AddColumn<int>(
                name: "GameDesignSlot",
                table: "learning_quests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ShareToken",
                table: "account_badges",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SharedName",
                table: "account_badges",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_learning_quests_HoldId_GameDesignSlot",
                table: "learning_quests",
                columns: new[] { "HoldId", "GameDesignSlot" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_account_badges_ShareToken",
                table: "account_badges",
                column: "ShareToken",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_learning_quests_HoldId_GameDesignSlot",
                table: "learning_quests");

            migrationBuilder.DropIndex(
                name: "IX_account_badges_ShareToken",
                table: "account_badges");

            migrationBuilder.DropColumn(
                name: "GameDesignSlot",
                table: "learning_quests");

            migrationBuilder.DropColumn(
                name: "ShareToken",
                table: "account_badges");

            migrationBuilder.DropColumn(
                name: "SharedName",
                table: "account_badges");

            migrationBuilder.CreateIndex(
                name: "IX_learning_quests_HoldId",
                table: "learning_quests",
                column: "HoldId");
        }
    }
}
