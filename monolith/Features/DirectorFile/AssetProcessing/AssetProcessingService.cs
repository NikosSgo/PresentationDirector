using System.Globalization;
using System.Text;
using LooselyCoupledMonolith.Features.DirectorFile.Models;
using LooselyCoupledMonolith.Features.DirectorFile.Storage;
using LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LooselyCoupledMonolith.Features.DirectorFile.AssetProcessing;

public interface IAssetProcessingService
{
    /// <summary>Fire-and-forget: probe + derivatives in the background so uploads return immediately.</summary>
    void EnqueueProcessing(Guid projectId, Guid assetId);

    /// <summary>Probe the asset, generate derivatives, and persist the result. Used inline (retry) or in the background.</summary>
    Task ProcessAsync(Guid projectId, Guid assetId, CancellationToken ct);
}

public sealed class AssetProcessingService(
    IServiceScopeFactory scopeFactory,
    IMediaProbeService probeService,
    IAssetDerivativeGenerator derivativeGenerator,
    IDirectorAssetStorage storage,
    ILogger<AssetProcessingService> logger
) : IAssetProcessingService
{
    public void EnqueueProcessing(Guid projectId, Guid assetId)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await ProcessAsync(projectId, assetId, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Background asset processing failed for {AssetId}", assetId);
            }
        });
    }

    public async Task ProcessAsync(Guid projectId, Guid assetId, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IDirectorProjectRepository>();
        var fileService = scope.ServiceProvider.GetRequiredService<IDirectorFileService>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IDirectorProjectsUnitOfWork>();

        async Task SaveAsync(DirectorProjects.Domain.Aggregates.DirectorProjectModel p)
        {
            await using var uow = await unitOfWork.BeginAsync(ct);
            await repository.UpdateAsync(p, ct);
            await uow.CommitAsync(ct);
        }

        var project = await repository.GetByIdAsync(projectId, ct);
        var asset = project?.GetAsset(assetId);
        if (project is null || asset is null)
        {
            logger.LogWarning("Asset processing: asset {AssetId} not found", assetId);
            return;
        }

        using var temp = fileService.CreateTempDirectory($"{projectId:N}/process");
        var localPath = temp.CreateFilePath("source");
        try
        {
            await using (var src = await storage.OpenReadAsync(asset.StorageKey, ct))
            await using (var dst = File.Create(localPath))
            {
                await src.CopyToAsync(dst, ct);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Asset processing: could not read stored file for {AssetId}", assetId);
            asset.MarkProbeFailed("Stored file could not be read.");
            await SaveAsync(project);
            return;
        }

        var probe = await probeService.ProbeAsync(localPath, asset.OriginalFileName, asset.ContentType, ct);
        if (!probe.IsSuccess)
        {
            asset.MarkProbeFailed(probe.Error ?? "Media probe failed.");
            await SaveAsync(project);
            return;
        }

        // Best-effort derivatives — never fail probing because of them.
        var meta = DirectorAssetMetadata.Parse(asset.MetadataJson).WithProbe(probe);
        meta = meta with { Source = meta.Source ?? "uploaded" };
        try
        {
            var keyDir = StorageDir(asset.StorageKey);
            var derived = await derivativeGenerator.GenerateAsync(localPath, probe, temp.Path, ct);

            if (derived.PosterPath is not null)
                meta = meta with { PosterKey = await UploadFileAsync($"{keyDir}/poster.jpg", derived.PosterPath, ct) };
            if (derived.SpritePath is not null)
                meta = meta with { SpriteKey = await UploadFileAsync($"{keyDir}/sprite.jpg", derived.SpritePath, ct), SpriteFrames = derived.SpriteFrames };
            if (derived.Peaks is not null)
                meta = meta with { PeaksKey = await UploadPeaksAsync($"{keyDir}/peaks.json", derived.Peaks, ct) };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Asset derivative generation failed for {AssetId}", assetId);
        }

        asset.MarkProbeReady(probe.DurationSeconds, probe.Width, probe.Height, probe.FrameRate);
        asset.SetMetadataJson(meta.ToJson());
        await SaveAsync(project);
    }

    private async Task<string> UploadFileAsync(string key, string localPath, CancellationToken ct)
    {
        await using var fs = File.OpenRead(localPath);
        await storage.UploadAsync(key, fs, ct);
        return key;
    }

    private async Task<string> UploadPeaksAsync(string key, float[] peaks, CancellationToken ct)
    {
        var sb = new StringBuilder(peaks.Length * 5 + 2);
        sb.Append('[');
        for (var i = 0; i < peaks.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(peaks[i].ToString("0.###", CultureInfo.InvariantCulture));
        }
        sb.Append(']');
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(sb.ToString()));
        await storage.UploadAsync(key, ms, ct);
        return key;
    }

    private static string StorageDir(string storageKey)
    {
        var idx = storageKey.LastIndexOf('/');
        return idx > 0 ? storageKey[..idx] : storageKey;
    }
}
