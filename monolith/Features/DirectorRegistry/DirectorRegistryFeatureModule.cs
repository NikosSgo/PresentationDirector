using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorRegistry.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorRegistry.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorRegistry.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorRegistry.Domain.PluginSystem;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.PluginSystem;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorRegistry;

public static class DirectorRegistryFeatureModule
{
    public static IServiceCollection AddDirectorRegistryFeature(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<DirectorRegistryDbContext>((serviceProvider, options) =>
        {
            var configuration = serviceProvider.GetRequiredService<IConfiguration>();
            var connectionString = configuration.GetConnectionString("Director");
            options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "director_registry"));
        });

        services.AddSingleton<IPluginManager, PluginManager>();
        services.AddSingleton<CapabilityMatcherService>();

        services.AddScoped<IHandler<ListPluginsQuery, Result<IReadOnlyCollection<DirectorPluginDto>>>, ListPluginsHandler>();
        services.AddScoped<IHandler<ListOperationsQuery, Result<IReadOnlyCollection<DirectorOperationDefinitionDto>>>, ListOperationsHandler>();
        services.AddScoped<IHandler<ListWorkerCapabilitiesQuery, Result<IReadOnlyCollection<DirectorWorkerCapabilityDto>>>, ListWorkerCapabilitiesHandler>();
        services.AddScoped<IHandler<ResolveOperationDefinitionQuery, Result<DirectorOperationDefinitionDto>>, ResolveOperationDefinitionHandler>();
        services.AddScoped<IHandler<ValidateOperationPayloadQuery, Result<DirectorOperationValidationResultDto>>, ValidateOperationPayloadHandler>();
        services.AddScoped<IHandler<BuildPlannerDescriptorQuery, Result<DirectorPlannerDescriptorDto>>, BuildPlannerDescriptorHandler>();
        services.AddScoped<IHandler<RegisterPluginCommand, Result<RegisterPluginResultDto>>, RegisterPluginHandler>();

        return services;
    }
}
