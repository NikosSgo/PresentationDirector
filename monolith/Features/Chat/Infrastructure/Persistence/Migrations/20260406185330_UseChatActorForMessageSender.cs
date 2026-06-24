using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UseChatActorForMessageSender : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "SenderId",
                schema: "chat",
                table: "Messages",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "SenderType",
                schema: "chat",
                table: "Messages",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "user");

            migrationBuilder.CreateIndex(
                name: "IX_Messages_ChatId_SenderType_SenderId",
                schema: "chat",
                table: "Messages",
                columns: new[] { "ChatId", "SenderType", "SenderId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Messages_ChatId_SenderType_SenderId",
                schema: "chat",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "SenderType",
                schema: "chat",
                table: "Messages");

            migrationBuilder.AlterColumn<Guid>(
                name: "SenderId",
                schema: "chat",
                table: "Messages",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256);
        }
    }
}
