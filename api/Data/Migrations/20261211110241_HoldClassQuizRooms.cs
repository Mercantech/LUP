using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class HoldClassQuizRooms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ListedHoldId",
                table: "live_knowledge_checks",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_live_knowledge_checks_ListedHoldId_ExpiresAtUtc",
                table: "live_knowledge_checks",
                columns: new[] { "ListedHoldId", "ExpiresAtUtc" });

            migrationBuilder.AddForeignKey(
                name: "FK_live_knowledge_checks_hold_ListedHoldId",
                table: "live_knowledge_checks",
                column: "ListedHoldId",
                principalTable: "hold",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_live_knowledge_checks_hold_ListedHoldId",
                table: "live_knowledge_checks");

            migrationBuilder.DropIndex(
                name: "IX_live_knowledge_checks_ListedHoldId_ExpiresAtUtc",
                table: "live_knowledge_checks");

            migrationBuilder.DropColumn(
                name: "ListedHoldId",
                table: "live_knowledge_checks");
        }
    }
}
