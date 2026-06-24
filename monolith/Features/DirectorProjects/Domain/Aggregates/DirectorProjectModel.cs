using LooselyCoupledMonolith.Common.Domain;

namespace LooselyCoupledMonolith.Features.DirectorProjects.Domain.Aggregates;

public enum DirectorAssetStatus
{
    Uploaded = 0,
    Probing = 1,
    Ready = 2,
    Failed = 3,
    Archived = 4
}

public sealed class DirectorProjectModel : AggregateRoot<Guid>
{
    private readonly List<DirectorAssetModel> _assets = [];

    public override Guid Id { get; protected set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public int CanvasWidth { get; private set; } = 1920;
    public int CanvasHeight { get; private set; } = 1080;
    public double FrameRate { get; private set; } = 30.0;
    public IReadOnlyCollection<DirectorAssetModel> Assets => _assets.AsReadOnly();

    public static DirectorProjectModel Create(
        string name,
        string? description,
        Guid? createdByUserId,
        int canvasWidth = 1920,
        int canvasHeight = 1080,
        double frameRate = 30.0)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Project name is required.");
        }

        var now = DateTime.UtcNow;
        var project = new DirectorProjectModel
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Description = description?.Trim(),
            CreatedByUserId = createdByUserId,
            CanvasWidth = canvasWidth is >= 1 and <= 7680 ? canvasWidth : 1920,
            CanvasHeight = canvasHeight is >= 1 and <= 4320 ? canvasHeight : 1080,
            FrameRate = frameRate is > 0 and <= 120 ? frameRate : 30.0,
            CreatedAt = now,
            UpdatedAt = now
        };

        project.AddDomainEvent(new DirectorProjectCreatedDomainEvent(
            project.Id,
            project.Name,
            project.CreatedByUserId,
            DateTimeOffset.UtcNow));

        return project;
    }

    public static DirectorProjectModel Restore(
        Guid id,
        string name,
        string? description,
        Guid? createdByUserId,
        int canvasWidth,
        int canvasHeight,
        double frameRate,
        DateTime createdAt,
        DateTime updatedAt,
        IEnumerable<DirectorAssetModel> assets)
    {
        var project = new DirectorProjectModel
        {
            Id = id,
            Name = name,
            Description = description,
            CreatedByUserId = createdByUserId,
            CanvasWidth = canvasWidth,
            CanvasHeight = canvasHeight,
            FrameRate = frameRate,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };

        project._assets.AddRange(assets);
        return project;
    }

    public void RegisterAsset(DirectorAssetModel asset)
    {
        if (asset.ProjectId != Id)
        {
            throw new InvalidOperationException("Asset belongs to another project.");
        }

        if (_assets.Any(existing => existing.Name.Equals(asset.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"Asset '{asset.Name}' already exists in project.");
        }

        _assets.Add(asset);
        UpdatedAt = DateTime.UtcNow;
        AddDomainEvent(new DirectorAssetRegisteredDomainEvent(
            Id,
            asset.Id,
            asset.Name,
            asset.OriginalFileName,
            asset.ContentType,
            DateTimeOffset.UtcNow));
    }

    public void RenameAsset(Guid assetId, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Asset name is required.");
        }

        var asset = GetAsset(assetId);
        if (asset is null)
        {
            throw new InvalidOperationException("Asset not found.");
        }

        var trimmedName = name.Trim();
        if (_assets.Any(existing =>
                existing.Id != assetId &&
                existing.Name.Equals(trimmedName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"Asset '{trimmedName}' already exists in project.");
        }

        asset.Rename(trimmedName);
        UpdatedAt = DateTime.UtcNow;
    }

    public void ArchiveAsset(Guid assetId)
    {
        var asset = GetAsset(assetId);
        if (asset is null)
        {
            throw new InvalidOperationException("Asset not found.");
        }

        asset.Archive();
        UpdatedAt = DateTime.UtcNow;
    }

    public void RemoveAsset(Guid assetId)
    {
        var asset = _assets.FirstOrDefault(existing => existing.Id == assetId);
        if (asset is null)
        {
            throw new InvalidOperationException("Asset not found.");
        }

        _assets.Remove(asset);
        UpdatedAt = DateTime.UtcNow;
        AddDomainEvent(new DirectorAssetDeletedDomainEvent(
            Id,
            asset.Id,
            DateTimeOffset.UtcNow));
    }

    public void UpdateCanvas(int canvasWidth, int canvasHeight, double frameRate)
    {
        CanvasWidth = canvasWidth is >= 1 and <= 7680 ? canvasWidth : CanvasWidth;
        CanvasHeight = canvasHeight is >= 1 and <= 4320 ? canvasHeight : CanvasHeight;
        FrameRate = frameRate is > 0 and <= 120 ? frameRate : FrameRate;
        UpdatedAt = DateTime.UtcNow;

        AddDomainEvent(new DirectorProjectCanvasUpdatedDomainEvent(
            Id, CanvasWidth, CanvasHeight, FrameRate, DateTimeOffset.UtcNow));
    }

    public void MarkDeleted()
    {
        AddDomainEvent(new DirectorProjectDeletedDomainEvent(
            Id,
            DateTimeOffset.UtcNow));
    }

    public DirectorAssetModel? GetAsset(Guid assetId) =>
        _assets.FirstOrDefault(asset => asset.Id == assetId);
}

