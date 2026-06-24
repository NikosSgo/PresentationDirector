using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectCanvasResolution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CanvasHeight",
                schema: "director_projects",
                table: "Projects",
                type: "integer",
                nullable: false,
                defaultValue: 1080);

            migrationBuilder.AddColumn<int>(
                name: "CanvasWidth",
                schema: "director_projects",
                table: "Projects",
                type: "integer",
                nullable: false,
                defaultValue: 1920);

            migrationBuilder.AddColumn<double>(
                name: "FrameRate",
                schema: "director_projects",
                table: "Projects",
                type: "double precision",
                nullable: false,
                defaultValue: 30.0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CanvasHeight",
                schema: "director_projects",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "CanvasWidth",
                schema: "director_projects",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "FrameRate",
                schema: "director_projects",
                table: "Projects");
        }
    }
}
