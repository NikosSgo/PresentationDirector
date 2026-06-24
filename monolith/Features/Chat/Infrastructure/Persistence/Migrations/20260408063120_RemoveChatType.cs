using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveChatType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Type",
                schema: "chat",
                table: "Chats");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Type",
                schema: "chat",
                table: "Chats",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");
        }
    }
}
