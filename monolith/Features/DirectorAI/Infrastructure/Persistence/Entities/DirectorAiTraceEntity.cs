using System.Text.Json;

namespace LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Persistence.Entities;

public sealed class DirectorAiTraceEntity
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public Guid? ExecutionId { get; set; }

    public string TraceType { get; set; } = "";

    public string Summary { get; set; } = "";

    public string? DetailsJson { get; set; }

    public DateTime OccurredAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
