using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Migrations
{
    [Migration("20260421183800_StageDirectorExecutionRetryLineage")]
    [DbContext(typeof(DirectorExecutionDbContext))]
    public partial class StageDirectorExecutionRetryLineage : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AttemptNumber",
                schema: "director_execution",
                table: "Executions",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "RetryOfExecutionId",
                schema: "director_execution",
                table: "Executions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Executions_ProjectId_PatchId_AttemptNumber",
                schema: "director_execution",
                table: "Executions",
                columns: new[] { "ProjectId", "PatchId", "AttemptNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Executions_RetryOfExecutionId",
                schema: "director_execution",
                table: "Executions",
                column: "RetryOfExecutionId");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Executions_ProjectId_PatchId_AttemptNumber",
                schema: "director_execution",
                table: "Executions");

            migrationBuilder.DropIndex(
                name: "IX_Executions_RetryOfExecutionId",
                schema: "director_execution",
                table: "Executions");

            migrationBuilder.DropColumn(
                name: "AttemptNumber",
                schema: "director_execution",
                table: "Executions");

            migrationBuilder.DropColumn(
                name: "RetryOfExecutionId",
                schema: "director_execution",
                table: "Executions");
        }
    }
}
