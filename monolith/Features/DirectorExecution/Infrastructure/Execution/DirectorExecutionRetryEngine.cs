using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

public sealed class DirectorExecutionRetryEngine(
    IServiceScopeFactory scopeFactory,
    ILogger<DirectorExecutionRetryEngine> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ProcessRetriesAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Retry engine iteration failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }

    private async Task ProcessRetriesAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IDirectorExecutionRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IDirectorExecutionUnitOfWork>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDirectorExecutionDispatcher>();

        var failedExecutions = await repo.GetFailedWithRetryableNodesAsync(ct);

        foreach (var execution in failedExecutions)
        {
            foreach (var node in execution.Nodes.Where(execution.ShouldRetryNode))
            {
                var delay = execution.GetRetryDelay(node);
                var elapsed = DateTime.UtcNow - node.UpdatedAt;
                if (elapsed < delay)
                    continue;

                node.RecordRetry();
                await using var save = await unitOfWork.BeginAsync(ct);
                await repo.UpdateAsync(execution, ct);
                await save.CommitAsync(ct);

                await dispatcher.DispatchReadyAsync(execution.ProjectId, execution.Id, ct);

                logger.LogInformation(
                    "Auto-retry: execution {ExecId} node {NodeId} attempt {Attempt}/{Max} after {DelayMs}ms",
                    execution.Id, node.Id, node.RetryCount, execution.MaxRetryAttempts, delay.TotalMilliseconds);
            }
        }
    }
}
