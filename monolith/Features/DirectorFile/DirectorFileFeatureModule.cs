using LooselyCoupledMonolith.Features.DirectorFile.AssetProcessing;
using LooselyCoupledMonolith.Features.DirectorFile.Models;
using LooselyCoupledMonolith.Features.DirectorFile.Storage;

namespace LooselyCoupledMonolith.Features.DirectorFile;

public static class DirectorFileFeatureModule
{
    public static IServiceCollection AddDirectorFileFeature(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<DirectorFileStorageKeyBuilder>();
        services.AddSingleton<IMediaProbeService, FfprobeMediaProbeService>();
        services.AddTransient<IDirectorFileService, DirectorFileService>();
        services.AddSingleton<IAssetDerivativeGenerator, FfmpegAssetDerivativeGenerator>();
        services.AddSingleton<IAssetProcessingService, AssetProcessingService>();

        var storageOptions = configuration
            .GetSection(DirectorFileStorageOptions.SectionName)
            .Get<DirectorFileStorageOptions>() ?? new DirectorFileStorageOptions();
        services.AddSingleton<IDirectorAssetStorage>(_ => CreateAssetStorage(storageOptions));

        return services;
    }

    private static IDirectorAssetStorage CreateAssetStorage(DirectorFileStorageOptions options)
    {
        if (options.StorageProvider.Equals("S3", StringComparison.OrdinalIgnoreCase) ||
            options.StorageProvider.Equals("Minio", StringComparison.OrdinalIgnoreCase))
        {
            return new S3DirectorAssetStorage(options.S3);
        }

        return new LocalDirectorAssetStorage(
            string.IsNullOrWhiteSpace(options.StoragePath)
                ? Path.Combine(Path.GetTempPath(), "LooselyCoupledMonolith", "DirectorProjects")
                : options.StoragePath);
    }
}
