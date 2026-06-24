using FluentResults;
using LooselyCoupledMonolith.Common.Application;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorProjects.Domain.Aggregates;
using LooselyCoupledMonolith.Features.DirectorFile;
using LooselyCoupledMonolith.Features.DirectorFile.AssetProcessing;
using LooselyCoupledMonolith.Features.DirectorFile.Models;
using LooselyCoupledMonolith.Features.DirectorFile.Storage;
using LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence.Repositories;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace LooselyCoupledMonolith.Features.DirectorProjects.Application.UseCases;

#region Create Project

public sealed class CreateProjectCommand
{
    public required string Name { get; init; }
    public string? Description { get; init; }
    public Guid? CreatedByUserId { get; init; }
    public int CanvasWidth { get; init; } = 1920;
    public int CanvasHeight { get; init; } = 1080;
    public double FrameRate { get; init; } = 30.0;
}

public sealed class CreateProjectHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorProjectsUnitOfWork unitOfWork
) : IHandler<CreateProjectCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateProjectCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return Result.Fail("Project name is required");
        }

        var project = DirectorProjectModel.Create(
            command.Name.Trim(),
            command.Description?.Trim(),
            command.CreatedByUserId,
            command.CanvasWidth,
            command.CanvasHeight,
            command.FrameRate);

        await using var scope = await unitOfWork.BeginAsync(ct);
        await projectRepository.AddAsync(project, ct);
        await scope.CommitAsync(ct);

        return Result.Ok(project.Id);
    }
}

public sealed record UpdateCanvasCommand
{
    public required Guid ProjectId { get; init; }
    public int CanvasWidth { get; init; }
    public int CanvasHeight { get; init; }
    public double FrameRate { get; init; }
}

public sealed class UpdateCanvasHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorProjectsUnitOfWork unitOfWork
) : IHandler<UpdateCanvasCommand, Result>
{
    public async Task<Result> Handle(UpdateCanvasCommand command, CancellationToken ct)
    {
        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        project.UpdateCanvas(command.CanvasWidth, command.CanvasHeight, command.FrameRate);

        await using var scope = await unitOfWork.BeginAsync(ct);
        await projectRepository.UpdateAsync(project, ct);
        await scope.CommitAsync(ct);

        return Result.Ok();
    }
}

#endregion

#region Get Project

public sealed class ListProjectsQuery
{
    public Guid? UserId { get; init; }
}

public sealed class ListProjectsHandler(
    IDirectorProjectReadQueries readQueries
) : IHandler<ListProjectsQuery, Result<IReadOnlyCollection<DirectorProjectDto>>>
{
    public async Task<Result<IReadOnlyCollection<DirectorProjectDto>>> Handle(ListProjectsQuery query, CancellationToken ct) =>
        Result.Ok(await readQueries.ListAsync(query.UserId, ct));
}

