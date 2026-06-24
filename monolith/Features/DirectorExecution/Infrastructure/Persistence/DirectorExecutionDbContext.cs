using LooselyCoupledMonolith.Common.Application.Messaging;
using LooselyCoupledMonolith.Common.Application.Persistence;
using LooselyCoupledMonolith.Common.Domain;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;

public sealed class DirectorExecutionDbContext(
    DbContextOptions<DirectorExecutionDbContext> options,
    IDomainEventDispatcher domainEventDispatcher
) : DbContext(options),
    IDirectorExecutionUnitOfWork
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public DbSet<DirectorExecutionEntity> Executions { get; set; } = null!;
    public DbSet<DirectorExecutionNodeEntity> ExecutionNodes { get; set; } = null!;
    public DbSet<DirectorExecutionLinkEntity> ExecutionLinks { get; set; } = null!;
    public DbSet<DirectorArtifactEntity> Artifacts { get; set; } = null!;
    public DbSet<DirectorExecutionNodeLeaseEntity> NodeLeases { get; set; } = null!;
    public DbSet<DirectorExecutionActivityEntity> Activities { get; set; } = null!;

    public async Task<IUnitOfWorkScope> BeginAsync(CancellationToken ct) =>
        new DirectorExecutionUnitOfWorkScope(this, domainEventDispatcher, await Database.BeginTransactionAsync(ct));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("director_execution");

        builder.Entity<DirectorExecutionEntity>(execution =>
        {
            execution.HasKey(entity => entity.Id);
            execution.Property(entity => entity.Id).ValueGeneratedNever();
            execution.Property(entity => entity.ErrorSummary).HasMaxLength(2000);
            execution.Property(entity => entity.ProjectId).IsRequired();
            execution.Property(entity => entity.PatchId).IsRequired();
            execution.Property(entity => entity.AttemptNumber).IsRequired();
            execution.Property(entity => entity.Status).IsRequired();
            execution.HasIndex(entity => new { entity.ProjectId, entity.Id }).IsUnique();
            execution.HasIndex(entity => new { entity.ProjectId, entity.PatchId, entity.AttemptNumber }).IsUnique();
            execution.HasIndex(entity => entity.RetryOfExecutionId);
            execution.HasMany(entity => entity.Nodes)
                .WithOne(entity => entity.Execution)
                .HasForeignKey(entity => entity.ExecutionId)
                .OnDelete(DeleteBehavior.Cascade);
            execution.HasMany(entity => entity.Artifacts)
                .WithOne(entity => entity.Execution)
                .HasForeignKey(entity => entity.ExecutionId)
                .OnDelete(DeleteBehavior.Cascade);
            execution.HasMany(entity => entity.Leases)
                .WithOne(entity => entity.Execution)
                .HasForeignKey(entity => entity.ExecutionId)
                .OnDelete(DeleteBehavior.Cascade);
            execution.HasMany(entity => entity.Activities)
                .WithOne(entity => entity.Execution)
                .HasForeignKey(entity => entity.ExecutionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DirectorExecutionNodeEntity>(node =>
        {
            node.HasKey(entity => entity.Id);
            node.Property(entity => entity.Id).ValueGeneratedNever();
            node.Property(entity => entity.OperationType).HasMaxLength(256).IsRequired();
            node.Property(entity => entity.WorkerCapability).HasMaxLength(256).IsRequired();
            node.Property(entity => entity.PluginKey).HasMaxLength(256);
            node.Property(entity => entity.InstructionJson).HasColumnType("jsonb").IsRequired();
            node.Property(entity => entity.MetadataJson).HasColumnType("jsonb");
            node.Property(entity => entity.ErrorMessage).HasMaxLength(2000);
            node.HasIndex(entity => new { entity.ExecutionId, entity.SortOrder }).IsUnique();
            node.HasMany(entity => entity.Dependencies)
                .WithOne(entity => entity.ExecutionNode)
                .HasForeignKey(entity => entity.ExecutionNodeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DirectorExecutionLinkEntity>(link =>
        {
            link.HasKey(entity => new { entity.ExecutionNodeId, entity.DependsOnNodeId });
            link.HasIndex(entity => new { entity.ExecutionNodeId, entity.DependsOnNodeId }).IsUnique();
        });

        builder.Entity<DirectorArtifactEntity>(artifact =>
        {
            artifact.HasKey(entity => entity.Id);
            artifact.Property(entity => entity.Id).ValueGeneratedNever();
            artifact.Property(entity => entity.Name).HasMaxLength(256).IsRequired();
            artifact.Property(entity => entity.Kind).HasMaxLength(128).IsRequired();
            artifact.Property(entity => entity.StorageKey).HasMaxLength(1024);
            artifact.Property(entity => entity.MetadataJson).HasColumnType("jsonb");
            artifact.HasIndex(entity => new { entity.ExecutionId, entity.Id }).IsUnique();
        });

        builder.Entity<DirectorExecutionNodeLeaseEntity>(lease =>
        {
            lease.HasKey(entity => entity.Id);
            lease.Property(entity => entity.Id).ValueGeneratedNever();
            lease.Property(entity => entity.WorkerCapability).HasMaxLength(256).IsRequired();
            lease.Property(entity => entity.QueueName).HasMaxLength(256).IsRequired();
            lease.Property(entity => entity.Status).HasMaxLength(64).IsRequired();
            lease.Property(entity => entity.WorkerId).HasMaxLength(128);
            lease.Property(entity => entity.WorkerName).HasMaxLength(256);
            lease.Property(entity => entity.ErrorSummary).HasMaxLength(2000);
            lease.HasIndex(entity => new { entity.ExecutionId, entity.ExecutionNodeId, entity.AttemptNumber });
            lease.HasIndex(entity => new { entity.WorkerId, entity.Status });
        });

        builder.Entity<DirectorExecutionActivityEntity>(activity =>
        {
            activity.HasKey(entity => entity.Id);
            activity.Property(entity => entity.Id).ValueGeneratedNever();
            activity.Property(entity => entity.ActivityType).HasMaxLength(128).IsRequired();
            activity.Property(entity => entity.Summary).HasMaxLength(512).IsRequired();
            activity.Property(entity => entity.DetailsJson).HasColumnType("jsonb");
            activity.HasIndex(entity => new { entity.ExecutionId, entity.OccurredAt });
            activity.HasIndex(entity => new { entity.ExecutionId, entity.ExecutionNodeId, entity.OccurredAt });
        });
    }

    internal void EnqueueDomainEvents(IEnumerable<IDomainEvent> domainEvents) =>
        _domainEvents.AddRange(domainEvents);

    internal IReadOnlyCollection<IDomainEvent> PullDomainEvents() => DrainDomainEvents();

    internal void ClearDomainEvents() => _domainEvents.Clear();

    private IDomainEvent[] DrainDomainEvents()
    {
        var domainEvents = _domainEvents.ToArray();
        _domainEvents.Clear();
        return domainEvents;
    }
}

public interface IDirectorExecutionUnitOfWork : Common.Application.IUnitOfWork
{
}

internal sealed class DirectorExecutionUnitOfWorkScope(
    DirectorExecutionDbContext dbContext,
    IDomainEventDispatcher domainEventDispatcher,
    IDbContextTransaction transaction
) : IUnitOfWorkScope
{
    private bool _committed;

    public async Task CommitAsync(CancellationToken ct)
    {
        if (_committed)
        {
            throw new InvalidOperationException("Transaction has already been committed.");
        }

        await dbContext.SaveChangesAsync(ct);
        var domainEvents = dbContext.PullDomainEvents();
        await transaction.CommitAsync(ct);
        _committed = true;

        if (domainEvents.Count > 0)
        {
            await domainEventDispatcher.DispatchAsync(domainEvents, ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_committed)
            {
                dbContext.ClearDomainEvents();
                await transaction.RollbackAsync();
            }
        }
        finally
        {
            await transaction.DisposeAsync();
        }
    }
}
