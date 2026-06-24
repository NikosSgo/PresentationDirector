using System.Reflection;

namespace DirectorWorkers;

public sealed class WorkerRuntimeInfo
{
    public string WorkerId { get; init; } = Guid.NewGuid().ToString("N");
    public string WorkerName { get; init; } = "director-standard-worker";
    public string WorkerKind { get; init; } = "standard";
    public string WorkerVersion { get; init; } =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0";
    public IReadOnlyCollection<string> Capabilities { get; init; } =
    [
        "core.add-asset-to-timeline",
        "core.trim-clip",
        "core.move-clip",
        "core.remove-clip",
        "core.render-preview",
        "core.export-video",
        "core.render-chunk",
        "core.merge-chunks"
    ];
    public IReadOnlyDictionary<string, string> Metadata { get; init; } =
        new Dictionary<string, string> { ["runtime"] = "dotnet-worker" };

    public static WorkerRuntimeInfo FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection("DirectorWorkers");
        return new WorkerRuntimeInfo
        {
            WorkerId = section["WorkerId"] ?? Guid.NewGuid().ToString("N"),
            WorkerName = section["WorkerName"] ?? "director-standard-worker",
            WorkerKind = section["WorkerKind"] ?? "standard",
            WorkerVersion = section["WorkerVersion"] ??
                (Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0"),
            Metadata = new Dictionary<string, string>
            {
                ["runtime"] = "dotnet-worker",
                ["machine"] = Environment.MachineName
            }
        };
    }
}
