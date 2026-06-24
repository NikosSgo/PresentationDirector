using System.Net.Http.Json;
using DirectorWorkers.Contracts;

namespace DirectorWorkers;

public sealed class WorkerRegistrationService(
    WorkerRuntimeInfo info,
    IConfiguration config,
    ILogger<WorkerRegistrationService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var url = (config.GetConnectionString("Monolith")
            ?? config["Monolith:BaseUrl"]
            ?? "http://monolith:5118").TrimEnd('/');

        var payload = new
        {
            workerId = info.WorkerId,
            workerName = info.WorkerName,
            workerKind = info.WorkerKind,
            queueName = DirectorExecutionWorkerRouting.StandardQueue,
            capabilities = info.Capabilities,
            pluginKey = (string?)null,
        };

        for (int attempt = 1; attempt <= 5; attempt++)
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var response = await http.PostAsJsonAsync(
                    $"{url}/api/director/registry/capabilities/register-worker",
                    payload,
                    ct);

                if (response.IsSuccessStatusCode)
                {
                    logger.LogInformation(
                        "Worker {WorkerId} registered capabilities with monolith on attempt {Attempt}",
                        info.WorkerId, attempt);
                    return;
                }

                var body = await response.Content.ReadAsStringAsync(ct);
                logger.LogWarning(
                    "Registration attempt {Attempt}/5 failed: HTTP {Status} — {Body}",
                    attempt, (int)response.StatusCode, body[..Math.Min(200, body.Length)]);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Registration attempt {Attempt}/5 failed", attempt);
            }

            if (attempt < 5)
                await Task.Delay(3000 * attempt, ct);
        }

        logger.LogError(
            "Failed to register worker capabilities after 5 attempts — worker will still process tasks via Redis heartbeat");
    }
}
