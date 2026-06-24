using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorPatches.Domain.Aggregates;
using LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorPatches;

public static class DirectorPatchesFeatureModule
{
    public static IServiceCollection AddDirectorPatchesFeature(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Director");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'Director' is not configured.");
        }

        return services.AddDirectorPatchesFeature(options => options.UseNpgsql(connectionString));
    }

    public static IServiceCollection AddDirectorPatchesFeature(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configurePersistence)
    {
        services.AddDbContext<DirectorPatchesDbContext>(configurePersistence);
        return services.AddDirectorPatchesFeatureServices();
    }

    private static IServiceCollection AddDirectorPatchesFeatureServices(this IServiceCollection services)
    {
        services.AddScoped<IDirectorPatchesUnitOfWork>(
            provider => provider.GetRequiredService<DirectorPatchesDbContext>());

        services.AddScoped<IDirectorPatchRepository, DirectorPatchRepository>();
        services.AddScoped<IDirectorPatchReadQueries, DirectorPatchReadQueries>();

        services.AddScoped<IHandler<CreatePatchCommand, Result<Guid>>, CreatePatchHandler>();
        services.AddScoped<IHandler<GetPatchQuery, Result<DirectorPatchDto>>, GetPatchHandler>();
        services.AddScoped<IHandler<ListPatchesQuery, Result<IReadOnlyCollection<DirectorPatchDto>>>, ListPatchesHandler>();
        services.AddScoped<IHandler<GetPatchSnapshotQuery, Result<DirectorPatchSnapshotDto>>, GetPatchSnapshotHandler>();
        services.AddScoped<IHandler<AddPatchOperationCommand, Result>, AddPatchOperationHandler>();
        services.AddScoped<IHandler<RemovePatchOperationCommand, Result>, RemovePatchOperationHandler>();
        services.AddScoped<IHandler<ValidatePatchCommand, Result<DirectorPatchSnapshotDto>>, ValidatePatchHandler>();
        services.AddScoped<IHandler<SubmitPatchCommand, Result<DirectorPatchSnapshotDto>>, SubmitPatchHandler>();
        services.AddScoped<IHandler<AttachPatchExecutionCommand, Result<DirectorPatchSnapshotDto>>, AttachPatchExecutionHandler>();

        return services;
    }
}
