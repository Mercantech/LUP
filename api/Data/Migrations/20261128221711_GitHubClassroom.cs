using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GitHubClassroom : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GitHubCaptureStatus",
                table: "submission_revisions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GitHubCommitUrl",
                table: "submission_revisions",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "classroom_organizations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HoldId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherSub = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherGitHubId = table.Column<long>(type: "bigint", nullable: false),
                    OrganizationId = table.Column<long>(type: "bigint", nullable: false),
                    Login = table.Column<string>(type: "text", nullable: false),
                    ProtectedToken = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classroom_organizations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_classroom_organizations_hold_HoldId",
                        column: x => x.HoldId,
                        principalTable: "hold",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "classroom_rosters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HoldId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    MembersJson = table.Column<string>(type: "jsonb", nullable: false),
                    MemberCount = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classroom_rosters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_classroom_rosters_hold_HoldId",
                        column: x => x.HoldId,
                        principalTable: "hold",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "classroom_assignments",
                columns: table => new
                {
                    QuestId = table.Column<Guid>(type: "uuid", nullable: false),
                    BindingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Template = table.Column<string>(type: "text", nullable: true),
                    IsPrivate = table.Column<bool>(type: "boolean", nullable: false),
                    InviteToken = table.Column<string>(type: "text", nullable: false),
                    Slug = table.Column<string>(type: "text", nullable: false),
                    RosterId = table.Column<Guid>(type: "uuid", nullable: true),
                    EnforceRoster = table.Column<bool>(type: "boolean", nullable: false),
                    MaxTeamSize = table.Column<int>(type: "integer", nullable: true),
                    AllowStudentGroups = table.Column<bool>(type: "boolean", nullable: false),
                    StudentGroupSetId = table.Column<Guid>(type: "uuid", nullable: true),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classroom_assignments", x => x.QuestId);
                    table.ForeignKey(
                        name: "FK_classroom_assignments_classroom_organizations_BindingId",
                        column: x => x.BindingId,
                        principalTable: "classroom_organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_classroom_assignments_classroom_rosters_RosterId",
                        column: x => x.RosterId,
                        principalTable: "classroom_rosters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_classroom_assignments_learning_group_sets_StudentGroupSetId",
                        column: x => x.StudentGroupSetId,
                        principalTable: "learning_group_sets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_classroom_assignments_learning_quests_QuestId",
                        column: x => x.QuestId,
                        principalTable: "learning_quests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "classroom_workspaces",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    QuestId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerKey = table.Column<string>(type: "text", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedBySub = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentCreated = table.Column<bool>(type: "boolean", nullable: false),
                    RepositoryName = table.Column<string>(type: "text", nullable: false),
                    Template = table.Column<string>(type: "text", nullable: true),
                    IsPrivate = table.Column<bool>(type: "boolean", nullable: false),
                    RepositoryId = table.Column<long>(type: "bigint", nullable: true),
                    TeamId = table.Column<long>(type: "bigint", nullable: true),
                    FullName = table.Column<string>(type: "text", nullable: true),
                    Url = table.Column<string>(type: "text", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubmissionId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classroom_workspaces", x => x.Id);
                    table.ForeignKey(
                        name: "FK_classroom_workspaces_classroom_assignments_QuestId",
                        column: x => x.QuestId,
                        principalTable: "classroom_assignments",
                        principalColumn: "QuestId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_classroom_workspaces_learning_groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "learning_groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_classroom_workspaces_quest_submissions_SubmissionId",
                        column: x => x.SubmissionId,
                        principalTable: "quest_submissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "classroom_enrollments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    QuestId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserSub = table.Column<Guid>(type: "uuid", nullable: false),
                    GitHubId = table.Column<long>(type: "bigint", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classroom_enrollments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_classroom_enrollments_classroom_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "classroom_workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_classroom_assignments_BindingId",
                table: "classroom_assignments",
                column: "BindingId");

            migrationBuilder.CreateIndex(
                name: "IX_classroom_assignments_InviteToken",
                table: "classroom_assignments",
                column: "InviteToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_classroom_assignments_RosterId",
                table: "classroom_assignments",
                column: "RosterId");

            migrationBuilder.CreateIndex(
                name: "IX_classroom_assignments_Slug",
                table: "classroom_assignments",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_classroom_assignments_StudentGroupSetId",
                table: "classroom_assignments",
                column: "StudentGroupSetId");

            migrationBuilder.CreateIndex(
                name: "IX_classroom_enrollments_QuestId_UserSub",
                table: "classroom_enrollments",
                columns: new[] { "QuestId", "UserSub" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_classroom_enrollments_WorkspaceId",
                table: "classroom_enrollments",
                column: "WorkspaceId");

            migrationBuilder.CreateIndex(
                name: "IX_classroom_organizations_HoldId_TeacherSub_OrganizationId",
                table: "classroom_organizations",
                columns: new[] { "HoldId", "TeacherSub", "OrganizationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_classroom_rosters_HoldId",
                table: "classroom_rosters",
                column: "HoldId");

            migrationBuilder.CreateIndex(
                name: "IX_classroom_workspaces_GroupId",
                table: "classroom_workspaces",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_classroom_workspaces_QuestId_OwnerKey",
                table: "classroom_workspaces",
                columns: new[] { "QuestId", "OwnerKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_classroom_workspaces_SubmissionId",
                table: "classroom_workspaces",
                column: "SubmissionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "classroom_enrollments");

            migrationBuilder.DropTable(
                name: "classroom_workspaces");

            migrationBuilder.DropTable(
                name: "classroom_assignments");

            migrationBuilder.DropTable(
                name: "classroom_organizations");

            migrationBuilder.DropTable(
                name: "classroom_rosters");

            migrationBuilder.DropColumn(
                name: "GitHubCaptureStatus",
                table: "submission_revisions");

            migrationBuilder.DropColumn(
                name: "GitHubCommitUrl",
                table: "submission_revisions");
        }
    }
}
