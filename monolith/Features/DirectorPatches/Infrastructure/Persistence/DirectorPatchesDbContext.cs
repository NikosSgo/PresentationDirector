using LooselyCoupledMonolith.Common.Application.Messaging;
using LooselyCoupledMonolith.Common.Application.Persistence;
using LooselyCoupledMonolith.Common.Domain;
using LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence;

public sealed class DirectorPatchesDbContext(
    DbContextOptions<DirectorPatchesDbContext> options,
    IDomainEventDispatcher domainEventDispatcher
) : DbContext(options),
    IDirectorPatchesUnitOfWork
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public DbSet<DirectorPatchEntity> Patches { get; set; } = null!;
    public DbSet<DirectorPatchOperationEntity> PatchOperations { get; set; } = null!;

    public async Task<IUnitOfWorkScope> BeginAsync(CancellationToken ct) =>
        new DirectorPatchesUnitOfWorkScope(this, domainEventDispatcher, await Database.BeginTransactionAsync(ct));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("director_patches");

        builder.Entity<DirectorPatchEntity>(patch =>
        {
            patch.HasKey(entity => entity.Id);
            patch.Property(entity => entity.Id).ValueGeneratedNever();
            patch.Property(entity => entity.ProjectId).IsRequired();
            patch.Property(entity => entity.Status).IsRequired();
            patch.Property(entity => entity.ExecutionId);
            patch.HasIndex(entity => new { entity.ProjectId, entity.Id }).IsUnique();
            patch.HasMany(entity => entity.Operations)
                .WithOne(entity => entity.Patch)
                .HasForeignKey(entity => entity.PatchId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DirectorPatchOperationEntity>(operation =>
        {
            operation.HasKey(entity => entity.Id);
            operation.Property(entity => entity.Id).ValueGeneratedNever();
            operation.Property(entity => entity.SortOrder).IsRequired();
            operation.Property(entity => entity.OperationType).HasMaxLength(256).IsRequired();
            operation.Property(entity => entity.OperationVersion).IsRequired();
            operation.Property(entity => entity.PluginKey).HasMaxLength(256);
            operation.Property(entity => entity.PayloadJson).HasColumnType("jsonb").IsRequired();
            operation.Property(entity => entity.OutputsJson).HasColumnType("jsonb");
            operation.HasIndex(entity => new { entity.PatchId, entity.SortOrder }).IsUnique();
            operation.HasIndex(entity => new { entity.PatchId, entity.Id }).IsUnique();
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

public interface IDirectorPatchesUnitOfWork : Common.Application.IUnitOfWork
{
}

internal sealed class DirectorPatchesUnitOfWorkScope(
    DirectorPatchesDbContext dbContext,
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
