using LooselyCoupledMonolith.Features.Chat.Domain.Aggregates;
using LooselyCoupledMonolith.Features.Chat.Domain.Enums;
using LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Entities
{
    #region Chat Persistence Entities

    public class ChatEntity
    {
        public Guid Id { get; set; }
        public ChatState State { get; set; }
        public ChatFeature Features { get; set; }
        public List<ChatMessageEntity> Messages { get; set; } = [];
        public List<ChatParticipantEntity> Participants { get; set; } = [];
    }

    public sealed class ChatParticipantEntity
    {
        public Guid ChatId { get; set; }
        public ChatEntity? Chat { get; set; }
        public Guid UserId { get; set; }
        public ChatPermissions Permissions { get; set; }
    }

    #endregion
}

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Repositories
{
    using Entities;

    #region Chat Persistence Repositories

    public sealed class ChatRepository(
        ChatDbContext dbContext
    ) : IChatRepository
    {

        public async Task<ChatModel?> GetByIdAsync(Guid id, CancellationToken ct) =>
            ToModel(await QueryChats().FirstOrDefaultAsync(chat => chat.Id == id, ct));

        public async Task AddAsync(ChatModel chat, CancellationToken ct)
        {
            await dbContext.Chats.AddAsync(ToEntity(chat), ct);
            dbContext.EnqueueDomainEvents(chat.PullDomainEvents());
        }

        public async Task UpdateAsync(ChatModel chat, CancellationToken ct)
        {
            var entity = await QueryChats(track: true)
                .FirstOrDefaultAsync(storedChat => storedChat.Id == chat.Id, ct);

            if (entity is null)
            {
                await AddAsync(chat, ct);
                return;
            }

            entity.State = chat.State;
            entity.Features = chat.Features;
            SyncParticipants(chat, entity);
            dbContext.EnqueueDomainEvents(chat.PullDomainEvents());
        }

        public void Remove(ChatModel chat)
        {
            dbContext.Chats.Remove(ToEntity(chat));
        }

        private IQueryable<ChatEntity> QueryChats(bool track = false)
        {
            var query = dbContext.Chats.Include(chat => chat.Participants);
            return track ? query : query.AsNoTracking();
        }

        private static ChatModel? ToModel(ChatEntity? entity) =>
            entity is null ? null : ChatModel.Restore(
                entity.Id,
                entity.State,
                entity.Features,
                entity.Participants.Select(participant => new ChatParticipant(participant.UserId, participant.Permissions)));

        private static ChatEntity ToEntity(ChatModel model)
        {
            var entity = new ChatEntity
            {
                Id = model.Id,
                State = model.State,
                Features = model.Features
            };

            SyncParticipants(model, entity);
            return entity;
        }

        private static void SyncParticipants(ChatModel model, ChatEntity entity)
        {
            var participants = model.GetParticipants().ToDictionary(participant => participant.UserId);

            foreach (var participantEntity in entity.Participants.ToArray())
            {
                if (!participants.ContainsKey(participantEntity.UserId))
                {
                    entity.Participants.Remove(participantEntity);
                }
            }

            foreach (var participant in participants.Values)
            {
                var participantEntity = entity.Participants
                    .FirstOrDefault(storedParticipant => storedParticipant.UserId == participant.UserId);

                if (participantEntity is null)
                {
                    entity.Participants.Add(new ChatParticipantEntity
                    {
                        ChatId = model.Id,
                        UserId = participant.UserId,
                        Permissions = participant.Permissions
                    });
                    continue;
                }

                participantEntity.ChatId = model.Id;
                participantEntity.Permissions = participant.Permissions;
            }
        }
    }

    #endregion
}
