namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Realtime;

public interface IExecutionSignalRNotifier
{
    Task NotifyExecutionStatusChanged(Guid executionId, string status, double progress, string? errorSummary, CancellationToken ct);
    Task NotifyNodeStatusChanged(Guid executionId, Guid nodeId, string operationType, string status, double progress, string? errorMessage, CancellationToken ct);
    Task NotifyNodeProgress(Guid executionId, Guid nodeId, double progress, CancellationToken ct,
        string? phase = null, double? phaseProgress = null, double? etaSeconds = null);
}
