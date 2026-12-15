using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CtfPlatform : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ctf_challenges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorSub = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrentNumber = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_challenges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ctf_events",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    StartsAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TeamMode = table.Column<bool>(type: "boolean", nullable: false),
                    Formation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MinTeamSize = table.Column<int>(type: "integer", nullable: false),
                    MaxTeamSize = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_events", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ctf_exclusions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserSub = table.Column<Guid>(type: "uuid", nullable: false),
                    ChallengeId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_exclusions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ctf_lab_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    LifetimeMinutes = table.Column<int>(type: "integer", nullable: false),
                    ExtensionMinutes = table.Column<int>(type: "integer", nullable: false),
                    WarningMinutes = table.Column<int>(type: "integer", nullable: false),
                    BackupMinutes = table.Column<int>(type: "integer", nullable: false),
                    CompetitionDays = table.Column<int>(type: "integer", nullable: false),
                    PracticeDays = table.Column<int>(type: "integer", nullable: false),
                    Capacity = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_lab_settings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ctf_lab_versions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    GitHubCommit = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    ArchiveSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    RequestedDomains = table.Column<string>(type: "text", nullable: false),
                    ApprovedDomains = table.Column<string>(type: "text", nullable: false),
                    ImageDigest = table.Column<string>(type: "character varying(71)", maxLength: 71, nullable: true),
                    Feedback = table.Column<string>(type: "text", nullable: true),
                    SubmittedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReviewedBySub = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_lab_versions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ctf_profiles",
                columns: table => new
                {
                    UserSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Alias = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    AliasKey = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    RealName = table.Column<string>(type: "text", nullable: false),
                    Hidden = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_profiles", x => x.UserSub);
                });

            migrationBuilder.CreateTable(
                name: "ctf_workshop_assets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    ContentType = table.Column<string>(type: "text", nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_workshop_assets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ctf_versions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ChallengeId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorSub = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Approved = table.Column<bool>(type: "boolean", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ReviewerSub = table.Column<Guid>(type: "uuid", nullable: true),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Category = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Hint = table.Column<string>(type: "text", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Link = table.Column<string>(type: "text", nullable: false),
                    LabVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    LabWeb = table.Column<bool>(type: "boolean", nullable: false),
                    LabTerminal = table.Column<bool>(type: "boolean", nullable: false),
                    StartPoints = table.Column<int>(type: "integer", nullable: false),
                    MinPoints = table.Column<int>(type: "integer", nullable: false),
                    Drop = table.Column<int>(type: "integer", nullable: false),
                    FlagCount = table.Column<int>(type: "integer", nullable: false),
                    Dynamic = table.Column<bool>(type: "boolean", nullable: false),
                    Template = table.Column<string>(type: "text", nullable: false),
                    FlagsJson = table.Column<string>(type: "text", nullable: false),
                    Seed = table.Column<string>(type: "text", nullable: false),
                    AssetsJson = table.Column<string>(type: "text", nullable: false),
                    ContentHash = table.Column<string>(type: "text", nullable: false),
                    TesterSub = table.Column<Guid>(type: "uuid", nullable: true),
                    VerifiedJson = table.Column<string>(type: "text", nullable: false),
                    TestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Feedback = table.Column<string>(type: "text", nullable: false),
                    NoticeRead = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_versions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ctf_versions_ctf_challenges_ChallengeId",
                        column: x => x.ChallengeId,
                        principalTable: "ctf_challenges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ctf_teams",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    NameKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    SourceGroupId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_teams", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ctf_teams_ctf_events_EventId",
                        column: x => x.EventId,
                        principalTable: "ctf_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ctf_lab_sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActivityId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedBySub = table.Column<Guid>(type: "uuid", nullable: false),
                    LabVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastActivityUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ExpiresUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeadlineUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SavedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NextAttemptUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SaveFailed = table.Column<bool>(type: "boolean", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_lab_sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ctf_lab_sessions_ctf_lab_versions_LabVersionId",
                        column: x => x.LabVersionId,
                        principalTable: "ctf_lab_versions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ctf_activities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChallengeId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AwardCount = table.Column<int>(type: "integer", nullable: false),
                    FrozenPoints = table.Column<int>(type: "integer", nullable: true),
                    ReleasedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SourceActivityId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_activities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ctf_activities_ctf_events_EventId",
                        column: x => x.EventId,
                        principalTable: "ctf_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ctf_activities_ctf_versions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "ctf_versions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ctf_event_members",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserSub = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: true),
                    JoinedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LeftAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    JoinedBySub = table.Column<Guid>(type: "uuid", nullable: false),
                    LeftBySub = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_event_members", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ctf_event_members_ctf_events_EventId",
                        column: x => x.EventId,
                        principalTable: "ctf_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ctf_event_members_ctf_teams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "ctf_teams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ctf_progress",
                columns: table => new
                {
                    ActivityId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChallengeId = table.Column<Guid>(type: "uuid", nullable: false),
                    FoundJson = table.Column<string>(type: "text", nullable: false),
                    Found = table.Column<int>(type: "integer", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Points = table.Column<int>(type: "integer", nullable: false),
                    Personal = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ctf_progress", x => new { x.ActivityId, x.OwnerId });
                    table.ForeignKey(
                        name: "FK_ctf_progress_ctf_activities_ActivityId",
                        column: x => x.ActivityId,
                        principalTable: "ctf_activities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "ctf_lab_settings",
                columns: new[] { "Id", "BackupMinutes", "Capacity", "CompetitionDays", "ExtensionMinutes", "LifetimeMinutes", "PracticeDays", "WarningMinutes" },
                values: new object[] { 1, 1, 100, 30, 30, 60, 90, 10 });

            migrationBuilder.CreateIndex(
                name: "IX_ctf_activities_ChallengeId",
                table: "ctf_activities",
                column: "ChallengeId",
                unique: true,
                filter: "\"EventId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ctf_activities_EventId_ChallengeId",
                table: "ctf_activities",
                columns: new[] { "EventId", "ChallengeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ctf_activities_VersionId",
                table: "ctf_activities",
                column: "VersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ctf_challenges_AuthorSub_UpdatedAtUtc",
                table: "ctf_challenges",
                columns: new[] { "AuthorSub", "UpdatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ctf_event_members_EventId_UserSub",
                table: "ctf_event_members",
                columns: new[] { "EventId", "UserSub" },
                unique: true,
                filter: "\"LeftAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ctf_event_members_TeamId_UserSub",
                table: "ctf_event_members",
                columns: new[] { "TeamId", "UserSub" });

            migrationBuilder.CreateIndex(
                name: "IX_ctf_event_members_UserSub_LeftAtUtc",
                table: "ctf_event_members",
                columns: new[] { "UserSub", "LeftAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ctf_events_StartsAtUtc",
                table: "ctf_events",
                column: "StartsAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ctf_exclusions_ChallengeId_UserSub",
                table: "ctf_exclusions",
                columns: new[] { "ChallengeId", "UserSub" });

            migrationBuilder.CreateIndex(
                name: "IX_ctf_lab_sessions_Kind_ActivityId_OwnerId",
                table: "ctf_lab_sessions",
                columns: new[] { "Kind", "ActivityId", "OwnerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ctf_lab_sessions_LabVersionId",
                table: "ctf_lab_sessions",
                column: "LabVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ctf_lab_sessions_OwnerId",
                table: "ctf_lab_sessions",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_ctf_lab_sessions_SessionId",
                table: "ctf_lab_sessions",
                column: "SessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ctf_lab_sessions_State_RequestedUtc",
                table: "ctf_lab_sessions",
                columns: new[] { "State", "RequestedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ctf_lab_versions_OwnerSub",
                table: "ctf_lab_versions",
                column: "OwnerSub");

            migrationBuilder.CreateIndex(
                name: "IX_ctf_lab_versions_State_SubmittedUtc",
                table: "ctf_lab_versions",
                columns: new[] { "State", "SubmittedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ctf_profiles_AliasKey",
                table: "ctf_profiles",
                column: "AliasKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ctf_progress_OwnerId_ChallengeId",
                table: "ctf_progress",
                columns: new[] { "OwnerId", "ChallengeId" },
                unique: true,
                filter: "\"Personal\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_ctf_progress_Personal_CompletedAtUtc",
                table: "ctf_progress",
                columns: new[] { "Personal", "CompletedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ctf_teams_EventId_NameKey",
                table: "ctf_teams",
                columns: new[] { "EventId", "NameKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ctf_versions_Approved",
                table: "ctf_versions",
                column: "Approved");

            migrationBuilder.CreateIndex(
                name: "IX_ctf_versions_AuthorSub_NoticeRead_DecidedAtUtc",
                table: "ctf_versions",
                columns: new[] { "AuthorSub", "NoticeRead", "DecidedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ctf_versions_ChallengeId_Number",
                table: "ctf_versions",
                columns: new[] { "ChallengeId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ctf_versions_State_LabVersionId",
                table: "ctf_versions",
                columns: new[] { "State", "LabVersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_ctf_workshop_assets_AuthorSub",
                table: "ctf_workshop_assets",
                column: "AuthorSub");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ctf_event_members");

            migrationBuilder.DropTable(
                name: "ctf_exclusions");

            migrationBuilder.DropTable(
                name: "ctf_lab_sessions");

            migrationBuilder.DropTable(
                name: "ctf_lab_settings");

            migrationBuilder.DropTable(
                name: "ctf_profiles");

            migrationBuilder.DropTable(
                name: "ctf_progress");

            migrationBuilder.DropTable(
                name: "ctf_workshop_assets");

            migrationBuilder.DropTable(
                name: "ctf_teams");

            migrationBuilder.DropTable(
                name: "ctf_lab_versions");

            migrationBuilder.DropTable(
                name: "ctf_activities");

            migrationBuilder.DropTable(
                name: "ctf_events");

            migrationBuilder.DropTable(
                name: "ctf_versions");

            migrationBuilder.DropTable(
                name: "ctf_challenges");
        }
    }
}