public sealed class GetProjectQuery
{
    public Guid ProjectId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class GetProjectHandler(
    IDirectorProjectReadQueries readQueries
) : IHandler<GetProjectQuery, Result<DirectorProjectDto>>
{
    public async Task<Result<DirectorProjectDto>> Handle(GetProjectQuery query, CancellationToken ct)
    {
        var project = await readQueries.GetByIdAsync(query.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (query.UserId.HasValue && project.CreatedByUserId != query.UserId)
        {
            return Result.Fail("Project not found");
        }

        return Result.Ok(project);
    }
}

public sealed class GetProjectSnapshotQuery
{
    public Guid ProjectId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class GetProjectSnapshotHandler(
    IDirectorProjectReadQueries readQueries
) : IHandler<GetProjectSnapshotQuery, Result<DirectorProjectSnapshotDto>>
{
    public async Task<Result<DirectorProjectSnapshotDto>> Handle(GetProjectSnapshotQuery query, CancellationToken ct)
    {
        var project = await readQueries.GetByIdAsync(query.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (query.UserId.HasValue && project.CreatedByUserId != query.UserId)
        {
            return Result.Fail("Project not found");
        }

        return Result.Ok(new DirectorProjectSnapshotDto
            {
                ProjectId = project.ProjectId,
                Name = project.Name,
                Description = project.Description,
                CreatedByUserId = project.CreatedByUserId,
                CanvasWidth = project.CanvasWidth,
                CanvasHeight = project.CanvasHeight,
                FrameRate = project.FrameRate,
                CreatedAt = project.CreatedAt,
                UpdatedAt = project.UpdatedAt,
                Assets = project.Assets
            });
    }
}

#endregion

#region Project Assets

public sealed class GetProjectAssetsQuery
{
    public Guid ProjectId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class GetProjectAssetsHandler(
    IDirectorProjectReadQueries readQueries
) : IHandler<GetProjectAssetsQuery, Result<IReadOnlyCollection<DirectorAssetDto>>>
{
    public async Task<Result<IReadOnlyCollection<DirectorAssetDto>>> Handle(GetProjectAssetsQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await readQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var assets = await readQueries.GetAssetsAsync(query.ProjectId, ct);
        return Result.Ok(assets);
    }
}

public sealed class GetAssetSnapshotQuery
{
    public Guid ProjectId { get; init; }
    public Guid AssetId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class GetAssetSnapshotHandler(
    IDirectorProjectReadQueries readQueries
) : IHandler<GetAssetSnapshotQuery, Result<DirectorAssetSnapshotDto>>
{
    public async Task<Result<DirectorAssetSnapshotDto>> Handle(GetAssetSnapshotQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await readQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Asset not found");
        }

        var asset = await readQueries.GetAssetAsync(query.ProjectId, query.AssetId, ct);
        return asset is null
            ? Result.Fail("Asset not found")
            : Result.Ok(new DirectorAssetSnapshotDto
            {
                AssetId = asset.AssetId,
                ProjectId = asset.ProjectId,
                Name = asset.Name,
                OriginalFileName = asset.OriginalFileName,
                ContentType = asset.ContentType,
                StorageKey = asset.StorageKey,
                Checksum = asset.Checksum,
                SizeBytes = asset.SizeBytes,
                MetadataJson = asset.MetadataJson,
                Status = asset.Status,
                ProbeError = asset.ProbeError,
                DurationSeconds = asset.DurationSeconds,
                Width = asset.Width,
                Height = asset.Height,
                FrameRate = asset.FrameRate,
                CreatedAt = asset.CreatedAt,
                UpdatedAt = asset.UpdatedAt
            });
    }
}

public sealed class UploadAssetCommand
{
    public Guid ProjectId { get; init; }
    public required string Name { get; init; }
    public required string OriginalFileName { get; init; }
    public required string ContentType { get; init; }
    public required Stream Content { get; init; }
    public long SizeBytes { get; init; }
    public string? MetadataJson { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class UploadAssetHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorFileService fileService,
    IAssetProcessingService assetProcessing
) : IHandler<UploadAssetCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(UploadAssetCommand command, CancellationToken ct)
    {
        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (command.UserId.HasValue && project.CreatedByUserId != command.UserId)
        {
            return Result.Fail("Project not found");
        }

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return Result.Fail("Asset name is required");
        }

        if (string.IsNullOrWhiteSpace(command.OriginalFileName))
        {
            return Result.Fail("Original file name is required");
        }

        if (!string.IsNullOrWhiteSpace(command.MetadataJson) && !IsValidJsonObject(command.MetadataJson))
        {
            return Result.Fail("Metadata JSON must be a valid JSON object");
        }

        if (project.Assets.Any(asset => asset.Name.Equals(command.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return Result.Fail($"Asset '{command.Name.Trim()}' already exists in project");
        }

        using var tempDir = fileService.CreateTempDirectory($"{project.Id:N}/upload");
        var tempFilePath = tempDir.CreateFilePath($"{Guid.NewGuid():N}.upload");

        var checksum = await CopyUploadToTempAndHashAsync(command.Content, tempFilePath, ct);

        // Dedup by content hash (plan 06 #11): if an identical file is already in
        // the project, reuse it instead of storing a second copy.
        var duplicate = project.Assets.FirstOrDefault(a =>
            a.Status != DirectorAssetStatus.Archived &&
            !string.IsNullOrEmpty(a.Checksum) &&
            string.Equals(a.Checksum, checksum, StringComparison.OrdinalIgnoreCase));
        if (duplicate is not null)
        {
            return Result.Ok(duplicate.Id);
        }

        var asset = DirectorAssetModel.Create(
            project.Id,
            command.Name.Trim(),
            command.OriginalFileName.Trim(),
            command.ContentType.Trim(),
            command.SizeBytes,
            command.MetadataJson,
            checksum);

        // Probing + derivative generation run in the background so the upload
        // request returns immediately even for large files (plan 06 #6).
        asset.MarkProbing();

        var fileRef = ProjectFileRef.ForAsset(project.Id, asset.Id, command.OriginalFileName.Trim());
        await using (var uploadContent = File.OpenRead(tempFilePath))
        {
            await fileService.StoreAsync(fileRef, uploadContent, command.OriginalFileName.Trim(), command.ContentType.Trim(), ct: ct);
        }

        project.RegisterAsset(asset);

        await projectRepository.AddAssetAsync(asset, ct);
        await projectRepository.TouchAsync(project.Id, project.UpdatedAt, ct);

        assetProcessing.EnqueueProcessing(project.Id, asset.Id);

        return Result.Ok(asset.Id);
    }

    private static async Task<string> CopyUploadToTempAndHashAsync(Stream source, string tempFilePath, CancellationToken ct)
    {
        await using var target = File.Create(tempFilePath);
        using var sha256 = SHA256.Create();
        var buffer = new byte[128 * 1024];
        int read;

        while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct);
            sha256.TransformBlock(buffer, 0, read, null, 0);
        }

        sha256.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha256.Hash!).ToLowerInvariant();
    }

    private static bool IsValidJsonObject(string metadataJson)
    {
        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

public sealed class RegisterGeneratedAssetCommand
{
    public Guid ProjectId { get; init; }
    public required string Name { get; init; }
    public required string OriginalFileName { get; init; }
    public required string ContentType { get; init; }
    public required string SourceStorageKey { get; init; }
    public string? MetadataJson { get; init; }
    public Guid? UserId { get; init; }

    /// <summary>
    /// When true, the file is already at its final storage location (SourceStorageKey)
    /// and should not be copied or uploaded — only metadata tracked.
    /// </summary>
    public bool SkipCopy { get; init; }
}

public sealed class RegisterGeneratedAssetHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorFileService fileService,
    IDirectorAssetStorage assetStorage,
    IMediaProbeService metadataProbe
) : IHandler<RegisterGeneratedAssetCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RegisterGeneratedAssetCommand command, CancellationToken ct)
    {
        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (command.UserId.HasValue && project.CreatedByUserId != command.UserId)
        {
            return Result.Fail("Project not found");
        }

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return Result.Fail("Asset name is required");
        }

        if (string.IsNullOrWhiteSpace(command.OriginalFileName))
        {
            return Result.Fail("Original file name is required");
        }

        if (string.IsNullOrWhiteSpace(command.SourceStorageKey))
        {
            return Result.Fail("Source storage key is required");
        }

        if (!string.IsNullOrWhiteSpace(command.MetadataJson) && !IsValidJsonObject(command.MetadataJson))
        {
            return Result.Fail("Metadata JSON must be a valid JSON object");
        }

        var name = MakeUniqueAssetName(project.Assets, command.Name.Trim());
        var contentType = string.IsNullOrWhiteSpace(command.ContentType)
            ? "application/octet-stream"
            : command.ContentType.Trim();
        var originalFileName = command.OriginalFileName.Trim();

        if (command.SkipCopy)
        {
            // Idempotency: if an asset already points at this storage key, return it.
            var existing = project.Assets.FirstOrDefault(a =>
                string.Equals(a.StorageKey, command.SourceStorageKey, StringComparison.Ordinal));
            if (existing is not null)
                return Result.Ok(existing.Id);

            // Non-media files (text, json, etc.) don't need ffprobe — mark Ready directly.
            if (!IsMediaContentType(contentType))
            {
                var nonMediaAsset = RegisterAssetInPlace(project, name, originalFileName, contentType, command);
                nonMediaAsset.MarkProbeReady(null, null, null, null);
                await projectRepository.AddAssetAsync(nonMediaAsset, ct);
                await projectRepository.TouchAsync(project.Id, project.UpdatedAt, ct);
                return Result.Ok(nonMediaAsset.Id);
            }

            // Probe the file inline so the asset is created Ready with full metadata.
            using var skipCopyTempDir = fileService.CreateTempDirectory($"{project.Id:N}/generated");
            var skipCopyTempPath = skipCopyTempDir.CreateFilePath($"{Guid.NewGuid():N}.probe");
            try
            {
                await using (var src = await assetStorage.OpenReadAsync(command.SourceStorageKey, ct))
                await using (var dst = File.Create(skipCopyTempPath))
                    await src.CopyToAsync(dst, ct);

                var skipCopyProbe = await metadataProbe.ProbeAsync(skipCopyTempPath, originalFileName, contentType, ct);
                var inPlaceAsset = RegisterAssetInPlace(project, name, originalFileName, contentType, command);
                if (skipCopyProbe.IsSuccess)
                    inPlaceAsset.MarkProbeReady(skipCopyProbe.DurationSeconds, skipCopyProbe.Width, skipCopyProbe.Height, skipCopyProbe.FrameRate);
                else
                    inPlaceAsset.MarkProbeFailed(skipCopyProbe.Error ?? "Media probe failed.");
                await projectRepository.AddAssetAsync(inPlaceAsset, ct);
                await projectRepository.TouchAsync(project.Id, project.UpdatedAt, ct);
                return Result.Ok(inPlaceAsset.Id);
            }
            finally
            {
                if (File.Exists(skipCopyTempPath)) File.Delete(skipCopyTempPath);
            }
        }

        using var tempDir = fileService.CreateTempDirectory($"{project.Id:N}/generated");
        var tempFilePath = tempDir.CreateFilePath($"{Guid.NewGuid():N}.generated");

        string checksum;
        long sizeBytes;
        try
        {
            await using var source = await assetStorage.OpenReadAsync(command.SourceStorageKey, ct);
            (checksum, sizeBytes) = await CopySourceToTempAndHashAsync(source, tempFilePath, ct);
        }
        catch (FileNotFoundException)
        {
            return Result.Fail("Source artifact file not found");
        }
        catch (DirectoryNotFoundException)
        {
            return Result.Fail("Source artifact file not found");
        }

        var probe = await metadataProbe.ProbeAsync(
            tempFilePath,
            originalFileName,
            contentType,
            ct);

        var asset = DirectorAssetModel.Create(
            project.Id,
            name,
            originalFileName,
            contentType,
            sizeBytes,
            command.MetadataJson,
            checksum);

        if (probe.IsSuccess)
        {
            asset.MarkProbeReady(
                probe.DurationSeconds,
                probe.Width,
                probe.Height,
                probe.FrameRate);
        }
        else
        {
            asset.MarkProbeFailed(probe.Error ?? "Media probe failed.");
        }

        var fileRef = ProjectFileRef.ForAsset(project.Id, asset.Id, originalFileName);
        await using var uploadContent = File.OpenRead(tempFilePath);
        await fileService.StoreAsync(fileRef, uploadContent, originalFileName, contentType, ct: ct);

        project.RegisterAsset(asset);

        await projectRepository.AddAssetAsync(asset, ct);
        await projectRepository.TouchAsync(project.Id, project.UpdatedAt, ct);

        return Result.Ok(asset.Id);
    }

    private DirectorAssetModel RegisterAssetInPlace(
        DirectorProjectModel project,
        string name,
        string originalFileName,
        string contentType,
        RegisterGeneratedAssetCommand command)
    {
        // Create asset with the existing storage key — file is already in place.
        var asset = DirectorAssetModel.Restore(
            Guid.NewGuid(),
            project.Id,
            name,
            originalFileName,
            contentType,
            command.SourceStorageKey,
            null,    // checksum unknown — probe can compute it or leave null
            0,       // size unknown — probe will populate
            command.MetadataJson,
            DirectorAssetStatus.Uploaded,
            null, null, null, null, null,
            DateTime.UtcNow,
            DateTime.UtcNow);

        project.RegisterAsset(asset);
        return asset;
    }

    private static async Task<(string Checksum, long SizeBytes)> CopySourceToTempAndHashAsync(
        Stream source,
        string tempFilePath,
        CancellationToken ct)
    {
        await using var target = File.Create(tempFilePath);
        using var sha256 = SHA256.Create();
        var buffer = new byte[128 * 1024];
        int read;
        long sizeBytes = 0;

        while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct);
            sha256.TransformBlock(buffer, 0, read, null, 0);
            sizeBytes += read;
        }

