using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class TeacherProjectSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ReadmeByTeacher",
                table: "project_repositories",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TeacherName",
                table: "project_media_receipts",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AttachmentId",
                table: "notebook_comments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "project_git_interventions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    PullRequestNumber = table.Column<int>(type: "integer", nullable: true),
                    RequestedUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConfirmedUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_git_interventions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_git_interventions_project_repositories_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "project_repositories",
                        principalColumn: "ProjectId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_log_feedback",
                columns: table => new
                {
                    PageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherSub = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    EntryVersion = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_log_feedback", x => new { x.PageId, x.Day, x.TeacherSub, x.RequestId });
                    table.ForeignKey(
                        name: "FK_project_log_feedback_project_log_entries_PageId_Day",
                        columns: x => new { x.PageId, x.Day },
                        principalTable: "project_log_entries",
                        principalColumns: new[] { "PageId", "Day" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_notebook_comments_AttachmentId",
                table: "notebook_comments",
                column: "AttachmentId");

            migrationBuilder.CreateIndex(
                name: "IX_project_git_interventions_ProjectId_ContentHash",
                table: "project_git_interventions",
                columns: new[] { "ProjectId", "ContentHash" });

            migrationBuilder.AddForeignKey(
                name: "FK_notebook_comments_notebook_assets_AttachmentId",
                table: "notebook_comments",
                column: "AttachmentId",
                principalTable: "notebook_assets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReadmeByTeacher",
                table: "project_repositories");

            migrationBuilder.DropForeignKey(
                name: "FK_notebook_comments_notebook_assets_AttachmentId",
                table: "notebook_comments");

            migrationBuilder.DropTable(
                name: "project_git_interventions");

            migrationBuilder.DropTable(
                name: "project_log_feedback");

            migrationBuilder.DropIndex(
                name: "IX_notebook_comments_AttachmentId",
                table: "notebook_comments");

            migrationBuilder.DropColumn(
                name: "TeacherName",
                table: "project_media_receipts");

            migrationBuilder.DropColumn(
                name: "AttachmentId",
                table: "notebook_comments");
        }
    }
}
