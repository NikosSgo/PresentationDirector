namespace LooselyCoupledMonolith.Features.DirectorExecution.Contracts;

public record ExecutionStatusChangedMessage(
    Guid ExecutionId,
    string Status,
    double Progress,
    string? ErrorSummary
);

public record NodeStatusChangedMessage(
    Guid ExecutionId,
    Guid NodeId,
    string OperationType,
    string Status,
    double Progress,
    string? ErrorMessage
);

public record NodeProgressMessage(
    Guid ExecutionId,
    Guid NodeId,
    double Progress,
    string? Phase = null,
    double? PhaseProgress = null,
    double? EtaSeconds = null
);

/// SignalR-специфичное сообщение для activity.appended.
/// Имена полей должны совпадать с фронтовым ExecutionActivityAppendedPayload (SignalREventMap).
public record ExecutionActivityAppendedMessage(
    Guid ActivityId,
    Guid ExecutionId,
    Guid? ExecutionNodeId,
    Guid? LeaseId,
    string Category,
    string Message,
    string? MetadataJson,
    string OccurredAt,
    string CreatedAt
);
