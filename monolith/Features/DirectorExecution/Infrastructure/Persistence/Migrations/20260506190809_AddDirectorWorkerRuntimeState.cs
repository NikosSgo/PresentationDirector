using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDirectorWorkerRuntimeState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "NodeLeases",
                schema: "director_execution",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExecutionNodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptNumber = table.Column<int>(type: "integer", nullable: false),
                    WorkerCapability = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    QueueName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Status = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    WorkerId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    WorkerName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    LeaseExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClaimedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastProgressAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ErrorSummary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NodeLeases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NodeLeases_Executions_ExecutionId",
                        column: x => x.ExecutionId,
                        principalSchema: "director_execution",
                        principalTable: "Executions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WorkerSnapshots",
                schema: "director_execution",
                columns: table => new
                {
                    WorkerId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    WorkerName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    WorkerKind = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    WorkerVersion = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Status = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CurrentTaskCount = table.Column<int>(type: "integer", nullable: false),
                    CapabilitiesJson = table.Column<string>(type: "jsonb", nullable: true),
                    MetadataJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkerSnapshots", x => x.WorkerId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NodeLeases_ExecutionId_ExecutionNodeId_AttemptNumber",
                schema: "director_execution",
                table: "NodeLeases",
                columns: new[] { "ExecutionId", "ExecutionNodeId", "AttemptNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_NodeLeases_WorkerId_Status",
                schema: "director_execution",
                table: "NodeLeases",
                columns: new[] { "WorkerId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkerSnapshots_LastSeenAt",
                schema: "director_execution",
                table: "WorkerSnapshots",
                column: "LastSeenAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NodeLeases",
                schema: "director_execution");

            migrationBuilder.DropTable(
                name: "WorkerSnapshots",
                schema: "director_execution");
        }
    }
}
