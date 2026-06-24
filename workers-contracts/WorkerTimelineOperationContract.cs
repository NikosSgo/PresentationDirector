namespace DirectorWorkers.Contracts;

/// <summary>One timeline operation forwarded to the worker for render assembly.</summary>
public sealed record WorkerTimelineOperationContract(
    Guid ExecutionNodeId,
    string OperationType,
    string InstructionJson,
    int SortOrder);
