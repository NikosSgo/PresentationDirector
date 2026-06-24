namespace LooselyCoupledMonolith.Features.DirectorFile;

public sealed class TempDirectory : ITempDirectory
{
    private static readonly string RootTemp = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(), "lcm-director-files");

    public string Path { get; }

    public TempDirectory(string context)
    {
        Path = System.IO.Path.Combine(RootTemp, context, Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Path);
    }

    public string CreateFilePath(string relativePath)
    {
        var fullPath = System.IO.Path.Combine(Path, relativePath);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
        return fullPath;
    }

    public async Task<string> WriteStreamAsync(string relativePath, Stream content, CancellationToken ct)
    {
        var fullPath = CreateFilePath(relativePath);
        await using var fs = File.Create(fullPath);
        await content.CopyToAsync(fs, ct);
        return fullPath;
    }

    public void Dispose()
    {
        try
        {
            if (System.IO.Directory.Exists(Path))
                System.IO.Directory.Delete(Path, recursive: true);
        }
        catch
        {
            // best effort cleanup
        }
    }
}