public sealed class DirectorAssetModel
{
    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string OriginalFileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = "application/octet-stream";
    public string StorageKey { get; private set; } = string.Empty;
    public string? Checksum { get; private set; }
    public long SizeBytes { get; private set; }
    public string? MetadataJson { get; private set; }
    public DirectorAssetStatus Status { get; private set; } = DirectorAssetStatus.Uploaded;
    public string? ProbeError { get; private set; }
    public double? DurationSeconds { get; private set; }
    public int? Width { get; private set; }
    public int? Height { get; private set; }
    public double? FrameRate { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static DirectorAssetModel Create(
        Guid projectId,
        string name,
        string originalFileName,
        string contentType,
        long sizeBytes,
        string? metadataJson,
        string? checksum,
        string? storageKey = null)
    {
        if (projectId == Guid.Empty)
        {
            throw new InvalidOperationException("Project id is required.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Asset name is required.");
        }

        if (string.IsNullOrWhiteSpace(originalFileName))
        {
            throw new InvalidOperationException("Original file name is required.");
        }

        var now = DateTime.UtcNow;
        var assetId = Guid.NewGuid();
        return new DirectorAssetModel
        {
            Id = assetId,
            ProjectId = projectId,
            Name = name.Trim(),
            OriginalFileName = originalFileName.Trim(),
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType.Trim(),
            StorageKey = storageKey ?? BuildStorageKey(projectId, assetId, originalFileName),
            Checksum = string.IsNullOrWhiteSpace(checksum) ? null : checksum.Trim(),
            SizeBytes = sizeBytes,
            MetadataJson = metadataJson,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static DirectorAssetModel Restore(
        Guid id,
        Guid projectId,
        string name,
        string originalFileName,
        string contentType,
        string storageKey,
        string? checksum,
        long sizeBytes,
        string? metadataJson,
        DirectorAssetStatus status,
        string? probeError,
        double? durationSeconds,
        int? width,
        int? height,
        double? frameRate,
        DateTime createdAt,
        DateTime updatedAt)
    {
        return new DirectorAssetModel
        {
            Id = id,
            ProjectId = projectId,
            Name = name,
            OriginalFileName = originalFileName,
            ContentType = contentType,
            StorageKey = storageKey,
            Checksum = checksum,
            SizeBytes = sizeBytes,
            MetadataJson = metadataJson,
            Status = status,
            ProbeError = probeError,
            DurationSeconds = durationSeconds,
            Width = width,
            Height = height,
            FrameRate = frameRate,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }

    public void MarkProbing()
    {
        Status = DirectorAssetStatus.Probing;
        ProbeError = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetMetadataJson(string? metadataJson)
    {
        MetadataJson = string.IsNullOrWhiteSpace(metadataJson) ? null : metadataJson;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkProbeReady(double? durationSeconds, int? width, int? height, double? frameRate)
    {
        Status = DirectorAssetStatus.Ready;
        ProbeError = null;
        DurationSeconds = durationSeconds;
        Width = width;
        Height = height;
        FrameRate = frameRate;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkProbeFailed(string error)
    {
        Status = DirectorAssetStatus.Failed;
        ProbeError = string.IsNullOrWhiteSpace(error) ? "Media probe failed." : error.Trim();
        UpdatedAt = DateTime.UtcNow;
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Asset name is required.");
        }

        Name = name.Trim();
        UpdatedAt = DateTime.UtcNow;
    }

    public void Archive()
    {
        Status = DirectorAssetStatus.Archived;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Swaps the underlying media file while keeping the same asset id (so every
    /// clip that references it relinks automatically). Resets probe state and
    /// clears stale derivative metadata (plan 06 #12). StorageKey is unchanged —
    /// the new bytes overwrite the old at the same key.
    /// </summary>
    public void ReplaceFile(string originalFileName, string contentType, long sizeBytes, string? checksum)
    {
        if (string.IsNullOrWhiteSpace(originalFileName))
        {
            throw new InvalidOperationException("Original file name is required.");
        }

        OriginalFileName = originalFileName.Trim();
        ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType.Trim();
        SizeBytes = sizeBytes;
        Checksum = string.IsNullOrWhiteSpace(checksum) ? null : checksum.Trim();
        Status = DirectorAssetStatus.Probing;
        ProbeError = null;
        DurationSeconds = null;
        Width = null;
        Height = null;
        FrameRate = null;
        MetadataJson = null;
        UpdatedAt = DateTime.UtcNow;
    }

    private static string BuildStorageKey(Guid projectId, Guid assetId, string fileName)
    {
        var safeFileName = string.Join(
            "_",
            fileName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));

        if (string.IsNullOrWhiteSpace(safeFileName))
        {
            safeFileName = "asset";
        }

        return $"projects/{projectId:D}/assets/{assetId:D}/{safeFileName}";
    }
}

public sealed record DirectorProjectCreatedDomainEvent(
    Guid ProjectId,
    string Name,
    Guid? CreatedByUserId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorAssetRegisteredDomainEvent(
    Guid ProjectId,
    Guid AssetId,
    string Name,
    string OriginalFileName,
    string ContentType,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorAssetDeletedDomainEvent(
    Guid ProjectId,
    Guid AssetId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorProjectDeletedDomainEvent(
    Guid ProjectId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorProjectCanvasUpdatedDomainEvent(
    Guid ProjectId,
    int CanvasWidth,
    int CanvasHeight,
    double FrameRate,
    DateTimeOffset OccurredAt) : IDomainEvent;
