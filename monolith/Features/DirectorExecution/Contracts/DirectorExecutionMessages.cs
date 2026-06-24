namespace LooselyCoupledMonolith.Features.DirectorExecution.Contracts;

public sealed record DirectorExecutionCreated(
    Guid ProjectId,
    Guid PatchId,
    Guid ExecutionId,
    DateTimeOffset OccurredAt);

public sealed record DirectorExecutionPlanned(
    Guid ProjectId,
    Guid ExecutionId,
    DateTimeOffset OccurredAt);

public sealed record DirectorExecutionStarted(
    Guid ProjectId,
    Guid ExecutionId,
    DateTimeOffset OccurredAt);

public sealed record DirectorExecutionCompleted(
    Guid ProjectId,
    Guid ExecutionId,
    DateTimeOffset OccurredAt);

public sealed record DirectorExecutionFailed(
    Guid ProjectId,
    Guid ExecutionId,
    string? ErrorSummary,
    DateTimeOffset OccurredAt);

public sealed record DirectorExecutionCanceled(
    Guid ProjectId,
    Guid ExecutionId,
    DateTimeOffset OccurredAt);
