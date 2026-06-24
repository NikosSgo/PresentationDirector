using FluentResults;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Presentation.Api;

internal static class DirectorExecutionApiResultExtensions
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

    public static ActionResult<CreateExecutionResponse> ToCreated(
        this Result<Guid> result,
        ControllerBase controller,
        Guid projectId)
    {
        if (result.IsFailed)
        {
            return controller.BadRequest(ToErrorResponse(result.Errors));
        }

        var url = $"/api/director/projects/{projectId}/executions/{result.Value}";
        return controller.Created(url, new CreateExecutionResponse
        {
            ExecutionId = result.Value,
            Url = url
        });
    }

    private static object ToErrorResponse(IReadOnlyList<IError> errors) =>
        new
        {
            Errors = errors.Select(error => error.Message).ToArray()
        };
}

public sealed class CreateExecutionResponse
{
    public Guid ExecutionId { get; set; }
    public string Url { get; set; } = string.Empty;
}
