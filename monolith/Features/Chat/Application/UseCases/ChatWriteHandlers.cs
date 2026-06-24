using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.Chat.Contracts.Actors;
using LooselyCoupledMonolith.Features.Chat.Contracts.Commands;
using LooselyCoupledMonolith.Features.Chat.Domain.Aggregates;
using LooselyCoupledMonolith.Features.Chat.Domain.Enums;
using LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects;
using LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence;

namespace LooselyCoupledMonolith.Features.Chat.Application.UseCases;

#region Create Chat

public sealed class ChatCreateCommand
{
    public Guid UserRequestedById { get; init; }
    public ChatFeature Features { get; init; }
    public IReadOnlyCollection<ChatParticipant> Participants { get; init; } = [];
}

public sealed class ChatCreateHandler(
    IChatRepository chatRepository,
    ChatDbContext dbContext
) : IHandler<ChatCreateCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(ChatCreateCommand command, CancellationToken ct)
    {
        var participants = command.Participants
            .Where(participant => participant.UserId != Guid.Empty)
            .Append(ChatModel.CreateCreator(command.UserRequestedById))
            .ToArray();

        var chat = ChatModel.Create(command.UserRequestedById, participants, command.Features);

        await using var scope = await dbContext.BeginAsync(ct);
        await chatRepository.AddAsync(chat, ct);
        await scope.CommitAsync(ct);

        return Result.Ok(chat.Id);
    }
}

#endregion

#region Send User Message

public sealed class ChatMessageSendCommand
{
    public Guid UserRequestedById { get; init; }
    public Guid ChatId { get; init; }
    public required string MessageText { get; init; }
}

public sealed class ChatMessageSendHandler(
    IHandler<ChatActorSendMessageCommand, Result> actorMessageSender
) : IHandler<ChatMessageSendCommand, Result>
{
    public Task<Result> Handle(ChatMessageSendCommand command, CancellationToken ct) =>
        actorMessageSender.Handle(
            new ChatActorSendMessageCommand
            {
                ChatId = command.ChatId,
                Sender = ChatActorModel.User(command.UserRequestedById),
                MessageText = command.MessageText
            },
            ct);
}

#endregion

#region Send Actor Message

public sealed class ChatActorSendMessageHandler(
    IChatRepository chatRepository,
    IChatMessageRepository chatMessageRepository,
    ChatDbContext dbContext
) : IHandler<ChatActorSendMessageCommand, Result>
{
    public async Task<Result> Handle(ChatActorSendMessageCommand command, CancellationToken ct)
    {
        if (command.Sender.IsEmpty)
        {
            return Result.Fail("Отправитель сообщения не определён");
        }

        var chat = await chatRepository.GetByIdAsync(command.ChatId, ct);
        if (chat is null)
        {
            return Result.Fail("Чат не найден");
        }

        var sender = command.Sender.ToDomain();
        if (!chat.CanSendMessages(sender))
        {
            return Result.Fail("Отправитель не может писать в этот чат");
        }

        if (!ChatMessageText.TryCreate(command.MessageText, out var messageText, out var error))
        {
            return Result.Fail(error);
        }

        await using var scope = await dbContext.BeginAsync(ct);
        var chatMessage = ChatMessageModel.Create(sender, messageText!, command.ChatId, chat.Features);
        await chatMessageRepository.AddAsync(chatMessage, ct);
        await scope.CommitAsync(ct);

        return Result.Ok();
    }
}

#endregion

#region Update Message

public sealed class ChatMessageUpdateCommand
{
    public Guid UserRequestedById { get; init; }
    public Guid ChatId { get; init; }
    public Guid MessageId { get; init; }
    public required string Text { get; init; }
}

public sealed class ChatMessageUpdateHandler(
    IChatRepository chatRepository,
    IChatMessageRepository chatMessageRepository,
    ChatDbContext dbContext
) : IHandler<ChatMessageUpdateCommand, Result>
{
    public async Task<Result> Handle(ChatMessageUpdateCommand command, CancellationToken ct)
    {
        var chat = await chatRepository.GetByIdAsync(command.ChatId, ct);
        if (chat is null)
        {
            return Result.Fail("Чат не найден");
        }

        if (!chat.CanEditOwnMessages(command.UserRequestedById))
        {
            return Result.Fail("Нет доступа к редактированию в чате");
        }

        if (!ChatMessageText.TryCreate(command.Text, out var messageText, out var error))
        {
            return Result.Fail(error);
        }

        var actor = ChatActor.User(command.UserRequestedById);
        await using var scope = await dbContext.BeginAsync(ct);
        var message = await chatMessageRepository.GetByIdAsync(command.MessageId, ct);
        if (message is null || message.ChatId != command.ChatId)
        {
            return Result.Fail("Сообщение не найдено");
        }

        if (!message.CanEdit(actor))
        {
            return Result.Fail("Можно редактировать только свои сообщения");
        }

        message.EditText(actor, messageText!);
        await chatMessageRepository.UpdateAsync(message, ct);
        await scope.CommitAsync(ct);

        return Result.Ok();
    }
}

#endregion
