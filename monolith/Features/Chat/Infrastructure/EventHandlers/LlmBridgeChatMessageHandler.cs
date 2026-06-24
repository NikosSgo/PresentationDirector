using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.Chat.Application;
using LooselyCoupledMonolith.Features.Chat.Contracts;
using LooselyCoupledMonolith.Features.Chat.Contracts.Actors;
using LooselyCoupledMonolith.Features.Chat.Contracts.Commands;
using LooselyCoupledMonolith.Features.Chat.Contracts.Events;
using LooselyCoupledMonolith.Features.Chat.Domain.Events;
using LooselyCoupledMonolith.Features.Chat.Infrastructure.Llm;
using Microsoft.Extensions.Options;

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.EventHandlers;

public sealed class LlmBridgeChatMessageHandler(
    IOptions<LlmBridgeOptions> options,
    ILlmBridgeClient llmBridgeClient,
    IHandler<ChatActorSendMessageCommand, Result> actorMessageSender,
    ILogger<LlmBridgeChatMessageHandler> logger
)
{
    public async Task Handle(ChatMessageSent message, CancellationToken ct)
    {
        await HandleInternal(
            message.ChatId,
            message.MessageId,
            message.Sender,
            message.Features,
            message.Text,
            message.OccurredAt,
            ct);
    }

    public async Task Handle(ChatMessageSentDomainEvent message, CancellationToken ct)
    {
        await HandleInternal(
            message.ChatId,
            message.MessageId,
            message.Sender.ToContract(),
            message.Features.ToContract(),
            message.Text,
            message.OccurredAt,
            ct);
    }

    private async Task HandleInternal(
        Guid chatId,
        Guid messageId,
        ChatActorModel sender,
        ChatFeature features,
        string text,
        DateTimeOffset occurredAt,
        CancellationToken ct)
    {
        if (!options.Value.Enabled ||
            string.IsNullOrWhiteSpace(options.Value.GenerateResponseUrl) ||
            !features.HasFlag(ChatFeature.Llm) ||
            string.Equals(sender.Type, BuiltInChatActorTypes.LlmBot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var response = await llmBridgeClient.GenerateResponseAsync(new LlmBridgeGenerateRequest
        {
            ChatId = chatId,
            MessageId = messageId,
            Sender = sender,
            Features = (int)features,
            Text = text,
            OccurredAt = occurredAt
        }, ct);

        if (response.IsFailed)
        {
            logger.LogWarning(
                "LlmBridge did not generate a response for chat {ChatId}: {Errors}",
                chatId,
                string.Join("; ", response.Errors.Select(error => error.Message)));
            return;
        }

        if (string.IsNullOrWhiteSpace(response.Value.MessageText))
        {
            logger.LogWarning("LlmBridge returned an empty message for chat {ChatId}.", chatId);
            return;
        }

        var sendResult = await actorMessageSender.Handle(new ChatActorSendMessageCommand
        {
            ChatId = chatId,
            Sender = new ChatActorModel(BuiltInChatActorTypes.LlmBot, options.Value.BotId),
            MessageText = response.Value.MessageText,
            ReplyToMessageId = messageId,
            CorrelationId = response.Value.CorrelationId ?? messageId.ToString("D")
        }, ct);

        if (sendResult.IsFailed)
        {
            logger.LogWarning(
                "Failed to persist LLM reply for chat {ChatId}: {Errors}",
                chatId,
                string.Join("; ", sendResult.Errors.Select(error => error.Message)));
        }
    }
}
