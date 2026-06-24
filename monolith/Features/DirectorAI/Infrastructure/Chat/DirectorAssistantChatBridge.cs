using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.Chat.Contracts.Actors;
using LooselyCoupledMonolith.Features.Chat.Contracts.Commands;
using LooselyCoupledMonolith.Features.DirectorAI.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorAI.Application.Services;
using Microsoft.Extensions.Options;

namespace LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Chat;

public sealed class DirectorAssistantChatBridgeOptions
{
    public bool Enabled { get; set; }
}

public sealed class NoopDirectorAssistantBridge : IDirectorAssistantBridge
{
    public Task<Result> RecordAsync(
        DirectorAssistantBridgeContext context,
        DirectorAssistantResponseDto response,
        CancellationToken ct) =>
        Task.FromResult(Result.Ok());
}

public sealed class DirectorAssistantChatBridge(
    IOptions<DirectorAssistantChatBridgeOptions> options,
    IHandler<ChatActorSendMessageCommand, Result> chatMessageSender
) : IDirectorAssistantBridge
{
    private const int ChatMessageLimit = 500;

    public Task<Result> RecordAsync(
        DirectorAssistantBridgeContext context,
        DirectorAssistantResponseDto response,
        CancellationToken ct)
    {
        if (!options.Value.Enabled || context.ChatId is null)
        {
            return Task.FromResult(Result.Ok());
        }

        var message = TrimForChat(
            $"DirectorAI project {context.ProjectId:D}\n" +
            $"Prompt: {context.Prompt}\n" +
            $"Summary: {response.Summary}\n" +
            $"Answer: {response.Answer}");

        return chatMessageSender.Handle(new ChatActorSendMessageCommand
        {
            ChatId = context.ChatId.Value,
            Sender = new ChatActorModel(BuiltInChatActorTypes.LlmBot, "director-ai"),
            MessageText = message,
            CorrelationId = context.ProjectId.ToString("D")
        }, ct);
    }

    private static string TrimForChat(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= ChatMessageLimit
            ? trimmed
            : $"{trimmed[..(ChatMessageLimit - 3)]}...";
    }
}
