using System.Security.Claims;
using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.Chat.Application.UseCases;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace LooselyCoupledMonolith.Features.Chat.Presentation.Realtime;

public static class ChatHubRoutes
{
    public const string Chat = "/hubs/chat";
}

[Authorize]
public sealed class ChatHub(
    IHandler<ChatReadAccessQuery, Result> chatReadAccess,
    ILogger<ChatHub> logger
) : Hub
{
    public async Task JoinChat(string chatId)
    {
        if (!Guid.TryParse(chatId, out var id))
            throw new HubException("Invalid chat id");

        var userIdClaim = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (userIdClaim == null || !Guid.TryParse(userIdClaim, out var userId))
            throw new HubException("User not authenticated");

        var access = await chatReadAccess.Handle(
            new ChatReadAccessQuery
            {
                ChatId = id,
                UserRequestedById = userId
            },
            Context.ConnectionAborted);

        if (access.IsFailed)
            throw new HubException(access.Errors[0].Message);

        await Groups.AddToGroupAsync(Context.ConnectionId, $"chat:{chatId}");
        logger.LogInformation("ChatHub JoinChat ok. ConnectionId={ConnectionId}, ChatId={ChatId}, UserId={UserId}",
            Context.ConnectionId, chatId, userId);
    }

    public Task LeaveChat(string chatId)
    {
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, $"chat:{chatId}");
    }
}
