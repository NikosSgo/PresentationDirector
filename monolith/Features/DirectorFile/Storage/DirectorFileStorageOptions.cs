namespace LooselyCoupledMonolith.Features.DirectorFile.Storage;

public sealed class DirectorFileStorageOptions
{
    public const string SectionName = "DirectorProjects";

    public string StorageProvider { get; set; } = "Local";
    public string? StoragePath { get; set; }
    public S3DirectorAssetStorageOptions S3 { get; set; } = new();
}

public sealed class S3DirectorAssetStorageOptions
{
    public string BucketName { get; set; } = "director-assets";
    public string AccessKey { get; set; } = "minioadmin";
    public string SecretKey { get; set; } = "minioadmin";
    public string Region { get; set; } = "us-east-1";
    public string EndpointUrl { get; set; } = "http://localhost:9000";
    public bool ForcePathStyle { get; set; } = true;
}
