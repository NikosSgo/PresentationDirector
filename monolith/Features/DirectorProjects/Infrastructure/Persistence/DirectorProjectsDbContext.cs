using LooselyCoupledMonolith.Common.Application.Messaging;
using LooselyCoupledMonolith.Common.Application.Persistence;
using LooselyCoupledMonolith.Common.Domain;
using LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence;

public sealed class DirectorProjectsDbContext(
    DbContextOptions<DirectorProjectsDbContext> options,
    IDomainEventDispatcher domainEventDispatcher
) : DbContext(options),
    IDirectorProjectsUnitOfWork
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public DbSet<DirectorProjectEntity> Projects { get; set; } = null!;
    public DbSet<DirectorAssetEntity> Assets { get; set; } = null!;

    public Task<IUnitOfWorkScope> BeginAsync(CancellationToken ct) =>
        Task.FromResult<IUnitOfWorkScope>(new DirectorProjectsUnitOfWorkScope(this, domainEventDispatcher));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("director_projects");

        builder.Entity<DirectorProjectEntity>(project =>
        {
            project.HasKey(entity => entity.Id);
            project.Property(entity => entity.Id).ValueGeneratedNever();
            project.Property(entity => entity.Name).HasMaxLength(256).IsRequired();
            project.Property(entity => entity.Description).HasMaxLength(1000);
            project.HasMany(entity => entity.Assets)
                .WithOne(entity => entity.Project)
                .HasForeignKey(entity => entity.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DirectorAssetEntity>(asset =>
        {
            asset.HasKey(entity => entity.Id);
            asset.Property(entity => entity.Id).ValueGeneratedNever();
            asset.Property(entity => entity.Name).HasMaxLength(256).IsRequired();
            asset.Property(entity => entity.OriginalFileName).HasMaxLength(512).IsRequired();
            asset.Property(entity => entity.ContentType).HasMaxLength(128).IsRequired();
            asset.Property(entity => entity.StorageKey).HasMaxLength(1024).IsRequired();
            asset.Property(entity => entity.Checksum).HasMaxLength(256);
            asset.Property(entity => entity.MetadataJson).HasColumnType("jsonb");
            asset.Property(entity => entity.Status).IsRequired();
            asset.Property(entity => entity.ProbeError).HasMaxLength(2000);
            asset.HasIndex(entity => new { entity.ProjectId, entity.Name }).IsUnique();
            asset.HasIndex(entity => new { entity.ProjectId, entity.Id });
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

public interface IDirectorProjectsUnitOfWork : Common.Application.IUnitOfWork;

internal sealed class DirectorProjectsUnitOfWorkScope(
    DirectorProjectsDbContext dbContext,
    IDomainEventDispatcher domainEventDispatcher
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
        _committed = true;

        if (domainEvents.Count > 0)
        {
            await domainEventDispatcher.DispatchAsync(domainEvents, ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_committed)
        {
            dbContext.ClearDomainEvents();
        }

        await ValueTask.CompletedTask;
    }
}
