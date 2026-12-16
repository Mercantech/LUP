using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProjectDeploymentOverview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project_deployment_addresses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    RepositoryId = table.Column<long>(type: "bigint", nullable: true),
                    Repository = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Url = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_deployment_addresses", x => x.Id);
                    table.CheckConstraint("ck_deployment_address_target", "(\"ProjectId\" IS NOT NULL AND \"Repository\" IS NULL AND \"RepositoryId\" IS NULL) OR (\"ProjectId\" IS NULL AND \"Repository\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_project_deployment_addresses_group_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "group_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_deployment_links",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RepositoryId = table.Column<long>(type: "bigint", nullable: true),
                    Repository = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_deployment_links", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_deployment_links_group_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "group_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_project_deployment_addresses_ProjectId_Url",
                table: "project_deployment_addresses",
                columns: new[] { "ProjectId", "Url" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_deployment_addresses_Repository_Url",
                table: "project_deployment_addresses",
                columns: new[] { "Repository", "Url" },
                unique: true,
                filter: "\"RepositoryId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_project_deployment_addresses_RepositoryId_Url",
                table: "project_deployment_addresses",
                columns: new[] { "RepositoryId", "Url" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_deployment_links_ProjectId",
                table: "project_deployment_links",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_project_deployment_links_Repository",
                table: "project_deployment_links",
                column: "Repository",
                unique: true,
                filter: "\"RepositoryId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_project_deployment_links_RepositoryId",
                table: "project_deployment_links",
                column: "RepositoryId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_deployment_addresses");

            migrationBuilder.DropTable(
                name: "project_deployment_links");
        }
    }
}
