using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentResults;
using Microsoft.Extensions.Options;

namespace LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Llm;

public interface IDirectorExternalAssistantClient
{
    Task<Result<DirectorExternalAssistantResponse>> RespondAsync(
        DirectorExternalAssistantRequest request,
        CancellationToken ct);
}

public sealed class HttpDirectorExternalAssistantClient(
    HttpClient httpClient,
    IOptions<DirectorExternalAssistantOptions> options,
    ILogger<HttpDirectorExternalAssistantClient> logger
) : IDirectorExternalAssistantClient
{
    public async Task<Result<DirectorExternalAssistantResponse>> RespondAsync(
        DirectorExternalAssistantRequest request,
        CancellationToken ct)
    {
        var url = options.Value.RespondUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return Result.Fail("DirectorAI external RespondUrl is not configured.");
        }

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(request)
        };

        if (!string.IsNullOrWhiteSpace(request.AccessToken))
        {
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.AccessToken);
        }

        try
        {
            using var response = await httpClient.SendAsync(httpRequest, ct);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(ct);
                return Result.Fail(
                    $"DirectorAI external request failed with status {(int)response.StatusCode}: {errorBody}");
            }

            var payload = await response.Content.ReadFromJsonAsync<DirectorExternalAssistantResponse>(cancellationToken: ct);
            return payload is null
                ? Result.Fail("DirectorAI external service returned an empty response body.")
                : Result.Ok(payload);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to call external DirectorAI service.");
            return Result.Fail($"Failed to call external DirectorAI service: {ex.Message}");
        }
    }
}
