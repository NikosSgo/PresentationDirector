using FluentResults;
using LooselyCoupledMonolith.Features.Chat.Presentation.Dto;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.Chat.Presentation.Api;

internal static class ChatApiResultExtensions
{
    public static ActionResult<T> ToOk<T>(this Result<T> result, ControllerBase controller) =>
        result.IsSuccess ? controller.Ok(result.Value) : controller.BadRequest(ToErrorResponse(result.Errors));

    public static IActionResult ToNoContent(this Result result, ControllerBase controller) =>
        result.IsSuccess ? controller.NoContent() : controller.BadRequest(ToErrorResponse(result.Errors));

    public static ActionResult<ChatCreateResponse> ToChatCreated(
        this Result<Guid> result,
        ControllerBase controller)
    {
        if (result.IsFailed)
        {
            return controller.BadRequest(ToErrorResponse(result.Errors));
        }

        var url = $"/api/chats/{result.Value}";
        return controller.Created(url, new ChatCreateResponse(result.Value, url));
    }

    private static object ToErrorResponse(IReadOnlyList<IError> errors)
    {
        return new
        {
            Errors = errors.Select(error => error.Message).ToArray()
        };
    }
}
