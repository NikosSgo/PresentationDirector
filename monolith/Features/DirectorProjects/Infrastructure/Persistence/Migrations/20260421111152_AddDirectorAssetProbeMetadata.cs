using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDirectorAssetProbeMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "DurationSeconds",
                schema: "director_projects",
                table: "Assets",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "FrameRate",
                schema: "director_projects",
                table: "Assets",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Height",
                schema: "director_projects",
                table: "Assets",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProbeError",
                schema: "director_projects",
                table: "Assets",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                schema: "director_projects",
                table: "Assets",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Width",
                schema: "director_projects",
                table: "Assets",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DurationSeconds",
                schema: "director_projects",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "FrameRate",
                schema: "director_projects",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "Height",
                schema: "director_projects",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "ProbeError",
                schema: "director_projects",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "director_projects",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "Width",
                schema: "director_projects",
                table: "Assets");
        }
    }
}
