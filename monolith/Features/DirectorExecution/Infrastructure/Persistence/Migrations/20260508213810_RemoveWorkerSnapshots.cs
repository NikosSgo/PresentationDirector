using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveWorkerSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WorkerSnapshots",
                schema: "director_execution");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WorkerSnapshots",
                schema: "director_execution",
                columns: table => new
                {
                    WorkerId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CapabilitiesJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CurrentTaskCount = table.Column<int>(type: "integer", nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    MetadataJson = table.Column<string>(type: "jsonb", nullable: true),
                    Status = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    WorkerKind = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    WorkerName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    WorkerVersion = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkerSnapshots", x => x.WorkerId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkerSnapshots_LastSeenAt",
                schema: "director_execution",
                table: "WorkerSnapshots",
                column: "LastSeenAt");
        }
    }
}
