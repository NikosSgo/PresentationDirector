using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialDirectorPatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "director_patches");

            migrationBuilder.CreateTable(
                name: "Patches",
                schema: "director_patches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Patches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PatchOperations",
                schema: "director_patches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    OperationType = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    OperationVersion = table.Column<int>(type: "integer", nullable: false),
                    PluginKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    PayloadJson = table.Column<string>(type: "jsonb", nullable: false),
                    OutputsJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PatchOperations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PatchOperations_Patches_PatchId",
                        column: x => x.PatchId,
                        principalSchema: "director_patches",
                        principalTable: "Patches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Patches_ProjectId_Id",
                schema: "director_patches",
                table: "Patches",
                columns: new[] { "ProjectId", "Id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PatchOperations_PatchId_Id",
                schema: "director_patches",
                table: "PatchOperations",
                columns: new[] { "PatchId", "Id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PatchOperations_PatchId_SortOrder",
                schema: "director_patches",
                table: "PatchOperations",
                columns: new[] { "PatchId", "SortOrder" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PatchOperations",
                schema: "director_patches");

            migrationBuilder.DropTable(
                name: "Patches",
                schema: "director_patches");
        }
    }
}
