using FluentResults;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Presentation.Api;

internal static class DirectorRegistryApiResultExtensions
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

    private static object ToErrorResponse(IReadOnlyList<IError> errors) =>
        new
        {
            Errors = errors.Select(error => error.Message).ToArray()
        };
}
