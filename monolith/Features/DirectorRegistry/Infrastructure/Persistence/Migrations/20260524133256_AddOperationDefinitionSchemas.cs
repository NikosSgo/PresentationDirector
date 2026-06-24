using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOperationDefinitionSchemas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InputSchemaJson",
                schema: "director_registry",
                table: "OperationDefinitions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OutputSchemaJson",
                schema: "director_registry",
                table: "OperationDefinitions",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InputSchemaJson",
                schema: "director_registry",
                table: "OperationDefinitions");

            migrationBuilder.DropColumn(
                name: "OutputSchemaJson",
                schema: "director_registry",
                table: "OperationDefinitions");
        }
    }
}
