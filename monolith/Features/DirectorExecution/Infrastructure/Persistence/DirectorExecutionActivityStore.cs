using System.Text.Json;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;

public interface IDirectorExecutionActivityStore
{
    Task AppendAsync(
        Guid executionId,
        string activityType,
        string summary,
        Guid? executionNodeId,
        Guid? leaseId,
        object? details,
        CancellationToken ct);
}

public sealed class DirectorExecutionActivityStore(
    DirectorExecutionDbContext dbContext
) : IDirectorExecutionActivityStore
{
    public async Task AppendAsync(
        Guid executionId,
        string activityType,
        string summary,
        Guid? executionNodeId,
        Guid? leaseId,
        object? details,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var entity = new DirectorExecutionActivityEntity
        {
            Id = Guid.NewGuid(),
            ExecutionId = executionId,
            ExecutionNodeId = executionNodeId,
            LeaseId = leaseId,
            ActivityType = activityType.Trim(),
            Summary = summary.Trim(),
            DetailsJson = details is null ? null : JsonSerializer.Serialize(details),
            OccurredAt = now,
            CreatedAt = now
        };

        await dbContext.Activities.AddAsync(entity, ct);
        await dbContext.SaveChangesAsync(ct);
    }
}
