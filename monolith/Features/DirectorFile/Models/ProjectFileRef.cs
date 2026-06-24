namespace LooselyCoupledMonolith.Features.DirectorFile.Models;

public sealed record ProjectFileRef
{
    public Guid ProjectId { get; init; }
    public FileCategory Category { get; init; } = FileCategory.Asset;
    public string RelativePath { get; init; } = string.Empty;

    public static ProjectFileRef ForAsset(Guid projectId, Guid assetId, string originalFileName)
    {
        var parts = originalFileName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries);
        var safeFileName = string.Join("_", parts);
        if (string.IsNullOrWhiteSpace(safeFileName)) safeFileName = "asset";

        return new ProjectFileRef
        {
            ProjectId = projectId,
            Category = FileCategory.Asset,
            RelativePath = $"{assetId:D}/{safeFileName}"
        };
    }
}

public enum FileCategory
{
    Asset,
    Generated
}
