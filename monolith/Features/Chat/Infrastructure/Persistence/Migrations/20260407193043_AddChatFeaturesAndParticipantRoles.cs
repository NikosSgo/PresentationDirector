using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddChatFeaturesAndParticipantRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Capabilities",
                schema: "chat",
                table: "Chats",
                newName: "Features");

            migrationBuilder.AddColumn<string>(
                name: "Role",
                schema: "chat",
                table: "Participants",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "Reader");

            migrationBuilder.Sql(
                "UPDATE chat.\"Participants\" SET \"Role\" = CASE WHEN \"CanWrite\" THEN 'Writer' ELSE 'Reader' END;");

            migrationBuilder.DropColumn(
                name: "CanWrite",
                schema: "chat",
                table: "Participants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CanWrite",
                schema: "chat",
                table: "Participants",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(
                "UPDATE chat.\"Participants\" SET \"CanWrite\" = \"Role\" IN ('Writer', 'Owner');");

            migrationBuilder.DropColumn(
                name: "Role",
                schema: "chat",
                table: "Participants");

            migrationBuilder.RenameColumn(
                name: "Features",
                schema: "chat",
                table: "Chats",
                newName: "Capabilities");
        }
    }
}
