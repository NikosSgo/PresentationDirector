using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Repositories;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Realtime;
using LooselyCoupledMonolith.Features.DirectorExecution.Presentation.Realtime;
using LooselyCoupledMonolith.Common.Infrastructure.Redis;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;

namespace LooselyCoupledMonolith.Features.DirectorExecution;

public static class DirectorExecutionFeatureModule
{
    public static IServiceCollection AddDirectorExecutionFeature(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Director");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'Director' is not configured.");
        }

        // Redis for worker instance registry
        var redisConnectionString = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            services.AddDirectorRedis(redisConnectionString);
        }

        services.AddSingleton<IDirectorWorkerInstanceRegistry, RedisWorkerInstanceRegistry>();

        // Raw RabbitMQ connection for worker event consumers (Python etc. publish lifecycle events here)
        var rabbitMqConnectionString = configuration.GetConnectionString("RabbitMq");
        if (!string.IsNullOrWhiteSpace(rabbitMqConnectionString))
        {
            services.AddSingleton<IConnectionFactory>(_ =>
                new ConnectionFactory { Uri = new Uri(rabbitMqConnectionString) });
            services.AddHostedService<WorkerEventConsumerService>();
        }

        return services.AddDirectorExecutionFeature(options => options.UseNpgsql(connectionString));
    }

    public static IServiceCollection AddDirectorExecutionFeature(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configurePersistence)
    {
        services.AddSignalR();
        services.AddDbContext<DirectorExecutionDbContext>(configurePersistence);
        return services.AddDirectorExecutionFeatureServices();
    }

    private static IServiceCollection AddDirectorExecutionFeatureServices(this IServiceCollection services)
    {
        services.AddScoped<IDirectorExecutionUnitOfWork>(
            provider => provider.GetRequiredService<DirectorExecutionDbContext>());

        services.AddScoped<IDirectorExecutionRepository, DirectorExecutionRepository>();
        services.AddScoped<IDirectorExecutionReadQueries, DirectorExecutionReadQueries>();
        services.AddScoped<IDirectorExecutionPlanBuilder, DirectorExecutionPlanBuilder>();
        services.AddSingleton<DirectorChunkedRenderPlanner>();
        services.AddScoped<IDirectorWorkerRuntimeStore, DirectorWorkerRuntimeStore>();
        services.AddScoped<IDirectorExecutionActivityStore, DirectorExecutionActivityStore>();
        services.AddScoped<IDirectorExecutionDispatcher, BrokerDirectorExecutionDispatcher>();
        services.AddScoped<IDirectorExecutionNodeProcessor, DirectorExecutionNodeProcessor>();
        services.AddScoped<FfmpegRunner>();
        services.AddScoped<IOperationProcessor, FfmpegTrimOperationProcessor>();
        services.AddScoped<IOperationProcessor, MergeClipsOperationProcessor>();
        services.AddScoped<IOperationProcessor, SplitClipOperationProcessor>();
        services.AddScoped<IOperationProcessor, RenderPreviewOperationProcessor>();
        services.AddScoped<IOperationProcessor, ExportVideoOperationProcessor>();
        services.AddScoped<TimelineAssembler>();
        services.AddScoped<FfmpegFilterGraphBuilder>();
        services.AddSingleton<IExecutionSignalRNotifier, ExecutionSignalRNotifier>();
        services.AddHostedService<DirectorExecutionLeaseRecoveryService>();
        services.AddHostedService<DirectorExecutionRealtimeFanoutService>();
        services.AddHostedService<DirectorExecutionRetryEngine>();

        services.AddScoped<IHandler<CreateExecutionCommand, Result<Guid>>, CreateExecutionHandler>();
        services.AddScoped<IHandler<GetExecutionQuery, Result<DirectorExecutionDto>>, GetExecutionHandler>();
        services.AddScoped<IHandler<ApplyExecutionPlanCommand, Result<DirectorExecutionDto>>, ApplyExecutionPlanHandler>();
        services.AddScoped<IHandler<ListExecutionsQuery, Result<IReadOnlyCollection<DirectorExecutionDto>>>, ListExecutionsHandler>();
        services.AddScoped<IHandler<GetReadyExecutionNodesQuery, Result<IReadOnlyCollection<DirectorExecutionNodeDto>>>, GetReadyExecutionNodesHandler>();
        services.AddScoped<IHandler<GetExecutionSnapshotQuery, Result<DirectorExecutionSnapshotDto>>, GetExecutionSnapshotHandler>();
        services.AddScoped<IHandler<ListExecutionWorkersQuery, Result<IReadOnlyCollection<DirectorWorkerSnapshotDto>>>, ListExecutionWorkersHandler>();
        services.AddScoped<IHandler<ListExecutionActivityQuery, Result<IReadOnlyCollection<DirectorExecutionActivityDto>>>, ListExecutionActivityHandler>();
        services.AddScoped<IHandler<UpdateExecutionNodeStateCommand, Result<DirectorExecutionDto>>, UpdateExecutionNodeStateHandler>();
        services.AddScoped<IHandler<UpdateExecutionNodeProgressCommand, Result<DirectorExecutionDto>>, UpdateExecutionNodeProgressHandler>();
        services.AddScoped<IHandler<CancelExecutionCommand, Result<DirectorExecutionDto>>, CancelExecutionHandler>();
        services.AddScoped<IHandler<RetryExecutionCommand, Result<DirectorExecutionDto>>, RetryExecutionHandler>();
        services.AddScoped<IHandler<RunReadyExecutionNodesCommand, Result<DirectorExecutionDto>>, RunReadyExecutionNodesHandler>();
        services.AddScoped<IHandler<RegisterExecutionArtifactCommand, Result<DirectorExecutionDto>>, RegisterExecutionArtifactHandler>();
        services.AddScoped<IHandler<DownloadExecutionArtifactQuery, Result<DirectorArtifactDownloadResult>>, DownloadExecutionArtifactHandler>();
        services.AddScoped<IHandler<PromoteExecutionArtifactCommand, Result<PromoteExecutionArtifactResult>>, PromoteExecutionArtifactHandler>();
        services.AddScoped<IHandler<ListExecutionArtifactLinksQuery, Result<IReadOnlyCollection<ExecutionArtifactLinkDto>>>, ListExecutionArtifactLinksHandler>();

        return services;
    }

    public static IEndpointRouteBuilder MapDirectorExecutionFeature(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHub<DirectorExecutionHub>(DirectorExecutionHubRoutes.Execution);

        return endpoints;
    }
}
