namespace LooselyCoupledMonolith.Features.DirectorFile.Models;

public sealed class DirectorFileStorageKeyBuilder
{
    public string BuildKey(ProjectFileRef fileRef)
    {
        var prefix = fileRef.Category switch
        {
            FileCategory.Asset => "projects/{0:D}/assets/",
            FileCategory.Generated => "projects/{0:D}/generated/",
            _ => "projects/{0:D}/"
        };
        return string.Format(prefix, fileRef.ProjectId) + fileRef.RelativePath;
    }

    public string BuildAssetKey(Guid projectId, Guid assetId, string fileName)
        => $"projects/{projectId:D}/assets/{assetId:D}/{SanitizeFileName(fileName)}";

    public string BuildGeneratedKey(Guid projectId, string operationType, Guid executionId, Guid nodeId, string extension)
        => $"projects/{projectId:D}/generated/{operationType}/{executionId:N}_{nodeId:N}{EnsureDot(extension)}";

    public string BuildGeneratedKeyWithOutputName(Guid projectId, string operationType, Guid executionId, Guid nodeId, string outputName, string extension)
        => $"projects/{projectId:D}/generated/{operationType}/{executionId:N}_{nodeId:N}.{outputName}{EnsureDot(extension)}";

    public string? GetExtensionForOperation(string operationType)
        => operationType switch
        {
            "merge-clips" or "render-preview" or "export-video" => ".mp4",
            "generate-thumbnail" => ".jpg",
            _ => ".bin"
        };

    private static string SanitizeFileName(string name)
    {
        var parts = name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries);
        var sanitized = string.Join("_", parts);
        return string.IsNullOrWhiteSpace(sanitized) ? "asset" : sanitized;
    }

    private static string EnsureDot(string ext)
        => ext.StartsWith('.') ? ext : $".{ext}";
}
