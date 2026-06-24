using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialDirectorExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "director_execution");

            migrationBuilder.CreateTable(
                name: "Executions",
                schema: "director_execution",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Progress = table.Column<double>(type: "double precision", nullable: false),
                    ErrorSummary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    SubmittedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Executions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Artifacts",
                schema: "director_execution",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExecutionNodeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Kind = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    StorageKey = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    MetadataJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Artifacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Artifacts_Executions_ExecutionId",
                        column: x => x.ExecutionId,
                        principalSchema: "director_execution",
                        principalTable: "Executions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ExecutionNodes",
                schema: "director_execution",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    OperationType = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    OperationVersion = table.Column<int>(type: "integer", nullable: false),
                    PluginKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    WorkerCapability = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    InstructionJson = table.Column<string>(type: "jsonb", nullable: false),
                    ErrorMessage = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Progress = table.Column<double>(type: "double precision", nullable: false),
                    MetadataJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecutionNodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExecutionNodes_Executions_ExecutionId",
                        column: x => x.ExecutionId,
                        principalSchema: "director_execution",
                        principalTable: "Executions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ExecutionLinks",
                schema: "director_execution",
                columns: table => new
                {
                    ExecutionNodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    DependsOnNodeId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecutionLinks", x => new { x.ExecutionNodeId, x.DependsOnNodeId });
                    table.ForeignKey(
                        name: "FK_ExecutionLinks_ExecutionNodes_ExecutionNodeId",
                        column: x => x.ExecutionNodeId,
                        principalSchema: "director_execution",
                        principalTable: "ExecutionNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_ExecutionId_Id",
                schema: "director_execution",
                table: "Artifacts",
                columns: new[] { "ExecutionId", "Id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExecutionLinks_ExecutionNodeId_DependsOnNodeId",
                schema: "director_execution",
                table: "ExecutionLinks",
                columns: new[] { "ExecutionNodeId", "DependsOnNodeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExecutionNodes_ExecutionId_SortOrder",
                schema: "director_execution",
                table: "ExecutionNodes",
                columns: new[] { "ExecutionId", "SortOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Executions_ProjectId_Id",
                schema: "director_execution",
                table: "Executions",
                columns: new[] { "ProjectId", "Id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Artifacts",
                schema: "director_execution");

            migrationBuilder.DropTable(
                name: "ExecutionLinks",
                schema: "director_execution");

            migrationBuilder.DropTable(
                name: "ExecutionNodes",
                schema: "director_execution");

            migrationBuilder.DropTable(
                name: "Executions",
                schema: "director_execution");
        }
    }
}
