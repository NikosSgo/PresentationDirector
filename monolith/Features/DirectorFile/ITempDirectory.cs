namespace LooselyCoupledMonolith.Features.DirectorFile;

public interface ITempDirectory : IDisposable
{
    string Path { get; }
    string CreateFilePath(string relativePath);
    Task<string> WriteStreamAsync(string relativePath, Stream content, CancellationToken ct);
}
