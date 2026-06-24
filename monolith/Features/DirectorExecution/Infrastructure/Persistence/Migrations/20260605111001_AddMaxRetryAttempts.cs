using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaxRetryAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxRetryAttempts",
                schema: "director_execution",
                table: "Executions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RetryBackoffBaseMs",
                schema: "director_execution",
                table: "Executions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MaxRedispatchAttempts",
                schema: "director_execution",
                table: "ExecutionNodes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RedispatchCount",
                schema: "director_execution",
                table: "ExecutionNodes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RetryCount",
                schema: "director_execution",
                table: "ExecutionNodes",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MaxRetryAttempts",
                schema: "director_execution",
                table: "Executions");

            migrationBuilder.DropColumn(
                name: "RetryBackoffBaseMs",
                schema: "director_execution",
                table: "Executions");

            migrationBuilder.DropColumn(
                name: "MaxRedispatchAttempts",
                schema: "director_execution",
                table: "ExecutionNodes");

            migrationBuilder.DropColumn(
                name: "RedispatchCount",
                schema: "director_execution",
                table: "ExecutionNodes");

            migrationBuilder.DropColumn(
                name: "RetryCount",
                schema: "director_execution",
                table: "ExecutionNodes");
        }
    }
}
