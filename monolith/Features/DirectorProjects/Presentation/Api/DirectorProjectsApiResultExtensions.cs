using FluentResults;
using LooselyCoupledMonolith.Features.DirectorProjects.Presentation.Dto;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorProjects.Presentation.Api;

internal static class DirectorProjectsApiResultExtensions
{
    public static ActionResult<DirectorProjectResponse> ToOk(
        this Result<DirectorProjectResponse> result,
        ControllerBase controller) =>
        result.IsSuccess ? controller.Ok(result.Value) : controller.BadRequest(ToErrorResponse(result.Errors));

    public static ActionResult<IReadOnlyCollection<DirectorAssetResponse>> ToOk(
        this Result<IReadOnlyCollection<DirectorAssetResponse>> result,
        ControllerBase controller) =>
        result.IsSuccess ? controller.Ok(result.Value) : controller.BadRequest(ToErrorResponse(result.Errors));

    public static IActionResult ToNoContent(this Result result, ControllerBase controller) =>
        result.IsSuccess ? controller.NoContent() : controller.BadRequest(ToErrorResponse(result.Errors));

    public static ActionResult<CreateProjectResponse> ToCreated(
        this Result<Guid> result,
        ControllerBase controller)
    {
        if (result.IsFailed)
        {
            return controller.BadRequest(ToErrorResponse(result.Errors));
        }

        var url = $"/api/director/projects/{result.Value}";
        return controller.Created(url, new CreateProjectResponse
        {
            ProjectId = result.Value,
            Url = url
        });
    }

    public static ActionResult<UploadAssetResponse> ToCreated(
        this Result<Guid> result,
        ControllerBase controller,
        Guid projectId)
    {
        if (result.IsFailed)
        {
            return controller.BadRequest(ToErrorResponse(result.Errors));
        }

        var url = $"/api/director/projects/{projectId}/assets/{result.Value}";
        return controller.Created(url, new UploadAssetResponse
        {
            AssetId = result.Value
        });
    }

    private static object ToErrorResponse(IReadOnlyList<IError> errors) =>
        new
        {
            Errors = errors.Select(error => error.Message).ToArray()
        };
}
