using LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Persistence;

public sealed class DirectorAiDbContext(
    DbContextOptions<DirectorAiDbContext> options
) : DbContext(options)
{
    public DbSet<DirectorAiTraceEntity> Traces { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("director_ai");

        builder.Entity<DirectorAiTraceEntity>(trace =>
        {
            trace.HasKey(entity => entity.Id);
            trace.Property(entity => entity.Id).ValueGeneratedNever();
            trace.Property(entity => entity.ProjectId).IsRequired();
            trace.Property(entity => entity.ExecutionId);
            trace.Property(entity => entity.TraceType).HasMaxLength(128).IsRequired();
            trace.Property(entity => entity.Summary).HasMaxLength(512).IsRequired();
            trace.Property(entity => entity.DetailsJson).HasColumnType("jsonb");
            trace.Property(entity => entity.OccurredAt).IsRequired();
            trace.Property(entity => entity.CreatedAt).IsRequired();
            trace.HasIndex(entity => new { entity.ProjectId, entity.OccurredAt });
            trace.HasIndex(entity => new { entity.ProjectId, entity.ExecutionId, entity.OccurredAt });
        });
    }
}
