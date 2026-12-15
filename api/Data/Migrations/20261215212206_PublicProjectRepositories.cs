using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PublicProjectRepositories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPublic",
                table: "project_repositories",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // A linked Classroom workspace can already point at a public GitHub repository.
            // Never change a remote repository or the visibility of an unfinished reservation.
            migrationBuilder.Sql("""
                UPDATE project_repositories AS r
                   SET "IsPublic" = TRUE
                 WHERE r."RepositoryId" IS NOT NULL AND r."ProvisionName" IS NULL
                   AND EXISTS (SELECT 1 FROM classroom_workspaces AS w
                                WHERE w."GroupId" = r."ProjectId" AND w."RepositoryId" = r."RepositoryId"
                                  AND w."IsPrivate" = FALSE);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsPublic",
                table: "project_repositories");
        }
    }
}
