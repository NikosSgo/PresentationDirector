using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.Auth.Application.Services;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorProjects.Presentation.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorProjects.Presentation.Api;

[ApiController]
[Authorize]
[Route("api/director/projects")]
public sealed class DirectorProjectsApiController(
    ICurrentUser currentUser,
    IHandler<ListProjectsQuery, Result<IReadOnlyCollection<DirectorProjectDto>>> listProjects,
    IHandler<CreateProjectCommand, Result<Guid>> createProject,
    IHandler<GetProjectQuery, Result<DirectorProjectDto>> getProject,
    IHandler<GetProjectAssetsQuery, Result<IReadOnlyCollection<DirectorAssetDto>>> getProjectAssets,
    IHandler<DeleteProjectCommand, Result> deleteProject,
    IHandler<UploadAssetCommand, Result<Guid>> uploadAsset,
    IHandler<DownloadAssetQuery, Result<DirectorAssetDownloadResult>> downloadAsset,
    IHandler<DownloadAssetDerivativeQuery, Result<DirectorAssetDownloadResult>> downloadAssetDerivative,
    IHandler<RenameAssetCommand, Result> renameAsset,
    IHandler<ReplaceAssetCommand, Result> replaceAsset,
    IHandler<SetAssetTagsCommand, Result> setAssetTags,
    IHandler<ArchiveAssetCommand, Result> archiveAsset,
    IHandler<RetryAssetProbeCommand, Result> retryAssetProbe,
    IHandler<DeleteAssetCommand, Result> deleteAsset,
    IHandler<UpdateCanvasCommand, Result> updateCanvas,
    IHandler<RegisterGeneratedAssetCommand, Result<Guid>> registerGeneratedAsset,
    IHandler<RegisterAssetFromUrlCommand, Result<Guid>> registerAssetFromUrl
) : ControllerBase
{
    [HttpGet("")]
    public Task<IActionResult> ListProjects(CancellationToken ct) =>
        WithUser(async userId =>
        {
            var result = await listProjects.Handle(new ListProjectsQuery { UserId = userId }, ct);

            if (result.IsFailed)
            {
                return BadRequest(new { Errors = result.Errors.Select(error => error.Message).ToArray() });
            }

            return Ok(result.Value.Select(project => new DirectorProjectResponse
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
                Assets = project.Assets.Select(asset => asset.ToResponse()).ToArray()
            }).ToArray());
        });

    [HttpPost("")]
    public Task<ActionResult<CreateProjectResponse>> CreateProject(
        [FromBody] CreateProjectRequest request,
        CancellationToken ct) =>
        WithUser(async userId => (await createProject.Handle(new CreateProjectCommand
        {
            Name = request.Name,
            Description = request.Description,
            CanvasWidth = request.CanvasWidth,
            CanvasHeight = request.CanvasHeight,
            FrameRate = request.FrameRate,
            CreatedByUserId = currentUser.UserId
        }, ct)).ToCreated(this));

    [HttpPatch("{projectId:guid}/canvas")]
    public async Task<IActionResult> UpdateCanvas(
        Guid projectId,
        [FromBody] UpdateCanvasRequest request,
        CancellationToken ct)
    {
        var result = await updateCanvas.Handle(new UpdateCanvasCommand
        {
            ProjectId = projectId,
            CanvasWidth = request.CanvasWidth,
            CanvasHeight = request.CanvasHeight,
            FrameRate = request.FrameRate
        }, ct);

        if (result.IsFailed)
        {
            return BadRequest(new { Errors = result.Errors.Select(error => error.Message).ToArray() });
        }

        return NoContent();
    }

    [HttpGet("{projectId:guid}")]
    public Task<IActionResult> GetProject(
        Guid projectId,
        CancellationToken ct) =>
        WithUser(async userId =>
        {
            var result = await getProject.Handle(new GetProjectQuery
            {
                ProjectId = projectId,
                UserId = userId
            }, ct);

            if (result.IsFailed)
            {
                return BadRequest(new { Errors = result.Errors.Select(error => error.Message).ToArray() });
            }

            var project = result.Value;
            return Ok(new DirectorProjectResponse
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
                Assets = project.Assets.Select(asset => asset.ToResponse()).ToArray()
            });
        });

    [HttpGet("{projectId:guid}/assets")]
    public Task<IActionResult> GetProjectAssets(
        Guid projectId,
        CancellationToken ct) =>
        WithUser(async userId =>
        {
            var result = await getProjectAssets.Handle(new GetProjectAssetsQuery
            {
                ProjectId = projectId,
                UserId = userId
            }, ct);

            return result.IsSuccess
                ? Ok(result.Value.Select(asset => asset.ToResponse()).ToArray())
                : BadRequest(new { Errors = result.Errors.Select(error => error.Message).ToArray() });
        });

    [HttpDelete("{projectId:guid}")]
    public Task<IActionResult> DeleteProject(
        Guid projectId,
        CancellationToken ct) =>
        WithUser(async userId => (await deleteProject.Handle(new DeleteProjectCommand
        {
            ProjectId = projectId,
            UserId = userId
        }, ct)).ToNoContent(this));

    [HttpPost("{projectId:guid}/assets")]
    [RequestSizeLimit(long.MaxValue)]
    public Task<ActionResult<UploadAssetResponse>> UploadAsset(
        Guid projectId,
        [FromForm] UploadAssetRequest request,
        CancellationToken ct) =>
        WithUser(async userId =>
        {
            await using var content = request.File.OpenReadStream();
            var command = new UploadAssetCommand
            {
                ProjectId = projectId,
                UserId = userId,
                Name = request.Name ?? Path.GetFileNameWithoutExtension(request.File.FileName),
                OriginalFileName = request.File.FileName,
                ContentType = request.ContentType ?? request.File.ContentType ?? "application/octet-stream",
                Content = content,
                SizeBytes = request.File.Length,
                MetadataJson = request.MetadataJson
            };

            var result = await uploadAsset.Handle(command, ct);
            return result.ToCreated(this, projectId);
        });

    [HttpGet("{projectId:guid}/assets/{assetId:guid}")]
    public Task<IActionResult> DownloadAsset(
        Guid projectId,
        Guid assetId,
        CancellationToken ct) =>
        WithUser(async userId =>
        {
            var result = await downloadAsset.Handle(new DownloadAssetQuery
            {
                ProjectId = projectId,
                AssetId = assetId,
                UserId = userId
            }, ct);

            if (result.IsFailed)
            {
                var errors = result.Errors.Select(error => error.Message).ToArray();
                return errors.Contains("Asset file not found", StringComparer.OrdinalIgnoreCase)
                    ? NotFound(new { Errors = errors })
                    : BadRequest(new { Errors = errors });
            }

            // enableRangeProcessing lets the browser issue Range requests (seekable
            // playback / partial fetches) instead of pulling the whole file (plan 06 #8).
            return File(result.Value.Content, result.Value.ContentType, result.Value.FileName, enableRangeProcessing: true);
        });

    [HttpGet("{projectId:guid}/assets/{assetId:guid}/derivative/{kind}")]
    public Task<IActionResult> DownloadAssetDerivative(
        Guid projectId,
        Guid assetId,
        string kind,
        CancellationToken ct) =>
        WithUser(async userId =>
        {
            var result = await downloadAssetDerivative.Handle(new DownloadAssetDerivativeQuery
            {
                ProjectId = projectId,
                AssetId = assetId,
                Kind = kind,
                UserId = userId
            }, ct);

            if (result.IsFailed)
            {
                return NotFound(new { Errors = result.Errors.Select(error => error.Message).ToArray() });
            }

            return File(result.Value.Content, result.Value.ContentType);
        });

    [HttpPatch("{projectId:guid}/assets/{assetId:guid}")]
    public Task<IActionResult> RenameAsset(
        Guid projectId,
        Guid assetId,
        [FromBody] RenameAssetRequest request,
        CancellationToken ct) =>
        WithUser(async userId => (await renameAsset.Handle(new RenameAssetCommand
        {
            ProjectId = projectId,
            AssetId = assetId,
            Name = request.Name,
            UserId = userId
        }, ct)).ToNoContent(this));

    [HttpPost("{projectId:guid}/assets/{assetId:guid}/file")]
    [RequestSizeLimit(long.MaxValue)]
    public Task<IActionResult> ReplaceAsset(
        Guid projectId,
        Guid assetId,
        [FromForm] ReplaceAssetRequest request,
        CancellationToken ct) =>
        WithUser(async userId =>
        {
            await using var content = request.File.OpenReadStream();
            return (await replaceAsset.Handle(new ReplaceAssetCommand
            {
                ProjectId = projectId,
                AssetId = assetId,
                OriginalFileName = request.File.FileName,
                ContentType = request.ContentType ?? request.File.ContentType ?? "application/octet-stream",
                Content = content,
                SizeBytes = request.File.Length,
                UserId = userId
            }, ct)).ToNoContent(this);
        });

    [HttpPost("{projectId:guid}/assets:import-from-url")]
    public Task<IActionResult> ImportAssetFromUrl(
        Guid projectId,
        [FromBody] ImportAssetFromUrlRequest request,
        CancellationToken ct) =>
        WithUser(async userId =>
        {
            var result = await registerAssetFromUrl.Handle(new RegisterAssetFromUrlCommand
            {
                ProjectId = projectId,
                Url = request.Url,
                Name = request.Name,
                UserId = userId
            }, ct);

            return result.IsSuccess
                ? Ok(new { assetId = result.Value })
                : BadRequest(new { Errors = result.Errors.Select(e => e.Message).ToArray() });
        });

    [HttpPut("{projectId:guid}/assets/{assetId:guid}/tags")]
    public Task<IActionResult> SetAssetTags(
        Guid projectId,
        Guid assetId,
        [FromBody] SetAssetTagsRequest request,
        CancellationToken ct) =>
        WithUser(async userId => (await setAssetTags.Handle(new SetAssetTagsCommand
        {
            ProjectId = projectId,
            AssetId = assetId,
            Tags = request.Tags,
            UserId = userId
        }, ct)).ToNoContent(this));

    [HttpPost("{projectId:guid}/assets:register-from-storage")]
    public async Task<IActionResult> RegisterAssetFromStorage(
        Guid projectId,
        [FromBody] RegisterAssetFromStorageRequest request,
        CancellationToken ct)
    {
        var result = await registerGeneratedAsset.Handle(new RegisterGeneratedAssetCommand
        {
            ProjectId = projectId,
            Name = request.Name,
            OriginalFileName = request.OriginalFileName,
            ContentType = request.ContentType,
            SourceStorageKey = request.StorageKey,
            MetadataJson = request.MetadataJson,
            UserId = ScopeUserId,
            SkipCopy = true,
        }, ct);

        return result.IsSuccess
            ? Ok(new { assetId = result.Value })
            : BadRequest(new { errors = result.Errors.Select(e => e.Message) });
    }

    [HttpPost("{projectId:guid}/assets/{assetId:guid}:archive")]
    public Task<IActionResult> ArchiveAsset(
        Guid projectId,
        Guid assetId,
        CancellationToken ct) =>
        WithUser(async userId => (await archiveAsset.Handle(new ArchiveAssetCommand
        {
            ProjectId = projectId,
            AssetId = assetId,
            UserId = userId
        }, ct)).ToNoContent(this));

    [HttpPost("{projectId:guid}/assets/{assetId:guid}:retry-probe")]
    public Task<IActionResult> RetryAssetProbe(
        Guid projectId,
        Guid assetId,
        CancellationToken ct) =>
        WithUser(async userId => (await retryAssetProbe.Handle(new RetryAssetProbeCommand
        {
            ProjectId = projectId,
            AssetId = assetId,
            UserId = userId
        }, ct)).ToNoContent(this));

    [HttpDelete("{projectId:guid}/assets/{assetId:guid}")]
    public Task<IActionResult> DeleteAsset(
        Guid projectId,
        Guid assetId,
        CancellationToken ct) =>
        WithUser(async userId => (await deleteAsset.Handle(new DeleteAssetCommand
        {
            ProjectId = projectId,
            AssetId = assetId,
            UserId = userId
        }, ct)).ToNoContent(this));

    // app-admin (including the orchestrator service account) is not scoped to its own projects:
    // passing a null userId bypasses the per-owner filter so it can read/build any project. Creates
    // still record the real currentUser.UserId for attribution.
    private Guid? ScopeUserId => currentUser.IsInRole("app-admin") ? null : currentUser.UserId;

    private Task<ActionResult<T>> WithUser<T>(Func<Guid?, Task<ActionResult<T>>> action) =>
        action(ScopeUserId);

    private Task<IActionResult> WithUser(Func<Guid?, Task<IActionResult>> action) =>
        action(ScopeUserId);
}

internal static class DirectorProjectsAssetResponseExtensions
{
    public static DirectorAssetResponse ToResponse(this DirectorAssetDto asset) =>
        new()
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
        };
}
