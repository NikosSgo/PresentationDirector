using System.Text.Json;
using LooselyCoupledMonolith.Features.DirectorAI.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Persistence;

public interface IDirectorAiTraceStore
{
    Task AppendAsync(
        Guid projectId,
        string traceType,
        string summary,
        Guid? executionId,
        object? details,
        CancellationToken ct);
}

public sealed class DirectorAiTraceStore(
    DirectorAiDbContext dbContext
) : IDirectorAiTraceStore
{
    public async Task AppendAsync(
        Guid projectId,
        string traceType,
        string summary,
        Guid? executionId,
        object? details,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var entity = new DirectorAiTraceEntity
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            ExecutionId = executionId,
            TraceType = traceType.Trim(),
            Summary = summary.Trim(),
            DetailsJson = details is null ? null : JsonSerializer.Serialize(details),
            OccurredAt = now,
            CreatedAt = now
        };

        await dbContext.Traces.AddAsync(entity, ct);
        await dbContext.SaveChangesAsync(ct);
    }
}
