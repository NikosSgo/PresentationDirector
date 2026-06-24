namespace LooselyCoupledMonolith.Features.DirectorPatches.Contracts;

public sealed record DirectorPatchCreated(
    Guid ProjectId,
    Guid PatchId,
    DateTimeOffset OccurredAt);

public sealed record DirectorPatchValidated(
    Guid ProjectId,
    Guid PatchId,
    DateTimeOffset OccurredAt);

public sealed record DirectorPatchSubmitted(
    Guid ProjectId,
    Guid PatchId,
    Guid? ExecutionId,
    DateTimeOffset OccurredAt);
