using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorProjects;

public static class DirectorProjectsFeatureModule
{
    public static IServiceCollection AddDirectorProjectsFeature(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Director");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'Director' is not configured.");
        }

        return services.AddDirectorProjectsFeature(options => options.UseNpgsql(connectionString), configuration);
    }

    public static IServiceCollection AddDirectorProjectsFeature(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configurePersistence,
        IConfiguration configuration)
    {
        services.AddDbContext<DirectorProjectsDbContext>(configurePersistence);

        return services.AddDirectorProjectsFeatureServices();
    }

    private static IServiceCollection AddDirectorProjectsFeatureServices(this IServiceCollection services)
    {
        services.AddScoped<IDirectorProjectsUnitOfWork>(
            provider => provider.GetRequiredService<DirectorProjectsDbContext>());

        services.AddScoped<IDirectorProjectRepository, DirectorProjectRepository>();
        services.AddScoped<IDirectorProjectReadQueries, DirectorProjectReadQueries>();
        services.AddScoped<IHandler<ListProjectsQuery, Result<IReadOnlyCollection<DirectorProjectDto>>>, ListProjectsHandler>();
        services.AddScoped<IHandler<CreateProjectCommand, Result<Guid>>, CreateProjectHandler>();
        services.AddScoped<IHandler<GetProjectQuery, Result<DirectorProjectDto>>, GetProjectHandler>();
        services.AddScoped<IHandler<GetProjectAssetsQuery, Result<IReadOnlyCollection<DirectorAssetDto>>>, GetProjectAssetsHandler>();
        services.AddScoped<IHandler<GetProjectSnapshotQuery, Result<DirectorProjectSnapshotDto>>, GetProjectSnapshotHandler>();
        services.AddScoped<IHandler<GetAssetSnapshotQuery, Result<DirectorAssetSnapshotDto>>, GetAssetSnapshotHandler>();
        services.AddScoped<IHandler<UpdateCanvasCommand, Result>, UpdateCanvasHandler>();
        services.AddScoped<IHandler<DeleteProjectCommand, Result>, DeleteProjectHandler>();
        services.AddScoped<IHandler<UploadAssetCommand, Result<Guid>>, UploadAssetHandler>();
        services.AddScoped<IHandler<RegisterGeneratedAssetCommand, Result<Guid>>, RegisterGeneratedAssetHandler>();
        services.AddScoped<IHandler<DownloadAssetQuery, Result<DirectorAssetDownloadResult>>, DownloadAssetHandler>();
        services.AddScoped<IHandler<DownloadAssetDerivativeQuery, Result<DirectorAssetDownloadResult>>, DownloadAssetDerivativeHandler>();
        services.AddScoped<IHandler<RenameAssetCommand, Result>, RenameAssetHandler>();
        services.AddScoped<IHandler<RegisterAssetFromUrlCommand, Result<Guid>>, RegisterAssetFromUrlHandler>();
        services.AddScoped<IHandler<ReplaceAssetCommand, Result>, ReplaceAssetHandler>();
        services.AddScoped<IHandler<SetAssetTagsCommand, Result>, SetAssetTagsHandler>();
        services.AddScoped<IHandler<ArchiveAssetCommand, Result>, ArchiveAssetHandler>();
        services.AddScoped<IHandler<RetryAssetProbeCommand, Result>, RetryAssetProbeHandler>();
        services.AddScoped<IHandler<DeleteAssetCommand, Result>, DeleteAssetHandler>();

        return services;
    }
}