        sha256.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return (Convert.ToHexString(sha256.Hash!).ToLowerInvariant(), sizeBytes);
    }

    private static bool IsMediaContentType(string contentType) =>
        contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ||
        contentType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) ||
        contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);

    private static bool IsValidJsonObject(string metadataJson)
    {
        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string MakeUniqueAssetName(IEnumerable<DirectorAssetModel> existingAssets, string requestedName)
    {
        var names = existingAssets
            .Select(asset => asset.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!names.Contains(requestedName))
        {
            return requestedName;
        }

        for (var suffix = 2; suffix < 1000; suffix++)
        {
            var candidate = $"{requestedName} ({suffix})";
            if (!names.Contains(candidate))
            {
                return candidate;
            }
        }

        return $"{requestedName} ({Guid.NewGuid():N})";
    }
}

public sealed class DownloadAssetQuery
{
    public Guid ProjectId { get; init; }
    public Guid AssetId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class DownloadAssetHandler(
    IDirectorProjectReadQueries readQueries,
    IDirectorAssetStorage assetStorage
) : IHandler<DownloadAssetQuery, Result<DirectorAssetDownloadResult>>
{
    public async Task<Result<DirectorAssetDownloadResult>> Handle(DownloadAssetQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await readQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Asset not found");
        }

        var asset = await readQueries.GetAssetAsync(query.ProjectId, query.AssetId, ct);
        if (asset is null)
        {
            return Result.Fail("Asset not found");
        }

        Stream content;
        try
        {
            // Read from the asset's actual StorageKey — for in-place (execution output) assets
            // the file lives at the artifact path, not the standard projects/{id}/assets/{assetId}/... path.
            content = await assetStorage.OpenReadAsync(asset.StorageKey, ct);
        }
        catch (FileNotFoundException)
        {
            return Result.Fail("Asset file not found");
        }
        catch (DirectoryNotFoundException)
        {
            return Result.Fail("Asset file not found");
        }

        return Result.Ok(new DirectorAssetDownloadResult
        {
            Content = content,
            ContentType = asset.ContentType,
            FileName = asset.OriginalFileName
        });
    }
}

