using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInitialTraces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "director_ai");

            migrationBuilder.CreateTable(
                name: "Traces",
                schema: "director_ai",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: true),
                    TraceType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Summary = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    DetailsJson = table.Column<string>(type: "jsonb", nullable: true),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Traces", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Traces_ProjectId_ExecutionId_OccurredAt",
                schema: "director_ai",
                table: "Traces",
                columns: new[] { "ProjectId", "ExecutionId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Traces_ProjectId_OccurredAt",
                schema: "director_ai",
                table: "Traces",
                columns: new[] { "ProjectId", "OccurredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Traces",
                schema: "director_ai");
        }
    }
}
