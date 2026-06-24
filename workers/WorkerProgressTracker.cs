namespace DirectorWorkers;

public sealed class WorkerProgressTracker
{
    private readonly DateTime _startedAt = DateTime.UtcNow;

    public (double Overall, double? PhaseProgress, double? EtaSeconds) Track(
        double current, string? phase, double phaseProgress)
    {
        var elapsed = DateTime.UtcNow - _startedAt;
        double? etaSeconds = current > 0 && current < 100
            ? (elapsed.TotalSeconds / current * (100 - current))
            : null;

        // Clamp phase progress to 99 before completion
        var clampedPhase = current < 100 ? Math.Min(phaseProgress, 99) : 100;

        return (current, clampedPhase, etaSeconds);
    }
}
