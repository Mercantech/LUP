using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GroupProjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_notebook_documents_notebook_documents_ParentPageId",
                table: "notebook_documents");

            migrationBuilder.DropForeignKey(
                name: "FK_notebook_documents_notebooks_NotebookId",
                table: "notebook_documents");

            migrationBuilder.AddColumn<bool>(
                name: "AutomaticProjectVideo",
                table: "submission_feedback",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ProjectVideo",
                table: "standard_quests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerSub",
                table: "notebooks",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "ProjectAccessHash",
                table: "notebooks",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectId",
                table: "notebooks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ProjectMemberLeft",
                table: "notebook_documents",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectMembershipId",
                table: "notebook_documents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ProjectVideo",
                table: "learning_quests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "group_projects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    HoldId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Imported = table.Column<bool>(type: "boolean", nullable: false),
                    GitPaused = table.Column<bool>(type: "boolean", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_projects", x => x.Id);
                    table.CheckConstraint("CK_project_group", "\"Id\" = \"GroupId\"");
                    table.ForeignKey(
                        name: "FK_group_projects_hold_HoldId",
                        column: x => x.HoldId,
                        principalTable: "hold",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_group_projects_learning_groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "learning_groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_git_policies",
                columns: table => new
                {
                    HoldId = table.Column<Guid>(type: "uuid", nullable: false),
                    BindingId = table.Column<Guid>(type: "uuid", nullable: false),
                    AllowEmpty = table.Column<bool>(type: "boolean", nullable: false),
                    Paused = table.Column<bool>(type: "boolean", nullable: false),
                    AutoProvision = table.Column<bool>(type: "boolean", nullable: false),
                    TemplatesJson = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_git_policies", x => x.HoldId);
                    table.ForeignKey(
                        name: "FK_project_git_policies_classroom_organizations_BindingId",
                        column: x => x.BindingId,
                        principalTable: "classroom_organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_git_policies_hold_HoldId",
                        column: x => x.HoldId,
                        principalTable: "hold",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_hold_drafts",
                columns: table => new
                {
                    TeacherSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_hold_drafts", x => x.TeacherSub);
                });

            migrationBuilder.CreateTable(
                name: "project_hold_settings",
                columns: table => new
                {
                    HoldId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Fingerprint = table.Column<string>(type: "text", nullable: false),
                    ClassName = table.Column<string>(type: "text", nullable: false),
                    TitlePattern = table.Column<string>(type: "text", nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DefaultCourseId = table.Column<Guid>(type: "uuid", nullable: true),
                    AllowEmpty = table.Column<bool>(type: "boolean", nullable: false),
                    Templates = table.Column<string>(type: "text", nullable: false),
                    AutomationPaused = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_hold_settings", x => x.HoldId);
                    table.ForeignKey(
                        name: "FK_project_hold_settings_hold_HoldId",
                        column: x => x.HoldId,
                        principalTable: "hold",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_import_log",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherSub = table.Column<Guid>(type: "uuid", nullable: false),
                    HoldId = table.Column<Guid>(type: "uuid", nullable: false),
                    ImportedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Created = table.Column<int>(type: "integer", nullable: false),
                    Reused = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_import_log", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "project_notebook_revisions",
                columns: table => new
                {
                    PageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    SavedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ContributorsJson = table.Column<string>(type: "text", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_notebook_revisions", x => new { x.PageId, x.Revision });
                    table.ForeignKey(
                        name: "FK_project_notebook_revisions_notebook_documents_PageId",
                        column: x => x.PageId,
                        principalTable: "notebook_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "group_project_courses",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    CourseId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_project_courses", x => new { x.ProjectId, x.CourseId });
                    table.ForeignKey(
                        name: "FK_group_project_courses_group_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "group_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_group_project_courses_teaching_courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "teaching_courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_media_receipts",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    UploadId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileAssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    UploadedBySub = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    QuestId = table.Column<Guid>(type: "uuid", nullable: true),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ParticipantsJson = table.Column<string>(type: "text", nullable: false),
                    RuleJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_media_receipts", x => new { x.ProjectId, x.UploadId });
                    table.ForeignKey(
                        name: "FK_project_media_receipts_group_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "group_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_repositories",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    BindingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Error = table.Column<string>(type: "text", nullable: true),
                    Template = table.Column<string>(type: "text", nullable: true),
                    RepositoryId = table.Column<long>(type: "bigint", nullable: true),
                    FullName = table.Column<string>(type: "text", nullable: true),
                    Url = table.Column<string>(type: "text", nullable: true),
                    DefaultBranch = table.Column<string>(type: "text", nullable: true),
                    TeamId = table.Column<long>(type: "bigint", nullable: true),
                    CheckedUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    ReadmeStatus = table.Column<string>(type: "text", nullable: false),
                    ReadmeSha = table.Column<string>(type: "text", nullable: true),
                    ReadmeText = table.Column<string>(type: "text", nullable: true),
                    ReadmeAuthor = table.Column<string>(type: "text", nullable: true),
                    ReadmeChangedUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReadmeCheckedUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PullRequestUrl = table.Column<string>(type: "text", nullable: true),
                    PullRequestNumber = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_repositories", x => x.ProjectId);
                    table.ForeignKey(
                        name: "FK_project_repositories_classroom_organizations_BindingId",
                        column: x => x.BindingId,
                        principalTable: "classroom_organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_repositories_group_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "group_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_media_versions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    UploadId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileAssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    QuestId = table.Column<Guid>(type: "uuid", nullable: true),
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    RewardXp = table.Column<int>(type: "integer", nullable: false),
                    RewardGold = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_media_versions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_media_versions_file_assets_FileAssetId",
                        column: x => x.FileAssetId,
                        principalTable: "file_assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_media_versions_learning_quests_QuestId",
                        column: x => x.QuestId,
                        principalTable: "learning_quests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_media_versions_project_media_receipts_ProjectId_Upl~",
                        columns: x => new { x.ProjectId, x.UploadId },
                        principalTable: "project_media_receipts",
                        principalColumns: new[] { "ProjectId", "UploadId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_media_versions_submission_revisions_RevisionId",
                        column: x => x.RevisionId,
                        principalTable: "submission_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_git_grants",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserSub = table.Column<Guid>(type: "uuid", nullable: false),
                    GitHubId = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_git_grants", x => new { x.ProjectId, x.UserSub });
                    table.ForeignKey(
                        name: "FK_project_git_grants_project_repositories_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "project_repositories",
                        principalColumn: "ProjectId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_notebooks_ProjectId",
                table: "notebooks",
                column: "ProjectId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_notebooks_scope",
                table: "notebooks",
                sql: "(\"OwnerSub\" IS NULL) <> (\"ProjectId\" IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_notebook_documents_NotebookId_ProjectMembershipId",
                table: "notebook_documents",
                columns: new[] { "NotebookId", "ProjectMembershipId" },
                unique: true,
                filter: "\"ProjectMembershipId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_notebook_project_home",
                table: "notebook_documents",
                column: "NotebookId",
                unique: true,
                filter: "\"Kind\" = 'project'");

            migrationBuilder.CreateIndex(
                name: "IX_group_project_courses_CourseId",
                table: "group_project_courses",
                column: "CourseId");

            migrationBuilder.CreateIndex(
                name: "IX_group_projects_GroupId",
                table: "group_projects",
                column: "GroupId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_group_projects_HoldId",
                table: "group_projects",
                column: "HoldId");

            migrationBuilder.CreateIndex(
                name: "IX_project_git_policies_BindingId",
                table: "project_git_policies",
                column: "BindingId");

            migrationBuilder.CreateIndex(
                name: "IX_project_hold_settings_TeacherSub_RequestId",
                table: "project_hold_settings",
                columns: new[] { "TeacherSub", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_import_log_HoldId",
                table: "project_import_log",
                column: "HoldId");

            migrationBuilder.CreateIndex(
                name: "IX_project_media_receipts_FileAssetId",
                table: "project_media_receipts",
                column: "FileAssetId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_media_receipts_State",
                table: "project_media_receipts",
                column: "State");

            migrationBuilder.CreateIndex(
                name: "IX_project_media_versions_FileAssetId",
                table: "project_media_versions",
                column: "FileAssetId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_media_versions_ProjectId_Kind_Version",
                table: "project_media_versions",
                columns: new[] { "ProjectId", "Kind", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_media_versions_ProjectId_UploadId",
                table: "project_media_versions",
                columns: new[] { "ProjectId", "UploadId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_media_versions_QuestId",
                table: "project_media_versions",
                column: "QuestId");

            migrationBuilder.CreateIndex(
                name: "IX_project_media_versions_RevisionId",
                table: "project_media_versions",
                column: "RevisionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_repositories_BindingId",
                table: "project_repositories",
                column: "BindingId");

            migrationBuilder.CreateIndex(
                name: "IX_project_repositories_RepositoryId",
                table: "project_repositories",
                column: "RepositoryId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_notebook_documents_notebook_documents_ParentPageId",
                table: "notebook_documents",
                column: "ParentPageId",
                principalTable: "notebook_documents",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_notebook_documents_notebooks_NotebookId",
                table: "notebook_documents",
                column: "NotebookId",
                principalTable: "notebooks",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_notebooks_group_projects_ProjectId",
                table: "notebooks",
                column: "ProjectId",
                principalTable: "group_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A project notebook has no personal owner. Never fabricate one or drop project history.
            migrationBuilder.Sql("""
                DO $protect$
                BEGIN
                    IF EXISTS (SELECT 1 FROM group_projects)
                       OR EXISTS (SELECT 1 FROM project_hold_settings)
                       OR EXISTS (SELECT 1 FROM project_hold_drafts)
                       OR EXISTS (SELECT 1 FROM project_git_policies)
                       OR EXISTS (SELECT 1 FROM project_import_log)
                       OR EXISTS (SELECT 1 FROM learning_quests WHERE "ProjectVideo")
                       OR EXISTS (SELECT 1 FROM standard_quests WHERE "ProjectVideo") THEN
                        RAISE EXCEPTION 'Projektdata findes. Sæt automatik på pause og bevar projekttabellerne.';
                    END IF;
                END $protect$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_notebook_documents_notebook_documents_ParentPageId",
                table: "notebook_documents");

            migrationBuilder.DropForeignKey(
                name: "FK_notebook_documents_notebooks_NotebookId",
                table: "notebook_documents");

            migrationBuilder.DropForeignKey(
                name: "FK_notebooks_group_projects_ProjectId",
                table: "notebooks");

            migrationBuilder.DropTable(
                name: "group_project_courses");

            migrationBuilder.DropTable(
                name: "project_git_grants");

            migrationBuilder.DropTable(
                name: "project_git_policies");

            migrationBuilder.DropTable(
                name: "project_hold_drafts");

            migrationBuilder.DropTable(
                name: "project_hold_settings");

            migrationBuilder.DropTable(
                name: "project_import_log");

            migrationBuilder.DropTable(
                name: "project_media_versions");

            migrationBuilder.DropTable(
                name: "project_notebook_revisions");

            migrationBuilder.DropTable(
                name: "project_repositories");

            migrationBuilder.DropTable(
                name: "project_media_receipts");

            migrationBuilder.DropTable(
                name: "group_projects");

            migrationBuilder.DropIndex(
                name: "IX_notebooks_ProjectId",
                table: "notebooks");

            migrationBuilder.DropCheckConstraint(
                name: "CK_notebooks_scope",
                table: "notebooks");

            migrationBuilder.DropIndex(
                name: "IX_notebook_documents_NotebookId_ProjectMembershipId",
                table: "notebook_documents");

            migrationBuilder.DropIndex(
                name: "UX_notebook_project_home",
                table: "notebook_documents");

            migrationBuilder.DropColumn(
                name: "AutomaticProjectVideo",
                table: "submission_feedback");

            migrationBuilder.DropColumn(
                name: "ProjectVideo",
                table: "standard_quests");

            migrationBuilder.DropColumn(
                name: "ProjectAccessHash",
                table: "notebooks");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "notebooks");

            migrationBuilder.DropColumn(
                name: "ProjectMemberLeft",
                table: "notebook_documents");

            migrationBuilder.DropColumn(
                name: "ProjectMembershipId",
                table: "notebook_documents");

            migrationBuilder.DropColumn(
                name: "ProjectVideo",
                table: "learning_quests");

            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerSub",
                table: "notebooks",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_notebook_documents_notebook_documents_ParentPageId",
                table: "notebook_documents",
                column: "ParentPageId",
                principalTable: "notebook_documents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_notebook_documents_notebooks_NotebookId",
                table: "notebook_documents",
                column: "NotebookId",
                principalTable: "notebooks",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
