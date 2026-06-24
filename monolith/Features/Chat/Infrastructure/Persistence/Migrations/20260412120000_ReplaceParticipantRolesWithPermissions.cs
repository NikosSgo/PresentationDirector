using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReplaceParticipantRolesWithPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Permissions",
                schema: "chat",
                table: "Participants",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("""
                UPDATE chat."Participants"
                SET "Permissions" = CASE "Role"
                    WHEN 'Owner' THEN 63
                    WHEN 'Writer' THEN 15
                    ELSE 1
                END;
                """);

            migrationBuilder.DropColumn(
                name: "Role",
                schema: "chat",
                table: "Participants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Role",
                schema: "chat",
                table: "Participants",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "Reader");

            migrationBuilder.Sql("""
                UPDATE chat."Participants"
                SET "Role" = CASE
                    WHEN ("Permissions" & 48) <> 0 THEN 'Owner'
                    WHEN ("Permissions" & 14) <> 0 THEN 'Writer'
                    ELSE 'Reader'
                END;
                """);

            migrationBuilder.DropColumn(
                name: "Permissions",
                schema: "chat",
                table: "Participants");
        }
    }
}
