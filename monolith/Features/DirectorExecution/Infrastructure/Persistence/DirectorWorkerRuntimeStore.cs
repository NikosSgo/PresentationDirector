using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;

public sealed record DirectorExecutionNodeLeaseRecord(
    Guid LeaseId,
    Guid ExecutionId,
    Guid ExecutionNodeId,
    int AttemptNumber,
    string WorkerCapability,
    string QueueName,
    string Status,
    string? WorkerId,
    string? WorkerName,
    DateTime LeaseExpiresAt,
    DateTime? ClaimedAt,
    DateTime? LastProgressAt,
    DateTime? CompletedAt,
    string? ErrorSummary,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public interface IDirectorWorkerRuntimeStore
{
    Task<DirectorExecutionNodeLeaseRecord> CreateQueuedLeaseAsync(
        Guid executionId,
        Guid executionNodeId,
        int attemptNumber,
        string workerCapability,
        string queueName,
        DateTime leaseExpiresAt,
        CancellationToken ct);

    Task<bool> TryClaimLeaseAsync(Guid leaseId, string workerId, string workerName, CancellationToken ct);
    Task<bool> ValidateOwnedLeaseAsync(Guid leaseId, string workerId, Guid executionId, Guid executionNodeId, CancellationToken ct);
    Task TouchLeaseProgressAsync(Guid leaseId, string workerId, double progress, CancellationToken ct);
    Task CompleteLeaseAsync(Guid leaseId, string workerId, CancellationToken ct);
    Task CancelLeaseAsync(Guid leaseId, string workerId, string? reason, CancellationToken ct);
    Task FailLeaseAsync(Guid leaseId, string workerId, string? errorSummary, CancellationToken ct);
    Task<IReadOnlyCollection<DirectorExecutionNodeLeaseRecord>> ListExpiredActiveLeasesAsync(CancellationToken ct);
    Task<bool> TryMarkLeaseExpiredAsync(Guid leaseId, CancellationToken ct);
    Task ExtendLeaseAsync(Guid leaseId, TimeSpan extension, CancellationToken ct);
    Task<IReadOnlyCollection<DirectorExecutionNodeLeaseRecord>> GetActiveLeasesForExecutionAsync(Guid executionId, CancellationToken ct);
}

public sealed class DirectorWorkerRuntimeStore(
    DirectorExecutionDbContext dbContext,
    IDirectorExecutionActivityStore activityStore,
    ILogger<DirectorWorkerRuntimeStore> logger
) : IDirectorWorkerRuntimeStore
{
    private static readonly TimeSpan LeaseRenewalDuration = TimeSpan.FromHours(1);

    public async Task<DirectorExecutionNodeLeaseRecord> CreateQueuedLeaseAsync(
        Guid executionId,
        Guid executionNodeId,
        int attemptNumber,
        string workerCapability,
        string queueName,
        DateTime leaseExpiresAt,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var entity = new DirectorExecutionNodeLeaseEntity
        {
            Id = Guid.NewGuid(),
            ExecutionId = executionId,
            ExecutionNodeId = executionNodeId,
            AttemptNumber = attemptNumber,
            WorkerCapability = workerCapability,
            QueueName = queueName,
            Status = "queued",
            LeaseExpiresAt = leaseExpiresAt,
            CreatedAt = now,
            UpdatedAt = now
        };

        await dbContext.NodeLeases.AddAsync(entity, ct);
        await dbContext.SaveChangesAsync(ct);
        await activityStore.AppendAsync(
            executionId,
            "worker.lease.queued",
            $"Queued node {executionNodeId} for worker capability '{workerCapability}'.",
            executionNodeId,
            entity.Id,
            new
            {
                attemptNumber,
                workerCapability,
                queueName,
                leaseExpiresAt
            },
            ct);

        return ToRecord(entity);
    }

    public async Task<bool> TryClaimLeaseAsync(Guid leaseId, string workerId, string workerName, CancellationToken ct)
    {
        var entity = await dbContext.NodeLeases.FirstOrDefaultAsync(item => item.Id == leaseId, ct);
        if (entity is null)
        {
            return false;
        }

        var now = DateTime.UtcNow;
        if (entity.LeaseExpiresAt <= now)
        {
            entity.Status = "expired";
            entity.UpdatedAt = now;
            await dbContext.SaveChangesAsync(ct);
            return false;
        }

        if (string.Equals(entity.Status, "completed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(entity.Status, "failed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(entity.Status, "released", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(entity.Status, "expired", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(entity.WorkerId) &&
            !string.Equals(entity.WorkerId, workerId, StringComparison.Ordinal))
        {
            return false;
        }

        entity.WorkerId = workerId;
        entity.WorkerName = workerName;
        entity.Status = "running";
        entity.ClaimedAt ??= now;
        entity.UpdatedAt = now;
        await dbContext.SaveChangesAsync(ct);
        await activityStore.AppendAsync(
            entity.ExecutionId,
            "worker.lease.claimed",
            $"Worker '{workerName}' claimed node {entity.ExecutionNodeId}.",
            entity.ExecutionNodeId,
            entity.Id,
            new
            {
                workerId,
                workerName,
                entity.AttemptNumber
            },
            ct);

        return true;
    }

    public async Task<bool> ValidateOwnedLeaseAsync(Guid leaseId, string workerId, Guid executionId, Guid executionNodeId, CancellationToken ct)
    {
        var entity = await dbContext.NodeLeases.AsNoTracking()
            .FirstOrDefaultAsync(item =>
                item.Id == leaseId &&
                item.ExecutionId == executionId &&
                item.ExecutionNodeId == executionNodeId, ct);

        if (entity is null)
        {
            return false;
        }

        var now = DateTime.UtcNow;
        return string.Equals(entity.WorkerId, workerId, StringComparison.Ordinal) &&
            string.Equals(entity.Status, "running", StringComparison.OrdinalIgnoreCase) &&
            entity.LeaseExpiresAt > now;
    }

    public async Task TouchLeaseProgressAsync(Guid leaseId, string workerId, double progress, CancellationToken ct)
    {
        var entity = await dbContext.NodeLeases.FirstOrDefaultAsync(item => item.Id == leaseId, ct)
            ?? throw new InvalidOperationException("Lease not found.");

        EnsureOwned(entity, workerId);
        var now = DateTime.UtcNow;
        entity.LastProgressAt = now;
        entity.LeaseExpiresAt = now.Add(LeaseRenewalDuration);
        entity.UpdatedAt = now;
        await dbContext.SaveChangesAsync(ct);
        await activityStore.AppendAsync(
            entity.ExecutionId,
            "worker.lease.progress",
            $"Node {entity.ExecutionNodeId} reported progress {progress:0.##}%.",
            entity.ExecutionNodeId,
            entity.Id,
            new
            {
                progress,
                workerId,
                leaseExpiresAt = entity.LeaseExpiresAt
            },
            ct);
    }

    public async Task CompleteLeaseAsync(Guid leaseId, string workerId, CancellationToken ct)
    {
        var entity = await dbContext.NodeLeases.FirstOrDefaultAsync(item => item.Id == leaseId, ct)
            ?? throw new InvalidOperationException("Lease not found.");

        EnsureOwned(entity, workerId);
        var now = DateTime.UtcNow;
        entity.Status = "completed";
        entity.CompletedAt = now;
        entity.UpdatedAt = now;
        await dbContext.SaveChangesAsync(ct);
        await activityStore.AppendAsync(
            entity.ExecutionId,
            "worker.lease.completed",
            $"Worker completed node {entity.ExecutionNodeId}.",
            entity.ExecutionNodeId,
            entity.Id,
            new
            {
                workerId,
                entity.AttemptNumber
            },
            ct);
    }

    public async Task CancelLeaseAsync(Guid leaseId, string workerId, string? reason, CancellationToken ct)
    {
        var entity = await dbContext.NodeLeases.FirstOrDefaultAsync(item => item.Id == leaseId, ct)
            ?? throw new InvalidOperationException("Lease not found.");

        EnsureOwned(entity, workerId);
        var now = DateTime.UtcNow;
        entity.Status = "canceled";
        entity.ErrorSummary = reason?.Trim();
        entity.CompletedAt = now;
        entity.UpdatedAt = now;
        await dbContext.SaveChangesAsync(ct);
        await activityStore.AppendAsync(
            entity.ExecutionId,
            "worker.lease.canceled",
            $"Worker canceled node {entity.ExecutionNodeId}.",
            entity.ExecutionNodeId,
            entity.Id,
            new
            {
                workerId,
                reason
            },
            ct);
    }

    public async Task FailLeaseAsync(Guid leaseId, string workerId, string? errorSummary, CancellationToken ct)
    {
        var entity = await dbContext.NodeLeases.FirstOrDefaultAsync(item => item.Id == leaseId, ct)
            ?? throw new InvalidOperationException("Lease not found.");

        EnsureOwned(entity, workerId);
        var now = DateTime.UtcNow;
        entity.Status = "failed";
        entity.ErrorSummary = errorSummary?.Trim();
        entity.CompletedAt = now;
        entity.UpdatedAt = now;
        await dbContext.SaveChangesAsync(ct);
        await activityStore.AppendAsync(
            entity.ExecutionId,
            "worker.lease.failed",
            $"Worker failed node {entity.ExecutionNodeId}.",
            entity.ExecutionNodeId,
            entity.Id,
            new
            {
                workerId,
                errorSummary
            },
            ct);
    }

    public async Task<IReadOnlyCollection<DirectorExecutionNodeLeaseRecord>> ListExpiredActiveLeasesAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var items = await dbContext.NodeLeases.AsNoTracking()
            .Where(item =>
                item.LeaseExpiresAt <= now &&
                (item.Status == "queued" || item.Status == "running"))
            .OrderBy(item => item.LeaseExpiresAt)
            .ToListAsync(ct);

        return items.Select(ToRecord).ToArray();
    }

    public async Task<bool> TryMarkLeaseExpiredAsync(Guid leaseId, CancellationToken ct)
    {
        var entity = await dbContext.NodeLeases.FirstOrDefaultAsync(item => item.Id == leaseId, ct);
        if (entity is null)
        {
            return false;
        }

        if (string.Equals(entity.Status, "expired", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(entity.Status, "completed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(entity.Status, "failed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(entity.Status, "released", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        entity.Status = "expired";
        entity.UpdatedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(ct);
        await activityStore.AppendAsync(
            entity.ExecutionId,
            "worker.lease.expired",
            $"Lease expired for node {entity.ExecutionNodeId}.",
            entity.ExecutionNodeId,
            entity.Id,
            new
            {
                entity.AttemptNumber,
                entity.WorkerId,
                entity.WorkerName
            },
            ct);
        return true;
    }

    private void EnsureOwned(DirectorExecutionNodeLeaseEntity entity, string workerId)
    {
        // Broker workers consume tasks from RabbitMQ without DB access and cannot call
        // TryClaimLeaseAsync — their first progress/completion event acts as the claim.
        if (string.Equals(entity.Status, "queued", StringComparison.OrdinalIgnoreCase) &&
            entity.LeaseExpiresAt > DateTime.UtcNow)
        {
            entity.Status = "running";
            entity.WorkerId = workerId;
            entity.ClaimedAt ??= DateTime.UtcNow;
        }

        if (!string.Equals(entity.Status, "running", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Lease is not owned by the current worker.");

        if (entity.LeaseExpiresAt <= DateTime.UtcNow)
            throw new InvalidOperationException("Lease has expired.");

        // Accept completions from a different worker ID — the worker may have restarted.
        // Update the entity so subsequent checks pass.
        if (!string.Equals(entity.WorkerId, workerId, StringComparison.Ordinal))
        {
            logger.LogWarning(
                "Lease {LeaseId} owned by {OldWorker} but claimed by {NewWorker} — accepting (worker restart).",
                entity.Id, entity.WorkerId, workerId);
            entity.WorkerId = workerId;
        }
    }

    public async Task<IReadOnlyCollection<DirectorExecutionNodeLeaseRecord>> GetActiveLeasesForExecutionAsync(
        Guid executionId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var items = await dbContext.NodeLeases.AsNoTracking()
            .Where(item =>
                item.ExecutionId == executionId &&
                item.Status == "running" &&
                item.LeaseExpiresAt > now)
            .ToListAsync(ct);

        return items.Select(ToRecord).ToArray();
    }

    public async Task ExtendLeaseAsync(Guid leaseId, TimeSpan extension, CancellationToken ct)
    {
        var entity = await dbContext.NodeLeases.FirstOrDefaultAsync(item => item.Id == leaseId, ct);
        if (entity is null)
        {
            return;
        }

        entity.LeaseExpiresAt = DateTime.UtcNow + extension;
        entity.UpdatedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(ct);
    }

    private static DirectorExecutionNodeLeaseRecord ToRecord(DirectorExecutionNodeLeaseEntity entity) =>
        new(
            entity.Id,
            entity.ExecutionId,
            entity.ExecutionNodeId,
            entity.AttemptNumber,
            entity.WorkerCapability,
            entity.QueueName,
            entity.Status,
            entity.WorkerId,
            entity.WorkerName,
            entity.LeaseExpiresAt,
            entity.ClaimedAt,
            entity.LastProgressAt,
            entity.CompletedAt,
            entity.ErrorSummary,
            entity.CreatedAt,
            entity.UpdatedAt);

}
