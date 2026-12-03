using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class QuestExperienceAndGold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RewardGold",
                table: "standard_quests",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<int>(
                name: "RewardXp",
                table: "standard_quests",
                type: "integer",
                nullable: false,
                defaultValue: 100);

            migrationBuilder.AddColumn<int>(
                name: "Xp",
                table: "quest_gold_awards",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RewardGold",
                table: "learning_quests",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<int>(
                name: "RewardXp",
                table: "learning_quests",
                type: "integer",
                nullable: false,
                defaultValue: 100);

            migrationBuilder.AddCheckConstraint(
                name: "CK_standard_quests_rewards",
                table: "standard_quests",
                sql: " \"RewardXp\" > 0 AND \"RewardGold\" > 0 ");

            migrationBuilder.AddCheckConstraint(
                name: "CK_quest_gold_awards_xp",
                table: "quest_gold_awards",
                sql: "\"Xp\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_learning_quests_rewards",
                table: "learning_quests",
                sql: " \"RewardXp\" > 0 AND \"RewardGold\" > 0 ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_standard_quests_rewards",
                table: "standard_quests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_quest_gold_awards_xp",
                table: "quest_gold_awards");

            migrationBuilder.DropCheckConstraint(
                name: "CK_learning_quests_rewards",
                table: "learning_quests");

            migrationBuilder.DropColumn(
                name: "RewardGold",
                table: "standard_quests");

            migrationBuilder.DropColumn(
                name: "RewardXp",
                table: "standard_quests");

            migrationBuilder.DropColumn(
                name: "Xp",
                table: "quest_gold_awards");

            migrationBuilder.DropColumn(
                name: "RewardGold",
                table: "learning_quests");

            migrationBuilder.DropColumn(
                name: "RewardXp",
                table: "learning_quests");
        }
    }
}
