using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOperationIntent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OperationIntent",
                schema: "director_registry",
                table: "OperationDefinitions",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OperationIntent",
                schema: "director_registry",
                table: "OperationDefinitions");
        }
    }
}
