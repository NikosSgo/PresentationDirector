using LooselyCoupledMonolith.Features.DirectorExecution.Contracts;
using LooselyCoupledMonolith.Features.DirectorExecution.Presentation.Realtime;
using Microsoft.AspNetCore.SignalR;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Realtime;

public sealed class ExecutionSignalRNotifier(
    IHubContext<DirectorExecutionHub> hubContext,
    ILogger<ExecutionSignalRNotifier> logger
) : IExecutionSignalRNotifier
{
    public async Task NotifyExecutionStatusChanged(
        Guid executionId,
        string status,
        double progress,
        string? errorSummary,
        CancellationToken ct)
    {
        var groupName = DirectorExecutionHubGroups.ExecutionGroup(executionId);

        logger.LogDebug(
            "SignalR -> {Group} | Execution {ExecutionId} status changed to {Status}, progress={Progress}",
            groupName, executionId, status, progress);

        await hubContext.Clients
            .Group(groupName)
            .SendAsync(
                DirectorExecutionHubMethods.ExecutionStatusChanged,
                new ExecutionStatusChangedMessage(executionId, status, progress, errorSummary),
                ct);
    }

    public async Task NotifyNodeStatusChanged(
        Guid executionId,
        Guid nodeId,
        string operationType,
        string status,
        double progress,
        string? errorMessage,
        CancellationToken ct)
    {
        var groupName = DirectorExecutionHubGroups.ExecutionGroup(executionId);

        logger.LogDebug(
            "SignalR -> {Group} | Node {NodeId} ({Op}) status changed to {Status}, progress={Progress}",
            groupName, nodeId, operationType, status, progress);

        await hubContext.Clients
            .Group(groupName)
            .SendAsync(
                DirectorExecutionHubMethods.ExecutionNodeStatusChanged,
                new NodeStatusChangedMessage(executionId, nodeId, operationType, status, progress, errorMessage),
                ct);
    }

    public async Task NotifyNodeProgress(
        Guid executionId,
        Guid nodeId,
        double progress,
        CancellationToken ct,
        string? phase = null,
        double? phaseProgress = null,
        double? etaSeconds = null)
    {
        var groupName = DirectorExecutionHubGroups.ExecutionGroup(executionId);

        await hubContext.Clients
            .Group(groupName)
            .SendAsync(
                DirectorExecutionHubMethods.ExecutionNodeProgress,
                new NodeProgressMessage(executionId, nodeId, progress, phase, phaseProgress, etaSeconds),
                ct);
    }
}
