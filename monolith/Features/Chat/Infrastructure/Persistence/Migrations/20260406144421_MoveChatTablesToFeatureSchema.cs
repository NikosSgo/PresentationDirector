using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MoveChatTablesToFeatureSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "chat");

            migrationBuilder.RenameTable(
                name: "Participants",
                newName: "Participants",
                newSchema: "chat");

            migrationBuilder.RenameTable(
                name: "Messages",
                newName: "Messages",
                newSchema: "chat");

            migrationBuilder.RenameTable(
                name: "Chats",
                newName: "Chats",
                newSchema: "chat");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(
                name: "Participants",
                schema: "chat",
                newName: "Participants");

            migrationBuilder.RenameTable(
                name: "Messages",
                schema: "chat",
                newName: "Messages");

            migrationBuilder.RenameTable(
                name: "Chats",
                schema: "chat",
                newName: "Chats");
        }
    }
}
