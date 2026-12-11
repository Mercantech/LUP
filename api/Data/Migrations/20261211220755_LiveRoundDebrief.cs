using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LiveRoundDebrief : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PreviousPollRoundId",
                table: "live_course_rounds",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RevealAtUtc",
                table: "live_course_rounds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Answered",
                table: "live_course_entries",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PreviousPollRoundId",
                table: "live_course_rounds");

            migrationBuilder.DropColumn(
                name: "RevealAtUtc",
                table: "live_course_rounds");

            migrationBuilder.DropColumn(
                name: "Answered",
                table: "live_course_entries");
        }
    }
}
