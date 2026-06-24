using System.Net.Http.Json;
using FluentResults;
using Microsoft.Extensions.Options;

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Llm;

public interface ILlmBridgeClient
{
    Task<Result<LlmBridgeGenerateResponse>> GenerateResponseAsync(
        LlmBridgeGenerateRequest request,
        CancellationToken ct);
}

public sealed class HttpLlmBridgeClient(
    HttpClient httpClient,
    IOptions<LlmBridgeOptions> options,
    ILogger<HttpLlmBridgeClient> logger
) : ILlmBridgeClient
{
    public async Task<Result<LlmBridgeGenerateResponse>> GenerateResponseAsync(
        LlmBridgeGenerateRequest request,
        CancellationToken ct)
    {
        var url = options.Value.GenerateResponseUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return Result.Fail("LlmBridge GenerateResponseUrl is not configured.");
        }

        try
        {
            using var response = await httpClient.PostAsJsonAsync(url, request, cancellationToken: ct);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(ct);
                return Result.Fail(
                    $"LlmBridge request failed with status {(int)response.StatusCode}: {errorBody}");
            }

            var payload = await response.Content.ReadFromJsonAsync<LlmBridgeGenerateResponse>(cancellationToken: ct);
            return payload is null
                ? Result.Fail("LlmBridge returned an empty response body.")
                : Result.Ok(payload);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to call external LLM bridge.");
            return Result.Fail($"Failed to call external LLM bridge: {ex.Message}");
        }
    }
}

