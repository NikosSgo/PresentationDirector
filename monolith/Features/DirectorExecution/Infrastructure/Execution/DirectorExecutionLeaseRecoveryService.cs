using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;
using StackExchange.Redis;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

public sealed class DirectorExecutionLeaseRecoveryService(
    IServiceScopeFactory scopeFactory,
    IConnectionMultiplexer? redis,
    ILogger<DirectorExecutionLeaseRecoveryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RecoverExpiredLeasesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Director execution lease recovery iteration failed.");
            }

            // Poll every 10s instead of 15s for faster recovery.
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
    }

    private async Task RecoverExpiredLeasesAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var runtimeStore = scope.ServiceProvider.GetRequiredService<IDirectorWorkerRuntimeStore>();
        var activityStore = scope.ServiceProvider.GetRequiredService<IDirectorExecutionActivityStore>();
        var executionRepository = scope.ServiceProvider.GetRequiredService<IDirectorExecutionRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IDirectorExecutionUnitOfWork>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDirectorExecutionDispatcher>();
        var redisDb = redis?.GetDatabase();

        var expiredLeases = await runtimeStore.ListExpiredActiveLeasesAsync(ct);
        if (expiredLeases.Count == 0)
        {
            return;
        }

        foreach (var lease in expiredLeases)
        {
            var execution = await executionRepository.GetByIdAsync(lease.ExecutionId, ct);
            if (execution is null)
            {
                continue;
            }

            var node = execution.Nodes.FirstOrDefault(n => n.Id == lease.ExecutionNodeId);
            if (node is null)
            {
                continue;
            }

            // 1. Verify worker liveness before assuming death.
            if (lease.WorkerId is not null && redisDb is not null)
            {
                var workerKey = $"worker:instance:{lease.WorkerId}";
                var workerAlive = await redisDb.KeyExistsAsync(workerKey);
                if (workerAlive)
                {
                    // Worker is still alive — just slow. Extend lease instead of redispatcing.
                    await runtimeStore.ExtendLeaseAsync(lease.LeaseId, TimeSpan.FromMinutes(5), ct);
                    logger.LogInformation(
                        "Worker {WorkerId} for lease {LeaseId} is alive — extending lease.",
                        lease.WorkerId, lease.LeaseId);
                    continue;
                }
            }

            // 2. Check re-dispatch cap.
            if (!node.CanRedispatch())
            {
                execution.FailNode(
                    lease.ExecutionNodeId,
                    $"Max redispatch attempts ({node.MaxRedispatchAttempts}) reached. Lease {lease.LeaseId} expired.");

                await using var failScope = await unitOfWork.BeginAsync(ct);
                await executionRepository.UpdateAsync(execution, ct);
                await failScope.CommitAsync(ct);

                logger.LogWarning(
                    "Node {NodeId} in execution {ExecId} exceeded max redispatch ({Max}). Failing.",
                    lease.ExecutionNodeId, execution.Id, node.MaxRedispatchAttempts);
                continue;
            }

            // 3. Try to mark and redispatch.
            if (!await runtimeStore.TryMarkLeaseExpiredAsync(lease.LeaseId, ct))
            {
                continue;
            }

            node.RecordRedispatch();

            if (node.Status is DirectorExecutionNodeModel.NodeStatus.Running or DirectorExecutionNodeModel.NodeStatus.Failed)
            {
                execution.ResetNodeForRedispatch(
                    lease.ExecutionNodeId,
                    $"Lease expired for attempt {lease.AttemptNumber}.");

                await using var commitScope = await unitOfWork.BeginAsync(ct);
                await executionRepository.UpdateAsync(execution, ct);
                await commitScope.CommitAsync(ct);
                await activityStore.AppendAsync(
                    execution.Id,
                    "worker.recovery.redispatch",
                    $"Recovered expired lease and reset node {lease.ExecutionNodeId} for redispatch.",
                    lease.ExecutionNodeId,
                    lease.LeaseId,
                    new
                    {
                        lease.AttemptNumber,
                        lease.WorkerId,
                        lease.WorkerName,
                        node.RedispatchCount,
                        node.MaxRedispatchAttempts
                    },
                    ct);

                var dispatchResult = await dispatcher.DispatchReadyAsync(execution.ProjectId, execution.Id, ct);
                if (dispatchResult.IsFailed)
                {
                    logger.LogWarning(
                        "Expired lease recovery could not redispatch execution {ExecutionId} node {ExecutionNodeId}: {Error}",
                        execution.Id,
                        lease.ExecutionNodeId,
                        string.Join("; ", dispatchResult.Errors.Select(e => e.Message)));
                }
                else
                {
                    logger.LogInformation(
                        "Recovered expired lease {LeaseId} and redispatched execution {ExecutionId} node {ExecutionNodeId} (attempt {Redispatch}/{Max}).",
                        lease.LeaseId,
                        execution.Id,
                        lease.ExecutionNodeId,
                        node.RedispatchCount,
                        node.MaxRedispatchAttempts);
                }
            }
        }
    }
}
