using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPluginEndpointAndHeartbeat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "director_registry");

            migrationBuilder.CreateTable(
                name: "OperationDefinitions",
                schema: "director_registry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OperationType = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    PluginKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    WorkerCapability = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperationDefinitions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PluginDefinitions",
                schema: "director_registry",
                columns: table => new
                {
                    PluginKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    EndpointUrl = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, defaultValue: "active"),
                    LastHeartbeatAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PluginDefinitions", x => x.PluginKey);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OperationDefinitions_OperationType_Version_PluginKey",
                schema: "director_registry",
                table: "OperationDefinitions",
                columns: new[] { "OperationType", "Version", "PluginKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OperationDefinitions",
                schema: "director_registry");

            migrationBuilder.DropTable(
                name: "PluginDefinitions",
                schema: "director_registry");
        }
    }
}
