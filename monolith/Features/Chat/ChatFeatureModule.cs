using FluentResults;
using LooselyCoupledMonolith.Common.Application.Dto;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.Chat.Application.Dto;
using LooselyCoupledMonolith.Features.Chat.Application.Queries;
using LooselyCoupledMonolith.Features.Chat.Application.UseCases;
using LooselyCoupledMonolith.Features.Chat.Contracts.Commands;
using LooselyCoupledMonolith.Features.Chat.Domain.Aggregates;
using LooselyCoupledMonolith.Features.Chat.Infrastructure.Llm;
using LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence.Repositories;
using LooselyCoupledMonolith.Features.Chat.Presentation.Realtime;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.Chat;

public static class ChatFeatureModule
{
    public static IServiceCollection AddChatFeature(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<LlmBridgeOptions>(configuration.GetSection("LlmBridge"));
        services.AddHttpClient<ILlmBridgeClient, HttpLlmBridgeClient>();

        var connectionString = configuration.GetConnectionString("Chat");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'Chat' is not configured.");
        }

        return services.AddChatFeature(options => options.UseNpgsql(connectionString));
    }

    public static IServiceCollection AddChatFeature(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configurePersistence)
    {
        services.AddSignalR();
        services.AddDbContext<ChatDbContext>(configurePersistence);
        return services.AddChatFeatureServices();
    }

    private static IServiceCollection AddChatFeatureServices(this IServiceCollection services)
    {
        services.AddScoped<IChatRepository, ChatRepository>();
        services.AddScoped<IChatMessageRepository, ChatMessageRepository>();
        services.AddScoped<IChatMessageReadQueries, ChatMessageReadQueries>();
        services.AddScoped<IHandler<ChatActorSendMessageCommand, Result>, ChatActorSendMessageHandler>();
        services.AddScoped<IHandler<ChatCreateCommand, Result<Guid>>, ChatCreateHandler>();
        services.AddScoped<IHandler<ChatMessageSendCommand, Result>, ChatMessageSendHandler>();
        services.AddScoped<IHandler<ChatMessageUpdateCommand, Result>, ChatMessageUpdateHandler>();
        services.AddScoped<IHandler<ChatReadAccessQuery, Result>, ChatReadAccessQueryHandler>();
        services.AddScoped<
            IHandler<ChatMessageListQuery, Result<CursorPageResult<ChatMessageDto>>>,
            ChatMessageListCursorQueryHandler>();
        services.AddScoped<IHandler<ChatMessageByIdQuery, Result<ChatMessageDto>>, ChatMessageByIdQueryHandler>();

        return services;
    }

    public static IEndpointRouteBuilder MapChatFeature(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHub<ChatHub>(ChatHubRoutes.Chat);

        return endpoints;
    }
}