public sealed class DownloadAssetDerivativeQuery
{
    public Guid ProjectId { get; init; }
    public Guid AssetId { get; init; }
    /// <summary>poster | sprite | peaks</summary>
    public required string Kind { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class DownloadAssetDerivativeHandler(
    IDirectorProjectReadQueries readQueries,
    IDirectorAssetStorage assetStorage
) : IHandler<DownloadAssetDerivativeQuery, Result<DirectorAssetDownloadResult>>
{
    public async Task<Result<DirectorAssetDownloadResult>> Handle(DownloadAssetDerivativeQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await readQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Asset not found");
        }

        var asset = await readQueries.GetAssetAsync(query.ProjectId, query.AssetId, ct);
        if (asset is null)
        {
            return Result.Fail("Asset not found");
        }

        var meta = DirectorAssetMetadata.Parse(asset.MetadataJson);
        var (key, contentType) = query.Kind switch
        {
            "poster" => (meta.PosterKey, "image/jpeg"),
            "sprite" => (meta.SpriteKey, "image/jpeg"),
            "peaks" => (meta.PeaksKey, "application/json"),
            _ => (null, "application/octet-stream")
        };

        if (string.IsNullOrWhiteSpace(key))
        {
            return Result.Fail("Asset file not found");
        }

        Stream content;
        try
        {
            content = await assetStorage.OpenReadAsync(key, ct);
        }
        catch (FileNotFoundException) { return Result.Fail("Asset file not found"); }
        catch (DirectoryNotFoundException) { return Result.Fail("Asset file not found"); }

        return Result.Ok(new DirectorAssetDownloadResult
        {
            Content = content,
            ContentType = contentType,
            FileName = $"{query.Kind}-{query.AssetId:N}"
        });
    }
}

public sealed class RegisterAssetFromUrlCommand
{
    public Guid ProjectId { get; init; }
    public required string Url { get; init; }
    public string? Name { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class RegisterAssetFromUrlHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorFileService fileService,
    IAssetProcessingService assetProcessing,
    IHttpClientFactory httpClientFactory
) : IHandler<RegisterAssetFromUrlCommand, Result<Guid>>
{
    private const long MaxBytes = 2L * 1024 * 1024 * 1024; // 2 GB

    public async Task<Result<Guid>> Handle(RegisterAssetFromUrlCommand command, CancellationToken ct)
    {
        if (!Uri.TryCreate(command.Url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return Result.Fail("A valid http(s) URL is required");
        }

        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (command.UserId.HasValue && project.CreatedByUserId != command.UserId)
        {
            return Result.Fail("Project not found");
        }

        var fileName = Path.GetFileName(uri.LocalPath);
        if (string.IsNullOrWhiteSpace(fileName)) fileName = "download";
        var name = string.IsNullOrWhiteSpace(command.Name)
            ? Path.GetFileNameWithoutExtension(fileName)
            : command.Name.Trim();
        if (string.IsNullOrWhiteSpace(name)) name = "Imported asset";

        if (project.Assets.Any(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            return Result.Fail($"Asset '{name}' already exists in project");
        }

        var client = httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(10);

        using var tempDir = fileService.CreateTempDirectory($"{project.Id:N}/url-import");
        var tempFilePath = tempDir.CreateFilePath($"{Guid.NewGuid():N}.upload");
        string contentType;
        long sizeBytes;

        try
        {
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                return Result.Fail($"Could not fetch URL ({(int)response.StatusCode})");
            }

            contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
            await using (var src = await response.Content.ReadAsStreamAsync(ct))
            await using (var dst = File.Create(tempFilePath))
            {
                var buffer = new byte[128 * 1024];
                long total = 0;
                int read;
                while ((read = await src.ReadAsync(buffer, ct)) > 0)
                {
                    total += read;
                    if (total > MaxBytes)
                    {
                        return Result.Fail("Remote file exceeds the 2 GB limit");
                    }
                    await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                }
                sizeBytes = total;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return Result.Fail($"Could not fetch URL: {ex.Message}");
        }

        var asset = DirectorAssetModel.Create(
            project.Id, name, fileName, contentType, sizeBytes,
            new DirectorAssetMetadata { Source = "url" }.ToJson(), checksum: null);
        asset.MarkProbing();

        var fileRef = ProjectFileRef.ForAsset(project.Id, asset.Id, fileName);
        await using (var content = File.OpenRead(tempFilePath))
        {
            await fileService.StoreAsync(fileRef, content, fileName, contentType, ct: ct);
        }

        project.RegisterAsset(asset);
        await projectRepository.AddAssetAsync(asset, ct);
        await projectRepository.TouchAsync(project.Id, project.UpdatedAt, ct);

        assetProcessing.EnqueueProcessing(project.Id, asset.Id);
        return Result.Ok(asset.Id);
    }
}

public sealed class ReplaceAssetCommand
{
    public Guid ProjectId { get; init; }
    public Guid AssetId { get; init; }
    public required string OriginalFileName { get; init; }
    public required string ContentType { get; init; }
    public required Stream Content { get; init; }
    public long SizeBytes { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class ReplaceAssetHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorFileService fileService,
    IDirectorAssetStorage assetStorage,
    IAssetProcessingService assetProcessing,
    IDirectorProjectsUnitOfWork unitOfWork
) : IHandler<ReplaceAssetCommand, Result>
{
    public async Task<Result> Handle(ReplaceAssetCommand command, CancellationToken ct)
    {
        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (command.UserId.HasValue && project.CreatedByUserId != command.UserId)
        {
            return Result.Fail("Project not found");
        }

        var asset = project.GetAsset(command.AssetId);
        if (asset is null)
        {
            return Result.Fail("Asset not found");
        }

        if (asset.Status == DirectorAssetStatus.Archived)
        {
            return Result.Fail("Archived assets cannot be replaced");
        }

        using var tempDir = fileService.CreateTempDirectory($"{project.Id:N}/replace");
        var tempFilePath = tempDir.CreateFilePath($"{Guid.NewGuid():N}.upload");
        var checksum = await CopyToTempAndHashAsync(command.Content, tempFilePath, ct);

        // Overwrite the bytes at the asset's existing StorageKey so every clip that
        // references this assetId picks up the new media (plan 06 #12).
        await using (var newContent = File.OpenRead(tempFilePath))
        {
            await assetStorage.UploadAsync(asset.StorageKey, newContent, ct);
        }

        asset.ReplaceFile(command.OriginalFileName.Trim(), command.ContentType.Trim(), command.SizeBytes, checksum);

        await using (var scope = await unitOfWork.BeginAsync(ct))
        {
            await projectRepository.UpdateAsync(project, ct);
            await scope.CommitAsync(ct);
        }

        assetProcessing.EnqueueProcessing(project.Id, asset.Id);
        return Result.Ok();
    }

    private static async Task<string> CopyToTempAndHashAsync(Stream source, string tempFilePath, CancellationToken ct)
    {
        await using var target = File.Create(tempFilePath);
        using var sha256 = SHA256.Create();
        var buffer = new byte[128 * 1024];
        int read;
        while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct);
            sha256.TransformBlock(buffer, 0, read, null, 0);
        }
        sha256.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha256.Hash!).ToLowerInvariant();
    }
}

public sealed class SetAssetTagsCommand
{
    public Guid ProjectId { get; init; }
    public Guid AssetId { get; init; }
    public required IReadOnlyCollection<string> Tags { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class SetAssetTagsHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorProjectsUnitOfWork unitOfWork
) : IHandler<SetAssetTagsCommand, Result>
{
    public async Task<Result> Handle(SetAssetTagsCommand command, CancellationToken ct)
    {
        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (command.UserId.HasValue && project.CreatedByUserId != command.UserId)
        {
            return Result.Fail("Project not found");
        }

        var asset = project.GetAsset(command.AssetId);
        if (asset is null)
        {
            return Result.Fail("Asset not found");
        }

        var tags = command.Tags
            .Select(t => t.Trim())
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(32)
            .ToArray();

        var meta = DirectorAssetMetadata.Parse(asset.MetadataJson) with { Tags = tags.Length > 0 ? tags : null };
        asset.SetMetadataJson(meta.ToJson());

        await using var scope = await unitOfWork.BeginAsync(ct);
        await projectRepository.UpdateAsync(project, ct);
        await scope.CommitAsync(ct);
        return Result.Ok();
    }
}

public sealed class RenameAssetCommand
{
    public Guid ProjectId { get; init; }
    public Guid AssetId { get; init; }
    public required string Name { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class RenameAssetHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorProjectsUnitOfWork unitOfWork
) : IHandler<RenameAssetCommand, Result>
{
    public async Task<Result> Handle(RenameAssetCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return Result.Fail("Asset name is required");
        }

        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (command.UserId.HasValue && project.CreatedByUserId != command.UserId)
        {
            return Result.Fail("Project not found");
        }

        try
        {
            project.RenameAsset(command.AssetId, command.Name);
        }
        catch (InvalidOperationException exception)
        {
            return Result.Fail(exception.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await projectRepository.UpdateAsync(project, ct);
        await scope.CommitAsync(ct);

        return Result.Ok();
    }
}

public sealed class ArchiveAssetCommand
{
    public Guid ProjectId { get; init; }
    public Guid AssetId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class ArchiveAssetHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorProjectsUnitOfWork unitOfWork
) : IHandler<ArchiveAssetCommand, Result>
{
    public async Task<Result> Handle(ArchiveAssetCommand command, CancellationToken ct)
    {
        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (command.UserId.HasValue && project.CreatedByUserId != command.UserId)
        {
            return Result.Fail("Project not found");
        }

        try
        {
            project.ArchiveAsset(command.AssetId);
        }
        catch (InvalidOperationException exception)
        {
            return Result.Fail(exception.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await projectRepository.UpdateAsync(project, ct);
        await scope.CommitAsync(ct);

        return Result.Ok();
    }
}

public sealed class RetryAssetProbeCommand
{
    public Guid ProjectId { get; init; }
    public Guid AssetId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class RetryAssetProbeHandler(
    IDirectorProjectRepository projectRepository,
    IAssetProcessingService assetProcessing,
    IDirectorProjectsUnitOfWork unitOfWork
) : IHandler<RetryAssetProbeCommand, Result>
{
    public async Task<Result> Handle(RetryAssetProbeCommand command, CancellationToken ct)
    {
        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (command.UserId.HasValue && project.CreatedByUserId != command.UserId)
        {
            return Result.Fail("Project not found");
        }

        var asset = project.GetAsset(command.AssetId);
        if (asset is null)
        {
            return Result.Fail("Asset not found");
        }

        if (asset.Status == DirectorAssetStatus.Archived)
        {
            return Result.Fail("Archived assets cannot be probed");
        }

        // Flip to Probing and let the background service re-probe + regenerate
        // derivatives, mirroring the upload flow (plan 06 #6).
        asset.MarkProbing();
        await using (var scope = await unitOfWork.BeginAsync(ct))
        {
            await projectRepository.UpdateAsync(project, ct);
            await scope.CommitAsync(ct);
        }

        assetProcessing.EnqueueProcessing(project.Id, asset.Id);
        return Result.Ok();
    }
}

public sealed class DeleteAssetCommand
{
    public Guid ProjectId { get; init; }
    public Guid AssetId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class DeleteAssetHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorFileService fileService,
    IDirectorProjectsUnitOfWork unitOfWork
) : IHandler<DeleteAssetCommand, Result>
{
    public async Task<Result> Handle(DeleteAssetCommand command, CancellationToken ct)
    {
        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (command.UserId.HasValue && project.CreatedByUserId != command.UserId)
        {
            return Result.Fail("Project not found");
        }

        var asset = project.GetAsset(command.AssetId);
        if (asset is null)
        {
            return Result.Fail("Asset not found");
        }

        project.RemoveAsset(command.AssetId);

        var fileRef = ProjectFileRef.ForAsset(project.Id, asset.Id, asset.OriginalFileName);
        await fileService.DeleteAsync(fileRef, ct);

        await using var scope = await unitOfWork.BeginAsync(ct);
        await projectRepository.UpdateAsync(project, ct);
        await projectRepository.DeleteAssetAsync(command.ProjectId, command.AssetId, ct);
        await scope.CommitAsync(ct);

        return Result.Ok();
    }
}

public sealed class DeleteProjectCommand
{
    public Guid ProjectId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class DeleteProjectHandler(
    IDirectorProjectRepository projectRepository,
    IDirectorFileService fileService,
    IDirectorProjectsUnitOfWork unitOfWork
) : IHandler<DeleteProjectCommand, Result>
{
    public async Task<Result> Handle(DeleteProjectCommand command, CancellationToken ct)
    {
        var project = await projectRepository.GetByIdAsync(command.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail("Project not found");
        }

        if (command.UserId.HasValue && project.CreatedByUserId != command.UserId)
        {
            return Result.Fail("Project not found");
        }

        project.MarkDeleted();

        foreach (var asset in project.Assets)
        {
            var fileRef = ProjectFileRef.ForAsset(project.Id, asset.Id, asset.OriginalFileName);
            await fileService.DeleteAsync(fileRef, ct);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        projectRepository.Remove(project);
        await scope.CommitAsync(ct);

        return Result.Ok();
    }
}

#endregion

