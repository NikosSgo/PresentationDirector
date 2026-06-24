using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using LooselyCoupledMonolith.Common.Application.Dto;
using LooselyCoupledMonolith.Features.Chat.Application.Dto;
using LooselyCoupledMonolith.Features.Chat.Application.Queries;
using LooselyCoupledMonolith.Features.Chat.Application.UseCases;
using LooselyCoupledMonolith.Features.Chat.Contracts.Actors;
using LooselyCoupledMonolith.Features.Chat.Domain.Aggregates;
using LooselyCoupledMonolith.Features.Chat.Domain.Enums;
using LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Entities
{
    #region Message Persistence Entities

    public class ChatMessageEntity
    {
        public Guid Id { get; set; }

        [MaxLength(128)]
        public string SenderType { get; set; } = ChatActorTypes.User;

        [MaxLength(256)]
        public string SenderId { get; set; } = string.Empty;

        public Guid ChatId { get; set; }
        public ChatEntity? Chat { get; set; }
        public MessageState State { get; set; }

        [MaxLength(500)]
        public required string Text { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }

    #endregion
}

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Repositories
{
    using LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Entities;

    #region Message Persistence Repositories

    public sealed class ChatMessageRepository(
        ChatDbContext dbContext
    ) : IChatMessageRepository
    {
        public async Task<ChatMessageModel?> GetByIdAsync(Guid id, CancellationToken ct) =>
            ToModel(await QueryMessages().FirstOrDefaultAsync(message => message.Id == id, ct));

        public async Task AddAsync(ChatMessageModel chatMessage, CancellationToken ct)
        {
            await dbContext.Messages.AddAsync(ToEntity(chatMessage), ct);
            dbContext.EnqueueDomainEvents(chatMessage.PullDomainEvents());
        }

        public async Task UpdateAsync(ChatMessageModel chatMessage, CancellationToken ct)
        {
            var entity = await QueryMessages(track: true)
                .FirstOrDefaultAsync(message => message.Id == chatMessage.Id, ct);

            if (entity is null)
            {
                await AddAsync(chatMessage, ct);
                return;
            }

            entity.SenderType = chatMessage.Sender.Type;
            entity.SenderId = chatMessage.Sender.Id;
            entity.ChatId = chatMessage.ChatId;
            entity.State = chatMessage.State;
            entity.Text = chatMessage.Text;
            entity.CreatedAt = chatMessage.CreatedAt;
            entity.UpdatedAt = chatMessage.UpdatedAt;
            dbContext.EnqueueDomainEvents(chatMessage.PullDomainEvents());
        }

        public void Remove(ChatMessageModel chatMessage)
        {
            dbContext.Messages.Remove(ToEntity(chatMessage));
        }

        private IQueryable<ChatMessageEntity> QueryMessages(bool track = false)
        {
            var query = dbContext.Messages.AsQueryable();
            return track ? query : query.AsNoTracking();
        }

        private static ChatMessageModel? ToModel(ChatMessageEntity? entity) =>
            entity is null ? null : ChatMessageModel.Restore(
                entity.Id,
                new ChatActor(entity.SenderType, entity.SenderId),
                entity.ChatId,
                entity.State,
                entity.Text,
                entity.CreatedAt,
                entity.UpdatedAt);

        private static ChatMessageEntity ToEntity(ChatMessageModel model) =>
            new()
            {
                Id = model.Id,
                SenderType = model.Sender.Type,
                SenderId = model.Sender.Id,
                ChatId = model.ChatId,
                State = model.State,
                Text = model.Text,
                CreatedAt = model.CreatedAt,
                UpdatedAt = model.UpdatedAt
            };
    }

    public sealed class ChatMessageReadQueries(
        ChatDbContext dbContext
    ) : IChatMessageReadQueries
    {
        public async Task<CursorPageResult<ChatMessageDto>> GetCursorPageAsync(
            ChatMessageListQuery query,
            CancellationToken ct)
        {
            var messages = dbContext.Messages
                .AsNoTracking()
                .Where(message => message.ChatId == query.ChatId);

            messages = ApplyFilter(messages, query);
            messages = ApplyCursor(messages, query);
            messages = ApplySort(messages, query.Sort);

            var pageSize = query.Pagination.Limit;
            var pageItems = await messages
                .Take(pageSize + 1)
                .ToListAsync(ct);

            var hasNextPage = pageItems.Count > pageSize;
            var items = pageItems.Take(pageSize).ToList();

            return new CursorPageResult<ChatMessageDto>
            {
                Items = items.Select(ToDto).ToList(),
                Limit = pageSize,
                NextCursor = hasNextPage && items.Count > 0 ? EncodeCursor(items[^1]) : null
            };
        }

        public async Task<ChatMessageDto?> GetByIdAsync(
            Guid chatId,
            Guid messageId,
            CancellationToken ct)
        {
            var entity = await dbContext.Messages
                .AsNoTracking()
                .FirstOrDefaultAsync(message => message.ChatId == chatId && message.Id == messageId, ct);

            return entity is null ? null : ToDto(entity);
        }

        private static IQueryable<ChatMessageEntity> ApplyFilter(
            IQueryable<ChatMessageEntity> queryable,
            ChatMessageListQuery query)
        {
            if (!query.Filter.IncludeDeleted)
            {
                queryable = queryable.Where(message => message.State != MessageState.Deleted);
            }

            if (query.Filter.Sender is { } sender)
            {
                queryable = queryable.Where(message =>
                    message.SenderType == sender.Type &&
                    message.SenderId == sender.Id);
            }

            if (!string.IsNullOrWhiteSpace(query.Filter.Text))
            {
                queryable = queryable.Where(message => message.Text.Contains(query.Filter.Text));
            }

            if (query.Filter.CreatedAt?.From is { } from)
            {
                queryable = queryable.Where(message => message.CreatedAt >= from.UtcDateTime);
            }

            if (query.Filter.CreatedAt?.To is { } to)
            {
                queryable = queryable.Where(message => message.CreatedAt <= to.UtcDateTime);
            }

            return queryable;
        }

        private static IQueryable<ChatMessageEntity> ApplyCursor(
            IQueryable<ChatMessageEntity> queryable,
            ChatMessageListQuery query)
        {
            var cursor = DecodeCursor(query.Pagination.Cursor);
            if (cursor is null)
            {
                return queryable;
            }

            return query.Sort switch
            {
                ChatMessageSort.OldestFirst => queryable.Where(message =>
                    message.CreatedAt > cursor.CreatedAt ||
                    message.CreatedAt == cursor.CreatedAt && message.Id.CompareTo(cursor.Id) > 0),
                _ => queryable.Where(message =>
                    message.CreatedAt < cursor.CreatedAt ||
                    message.CreatedAt == cursor.CreatedAt && message.Id.CompareTo(cursor.Id) < 0)
            };
        }

        private static IQueryable<ChatMessageEntity> ApplySort(
            IQueryable<ChatMessageEntity> queryable,
            ChatMessageSort sort) =>
            sort switch
            {
                ChatMessageSort.OldestFirst => queryable.OrderBy(message => message.CreatedAt).ThenBy(message => message.Id),
                _ => queryable.OrderByDescending(message => message.CreatedAt).ThenByDescending(message => message.Id)
            };

        private static ChatMessageDto ToDto(ChatMessageEntity entity) =>
            new()
            {
                Id = entity.Id,
                CreatedAt = entity.CreatedAt,
                UpdatedAt = entity.UpdatedAt,
                Sender = new ChatActorModel(entity.SenderType, entity.SenderId),
                Text = entity.Text,
                State = entity.State
            };

        private static string EncodeCursor(ChatMessageEntity entity)
        {
            var payload = JsonSerializer.Serialize(new CursorPayload(entity.CreatedAt, entity.Id));
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(payload));
        }

        private static CursorPayload? DecodeCursor(string? cursor)
        {
            if (string.IsNullOrWhiteSpace(cursor))
            {
                return null;
            }

            try
            {
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
                return JsonSerializer.Deserialize<CursorPayload>(json);
            }
            catch
            {
                return null;
            }
        }

        private sealed record CursorPayload(DateTime CreatedAt, Guid Id);
    }

    #endregion
}
