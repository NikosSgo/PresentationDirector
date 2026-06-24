using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorAI.Application.AutoChapters;
using LooselyCoupledMonolith.Features.DirectorAI.Application.EditCommand;
using LooselyCoupledMonolith.Features.DirectorAI.Application.AutoPauses;
using LooselyCoupledMonolith.Features.DirectorAI.Application.AutoSubtitles;
using LooselyCoupledMonolith.Features.DirectorAI.Application.MotionGraphic;
using LooselyCoupledMonolith.Features.DirectorAI.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorAI.Application.Services;
using LooselyCoupledMonolith.Features.DirectorAI.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Chat;
using LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Llm;
using LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorAI;

public static class DirectorAIFeatureModule
{
    public static IServiceCollection AddDirectorAIFeature(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DirectorAssistantChatBridgeOptions>(configuration.GetSection("DirectorAI:ChatBridge"));
        services.Configure<DirectorExternalAssistantOptions>(configuration.GetSection("DirectorAI:ExternalLlm"));

        services.AddHttpClient<IDirectorExternalAssistantClient, HttpDirectorExternalAssistantClient>();
        services.AddHttpClient<EditCommandService>(c => c.Timeout = TimeSpan.FromMinutes(5));

        // Auto-* services are now thin dispatchers — no HttpClient needed
        services.AddScoped<AutoSubtitlesService>();
        services.AddScoped<AutoPausesService>();
        services.AddScoped<AutoChaptersService>();
        services.AddScoped<MotionGraphicService>();

        var chatBridgeEnabled = configuration.GetValue<bool>("DirectorAI:ChatBridge:Enabled");
        services.AddScoped<IDirectorAssistantBridge, NoopDirectorAssistantBridge>();
        if (chatBridgeEnabled)
        {
            services.AddScoped<IDirectorAssistantBridge, DirectorAssistantChatBridge>();
        }

        services.AddDbContext<DirectorAiDbContext>((serviceProvider, options) =>
        {
            var configuration = serviceProvider.GetRequiredService<IConfiguration>();
            var connectionString = configuration.GetConnectionString("Director");
            options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "director_ai"));
        });
        services.AddScoped<IDirectorAiTraceStore, DirectorAiTraceStore>();

        services.AddScoped<IHandler<AskDirectorAssistantQuery, Result<DirectorAssistantResponseDto>>, AskDirectorAssistantHandler>();

        return services;
    }
}
