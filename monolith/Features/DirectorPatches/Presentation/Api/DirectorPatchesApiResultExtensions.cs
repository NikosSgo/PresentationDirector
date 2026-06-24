using FluentResults;
using LooselyCoupledMonolith.Features.DirectorPatches.Presentation.Dto;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorPatches.Presentation.Api;

internal static class DirectorPatchesApiResultExtensions
{
    public static ActionResult<T> ToOk<T>(this Result<T> result, ControllerBase controller) =>
        result.IsSuccess ? controller.Ok(result.Value) : controller.BadRequest(ToErrorResponse(result.Errors));

    public static IActionResult ToNoContent(this Result result, ControllerBase controller) =>
        result.IsSuccess ? controller.NoContent() : controller.BadRequest(ToErrorResponse(result.Errors));

    public static ActionResult<TOut> Convert<TIn, TOut>(
        this ActionResult<TIn> result,
        Func<TIn, TOut> map)
    {
        if (result.Result is not null)
        {
            return new ActionResult<TOut>(result.Result);
        }

        return new ActionResult<TOut>(map(result.Value!));
    }

    public static ActionResult<CreatePatchResponse> ToCreated(
        this Result<Guid> result,
        ControllerBase controller,
        Guid projectId)
    {
        if (result.IsFailed)
        {
            return controller.BadRequest(ToErrorResponse(result.Errors));
        }

        var url = $"/api/director/projects/{projectId}/patches/{result.Value}";
        return controller.Created(url, new CreatePatchResponse
        {
            PatchId = result.Value,
            Url = url
        });
    }

    private static object ToErrorResponse(IReadOnlyList<IError> errors) =>
        new
        {
            Errors = errors.Select(error => error.Message).ToArray()
        };
}
