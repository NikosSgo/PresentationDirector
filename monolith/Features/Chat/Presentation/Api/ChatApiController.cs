using FluentResults;
using LooselyCoupledMonolith.Common.Application.Dto;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.Auth.Application.Services;
using LooselyCoupledMonolith.Features.Chat.Application.Dto;
using LooselyCoupledMonolith.Features.Chat.Application.UseCases;
using LooselyCoupledMonolith.Features.Chat.Presentation.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.Chat.Presentation.Api;

[ApiController]
[Authorize]
[Route("api/chats")]
public sealed class ChatApiController(
    ICurrentUser currentUser,
    IHandler<ChatCreateCommand,        Result<Guid>>                         createChat,
    IHandler<ChatMessageListQuery,     Result<CursorPageResult<ChatMessageDto>>> listMessages,
    IHandler<ChatMessageByIdQuery,     Result<ChatMessageDto>>                   getMessage,
    IHandler<ChatMessageSendCommand,   Result>                               sendMessage,
    IHandler<ChatMessageUpdateCommand, Result>                               updateMessage
) : ControllerBase
{
    [HttpPost("")]
    public Task<ActionResult<ChatCreateResponse>> Create([FromBody] ChatCreateApiRequest request, CancellationToken ct) =>
        WithUser(async userId => (await createChat.Handle(request.ToCommand(userId), ct))
            .ToChatCreated(this));

    [HttpGet("{chatId:guid}/messages")]
    public async Task<ActionResult<CursorPageResult<ChatMessageDto>>> Messages(
        Guid chatId,
        [FromQuery] ChatMessageListRequest request,
        CancellationToken ct) =>
        await WithUser(async userId => (await listMessages.Handle(request.ToQuery(chatId, userId), ct))
            .ToOk(this));

    [HttpGet("{chatId:guid}/messages/{messageId:guid}")]
    public Task<ActionResult<ChatMessageDto>> Message(Guid chatId, Guid messageId, CancellationToken ct) =>
        WithUser(async userId => (await getMessage.Handle(new ChatMessageByIdQuery
            {
                ChatId = chatId,
                MessageId = messageId,
                UserRequestedById = userId
            }, ct))
            .ToOk(this));

    [HttpPost("{chatId:guid}/messages")]
    public Task<IActionResult> SendMessage(Guid chatId, [FromBody] ChatMessageSendRequest request, CancellationToken ct) =>
        WithUser(async userId => (await sendMessage.Handle(request.ToCommand(chatId, userId), ct))
            .ToNoContent(this));

    [HttpPut("{chatId:guid}/messages/{messageId:guid}")]
    public async Task<IActionResult> UpdateMessage(
        Guid chatId,
        Guid messageId,
        [FromBody] ChatMessageUpdateRequest request,
        CancellationToken ct) =>
        await WithUser(async userId => (await updateMessage.Handle(request.ToCommand(chatId, messageId, userId), ct))
            .ToNoContent(this));

    private Task<ActionResult<T>> WithUser<T>(Func<Guid, Task<ActionResult<T>>> action) =>
        currentUser.UserId is { } userId ? action(userId) : Task.FromResult<ActionResult<T>>(Unauthorized());

    private Task<IActionResult> WithUser(Func<Guid, Task<IActionResult>> action) =>
        currentUser.UserId is { } userId ? action(userId) : Task.FromResult<IActionResult>(Unauthorized());
}
