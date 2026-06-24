namespace DirectorWorkers;

public sealed class WorkerTaskTracker
{
    private int _currentTaskCount;

    public int CurrentTaskCount => _currentTaskCount;

    public void Increment() => Interlocked.Increment(ref _currentTaskCount);

    public void Decrement() => Interlocked.Decrement(ref _currentTaskCount);
}
