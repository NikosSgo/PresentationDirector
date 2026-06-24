using LooselyCoupledMonolith.Common.Application.Messaging;
using LooselyCoupledMonolith.Common.Application.Persistence;
using LooselyCoupledMonolith.Common.Domain;
using LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence;

public class ChatDbContext(
    DbContextOptions<ChatDbContext> options,
    IDomainEventDispatcher domainEventDispatcher
) :
    DbContext(options),
    Common.Application.IUnitOfWork
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public DbSet<ChatMessageEntity> Messages { get; set; }
    public DbSet<ChatEntity> Chats { get; set; }
    public DbSet<ChatParticipantEntity> Participants { get; set; }

    public async Task<IUnitOfWorkScope> BeginAsync(CancellationToken ct) =>
        new ChatUnitOfWorkScope(this, domainEventDispatcher, await Database.BeginTransactionAsync(ct));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("chat");

        builder.Entity<ChatEntity>(chat =>
        {
            chat.HasKey(entity => entity.Id);
            chat.Property(entity => entity.Id).ValueGeneratedNever();
            chat.Property(entity => entity.State).HasConversion<string>().HasMaxLength(64);
            chat.Property(entity => entity.Features).HasConversion<int>();

            chat.HasMany(entity => entity.Messages)
                .WithOne(entity => entity.Chat)
                .HasForeignKey(entity => entity.ChatId)
                .OnDelete(DeleteBehavior.Cascade);

            chat.HasMany(entity => entity.Participants)
                .WithOne(entity => entity.Chat)
                .HasForeignKey(entity => entity.ChatId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ChatMessageEntity>(message =>
        {
            message.HasKey(entity => entity.Id);
            message.Property(entity => entity.Id).ValueGeneratedNever();
            message.Property(entity => entity.SenderType).HasMaxLength(128).IsRequired();
            message.Property(entity => entity.SenderId).HasMaxLength(256).IsRequired();
            message.Property(entity => entity.State).HasConversion<string>().HasMaxLength(64);
            message.Property(entity => entity.Text).HasMaxLength(500).IsRequired();
            message.HasIndex(entity => new { entity.ChatId, entity.CreatedAt, entity.Id });
            message.HasIndex(entity => new { entity.ChatId, entity.SenderType, entity.SenderId });
        });

        builder.Entity<ChatParticipantEntity>(participant =>
        {
            participant.HasKey(entity => new { entity.ChatId, entity.UserId });
            participant.HasIndex(entity => entity.UserId);
            participant.Property(entity => entity.Permissions).HasConversion<int>();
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

internal sealed class ChatUnitOfWorkScope(
    ChatDbContext dbContext,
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
