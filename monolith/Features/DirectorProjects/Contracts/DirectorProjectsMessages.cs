namespace LooselyCoupledMonolith.Features.DirectorProjects.Contracts.Events;

public sealed record DirectorProjectCreated(
    Guid ProjectId,
    string Name,
    Guid? CreatedByUserId,
    DateTimeOffset OccurredAt);

public sealed record DirectorProjectDeleted(
    Guid ProjectId,
    DateTimeOffset OccurredAt);

public sealed record DirectorAssetRegistered(
    Guid ProjectId,
    Guid AssetId,
    string Name,
    string OriginalFileName,
    string ContentType,
    DateTimeOffset OccurredAt);

public sealed record DirectorAssetDeleted(
    Guid ProjectId,
    Guid AssetId,
    DateTimeOffset OccurredAt);
