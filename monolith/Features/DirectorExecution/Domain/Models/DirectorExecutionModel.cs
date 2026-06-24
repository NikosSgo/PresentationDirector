using LooselyCoupledMonolith.Common.Domain;
using Stateless;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;

public sealed class DirectorExecutionModel : AggregateRoot<Guid>
{
    private readonly List<DirectorExecutionNodeModel> _nodes = [];
    private readonly List<DirectorArtifactModel> _artifacts = [];

    public override Guid Id { get; protected set; }
    public Guid ProjectId { get; private set; }
    public Guid PatchId { get; private set; }
    public Guid? RetryOfExecutionId { get; private set; }
    public int AttemptNumber { get; private set; } = 1;
    public ExecutionStatus Status { get; private set; } = ExecutionStatus.PendingPlanning;
    public double Progress { get; private set; }
    public string? ErrorSummary { get; private set; }
    public Guid? SubmittedByUserId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public IReadOnlyCollection<DirectorExecutionNodeModel> Nodes => _nodes.AsReadOnly();
    public IReadOnlyCollection<DirectorArtifactModel> Artifacts => _artifacts.AsReadOnly();

    public static DirectorExecutionModel CreatePendingPlanning(
        Guid projectId,
        Guid patchId,
        Guid? submittedByUserId = null,
        Guid? retryOfExecutionId = null,
        int attemptNumber = 1)
    {
        if (projectId == Guid.Empty)
        {
            throw new InvalidOperationException("Project id is required.");
        }

        if (patchId == Guid.Empty)
        {
            throw new InvalidOperationException("Patch id is required.");
        }

        if (retryOfExecutionId == Guid.Empty)
        {
            throw new InvalidOperationException("Retry source execution id must be omitted or non-empty.");
        }

        if (attemptNumber < 1)
        {
            throw new InvalidOperationException("Attempt number must be positive.");
        }

        var now = DateTime.UtcNow;
        var execution = new DirectorExecutionModel
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            PatchId = patchId,
            RetryOfExecutionId = retryOfExecutionId,
            AttemptNumber = attemptNumber,
            SubmittedByUserId = submittedByUserId,
            CreatedAt = now,
            UpdatedAt = now
        };

        execution.AddDomainEvent(new DirectorExecutionCreatedDomainEvent(
            execution.ProjectId,
            execution.PatchId,
            execution.Id,
            DateTimeOffset.UtcNow));

        return execution;
    }

    public static DirectorExecutionModel Restore(
        Guid id,
        Guid projectId,
        Guid patchId,
        Guid? retryOfExecutionId,
        int attemptNumber,
        ExecutionStatus status,
        double progress,
        string? errorSummary,
        Guid? submittedByUserId,
        DateTime createdAt,
        DateTime updatedAt,
        IEnumerable<DirectorExecutionNodeModel> nodes,
        IEnumerable<DirectorArtifactModel> artifacts,
        int maxRetryAttempts = 3,
        int retryBackoffBaseMs = 5_000)
    {
        var execution = new DirectorExecutionModel
        {
            Id = id,
            ProjectId = projectId,
            PatchId = patchId,
            RetryOfExecutionId = retryOfExecutionId,
            AttemptNumber = attemptNumber,
            MaxRetryAttempts = maxRetryAttempts,
            RetryBackoffBaseMs = retryBackoffBaseMs,
            Status = status,
            Progress = progress,
            ErrorSummary = errorSummary,
            SubmittedByUserId = submittedByUserId,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };

        execution._nodes.AddRange(nodes.OrderBy(node => node.SortOrder));
        execution._artifacts.AddRange(artifacts);
        return execution;
    }

    public void ApplyPlan(IEnumerable<DirectorExecutionNodeModel> nodes, IEnumerable<DirectorExecutionLinkModel> links)
    {
        EnsureCanApplyPlan();

        _nodes.Clear();
        _nodes.AddRange(nodes.OrderBy(node => node.SortOrder));

        foreach (var node in _nodes)
        {
            node.ResetDependencies();
        }

        var nodeMap = _nodes.ToDictionary(node => node.Id);
        foreach (var link in links)
        {
            if (!nodeMap.TryGetValue(link.FromNodeId, out var fromNode) || !nodeMap.TryGetValue(link.ToNodeId, out var toNode))
            {
                throw new InvalidOperationException("Plan contains link for unknown node.");
            }

            toNode.AddDependency(fromNode.Id);
        }

        Status = ExecutionStatus.Planned;
        Touch();
        AddDomainEvent(new DirectorExecutionPlannedDomainEvent(ProjectId, Id, DateTimeOffset.UtcNow));
    }

    public void StartNode(Guid nodeId)
    {
        var node = GetNode(nodeId);
        var shouldMarkRunning = Status == ExecutionStatus.Planned;
        node.Start();
        RecalculateProgress();
        if (shouldMarkRunning)
        {
            ApplyExecutionTrigger(ExecutionTrigger.Start);
            AddDomainEvent(new DirectorExecutionStartedDomainEvent(ProjectId, Id, DateTimeOffset.UtcNow));
        }

        Touch();
        AddDomainEvent(new DirectorExecutionNodeStateChangedDomainEvent(ProjectId, Id, nodeId, node.Status.ToString(), DateTimeOffset.UtcNow));
    }

    public void CompleteNode(Guid nodeId)
    {
        var node = GetNode(nodeId);
        node.Succeed();
        RecalculateExecutionStatus();
        RecalculateProgress();
        Touch();
        AddDomainEvent(new DirectorExecutionNodeStateChangedDomainEvent(ProjectId, Id, nodeId, node.Status.ToString(), DateTimeOffset.UtcNow));
    }

    public void ReportNodeProgress(Guid nodeId, double progress)
    {
        var node = GetNode(nodeId);
        node.ReportProgress(progress);
        RecalculateProgress();
        Touch();
    }

    public void FailNode(Guid nodeId, string? errorMessage)
    {
        var node = GetNode(nodeId);
        node.Fail(errorMessage);
        ErrorSummary = errorMessage?.Trim();
        Status = ExecutionStatus.Failed;
        RecalculateProgress();
        Touch();
        AddDomainEvent(new DirectorExecutionFailedDomainEvent(ProjectId, Id, ErrorSummary, DateTimeOffset.UtcNow));
    }

    public void Cancel()
    {
        if (Status is ExecutionStatus.Succeeded or ExecutionStatus.Failed or ExecutionStatus.Canceled)
        {
            return;
        }

        foreach (var node in _nodes.Where(node => node.Status is DirectorExecutionNodeModel.NodeStatus.Pending or DirectorExecutionNodeModel.NodeStatus.Running))
        {
            node.Cancel();
        }

        ApplyExecutionTrigger(ExecutionTrigger.Cancel);
        Touch();
        AddDomainEvent(new DirectorExecutionCanceledDomainEvent(ProjectId, Id, DateTimeOffset.UtcNow));
    }

    public void RetryFailedNodes()
    {
        if (Status != ExecutionStatus.Failed)
        {
            throw new InvalidOperationException("Only failed executions can be retried.");
        }

        var failedNodes = _nodes.Where(node => node.Status == DirectorExecutionNodeModel.NodeStatus.Failed).ToArray();
        if (failedNodes.Length == 0)
        {
            throw new InvalidOperationException("Execution has no failed nodes to retry.");
        }

        foreach (var node in failedNodes)
        {
            node.ResetForRetry();
        }

        ErrorSummary = null;
        AttemptNumber += 1;
        Status = ExecutionStatus.Planned;
        RecalculateProgress();
        Touch();
    }

    public void ResetNodeForRedispatch(Guid nodeId, string? reason = null)
    {
        if (Status is ExecutionStatus.Succeeded or ExecutionStatus.Canceled)
        {
            throw new InvalidOperationException("Terminal execution cannot be reset for redispatch.");
        }

        var node = GetNode(nodeId);
        node.ResetForRedispatch(reason);

        if (_nodes.Any(item => item.Status == DirectorExecutionNodeModel.NodeStatus.Failed))
        {
            Status = ExecutionStatus.Failed;
        }
        else if (_nodes.All(item => item.Status == DirectorExecutionNodeModel.NodeStatus.Succeeded))
        {
            Status = ExecutionStatus.Succeeded;
        }
        else if (_nodes.Any(item => item.Status == DirectorExecutionNodeModel.NodeStatus.Running))
        {
            Status = ExecutionStatus.Running;
        }
        else
        {
            Status = ExecutionStatus.Planned;
        }

        ErrorSummary = _nodes
            .Where(item => item.Status == DirectorExecutionNodeModel.NodeStatus.Failed)
            .Select(item => item.ErrorMessage)
            .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));

        RecalculateProgress();
        Touch();
        AddDomainEvent(new DirectorExecutionNodeStateChangedDomainEvent(ProjectId, Id, nodeId, node.Status.ToString(), DateTimeOffset.UtcNow));
    }

    public IReadOnlyCollection<DirectorExecutionNodeModel> GetReadyNodes() =>
        _nodes
            .Where(node => node.CanRun() && node.DependsOn.All(dependsOnId => GetNode(dependsOnId).Status == DirectorExecutionNodeModel.NodeStatus.Succeeded))
            .OrderBy(node => node.SortOrder)
            .ToArray();

    // Retry policy
    public int MaxRetryAttempts { get; private set; } = 3;
    public int RetryBackoffBaseMs { get; private set; } = 5_000;

    public bool ShouldRetryNode(DirectorExecutionNodeModel node)
    {
        if (node.Status != DirectorExecutionNodeModel.NodeStatus.Failed)
            return false;
        if (node.RetryCount >= MaxRetryAttempts)
            return false;
        return true;
    }

    public TimeSpan GetRetryDelay(DirectorExecutionNodeModel node)
    {
        var delayMs = RetryBackoffBaseMs * (int)Math.Pow(2, node.RetryCount);
        return TimeSpan.FromMilliseconds(Math.Min(delayMs, 120_000));
    }

    public void RegisterArtifact(DirectorArtifactModel artifact)
    {
        if (artifact.ExecutionId != Id)
        {
            throw new InvalidOperationException("Artifact belongs to another execution.");
        }

        _artifacts.Add(artifact);
        Touch();
    }

    private void EnsureCanApplyPlan()
    {
        if (Status != ExecutionStatus.PendingPlanning)
        {
            throw new InvalidOperationException("Plan can be applied only while execution is pending planning.");
        }
    }

    private DirectorExecutionNodeModel GetNode(Guid nodeId) =>
        _nodes.FirstOrDefault(node => node.Id == nodeId)
        ?? throw new InvalidOperationException("Execution node not found.");

    private void RecalculateExecutionStatus()
    {
        if (_nodes.All(node => node.Status == DirectorExecutionNodeModel.NodeStatus.Succeeded))
        {
            Progress = 100.0;
            ApplyExecutionTrigger(ExecutionTrigger.Succeed);
            AddDomainEvent(new DirectorExecutionCompletedDomainEvent(ProjectId, Id, DateTimeOffset.UtcNow));
            return;
        }

        if (_nodes.Any(node => node.Status == DirectorExecutionNodeModel.NodeStatus.Failed))
        {
            ApplyExecutionTrigger(ExecutionTrigger.Fail);
            return;
        }
    }

    private void RecalculateProgress()
    {
        if (_nodes.Count == 0)
        {
            Progress = 0.0;
            return;
        }

        Progress = Math.Round(_nodes.Average(node => node.Progress), 2);
    }

    private void Touch() =>
        UpdatedAt = DateTime.UtcNow;

    private void ApplyExecutionTrigger(ExecutionTrigger trigger)
    {
        var stateMachine = CreateStateMachine();
        if (!stateMachine.CanFire(trigger))
        {
            throw new InvalidOperationException($"Trigger '{trigger}' is invalid for execution state '{Status}'.");
        }

        stateMachine.Fire(trigger);
    }

    private StateMachine<ExecutionStatus, ExecutionTrigger> CreateStateMachine()
    {
        var stateMachine = new StateMachine<ExecutionStatus, ExecutionTrigger>(
            () => Status,
            state => Status = state);

        stateMachine.Configure(ExecutionStatus.PendingPlanning)
            .Permit(ExecutionTrigger.Start, ExecutionStatus.Running)
            .Permit(ExecutionTrigger.Cancel, ExecutionStatus.Canceled)
            .Permit(ExecutionTrigger.Succeed, ExecutionStatus.Succeeded)
            .Permit(ExecutionTrigger.Fail, ExecutionStatus.Failed);

        stateMachine.Configure(ExecutionStatus.Planned)
            .Permit(ExecutionTrigger.Start, ExecutionStatus.Running)
            .Permit(ExecutionTrigger.Cancel, ExecutionStatus.Canceled)
            .Permit(ExecutionTrigger.Fail, ExecutionStatus.Failed);

        stateMachine.Configure(ExecutionStatus.Running)
            .Permit(ExecutionTrigger.Succeed, ExecutionStatus.Succeeded)
            .Permit(ExecutionTrigger.Fail, ExecutionStatus.Failed)
            .Permit(ExecutionTrigger.Cancel, ExecutionStatus.Canceled);

        return stateMachine;
    }

    public enum ExecutionStatus
    {
        PendingPlanning = 0,
        Planned = 1,
        Running = 2,
        Succeeded = 3,
        Failed = 4,
        Canceled = 5
    }

    private enum ExecutionTrigger
    {
        Start = 0,
        Succeed = 1,
        Fail = 2,
        Cancel = 3
    }
}

public sealed class DirectorExecutionNodeModel
{
    private readonly HashSet<Guid> _dependsOn = [];

    public Guid Id { get; private set; }
    public Guid ExecutionId { get; private set; }
    public int SortOrder { get; private set; }
    public string OperationType { get; private set; } = string.Empty;
    public int OperationVersion { get; private set; }
    public string? PluginKey { get; private set; }
    public string WorkerCapability { get; private set; } = string.Empty;
    public NodeStatus Status { get; private set; } = NodeStatus.Pending;
    public string InstructionJson { get; private set; } = "{}";
    public string? ErrorMessage { get; private set; }
    public double Progress { get; private set; }
    public IReadOnlyCollection<Guid> DependsOn => _dependsOn.ToArray();
    public int RetryCount { get; private set; }
    public int RedispatchCount { get; private set; }
    public int MaxRedispatchAttempts { get; private set; } = 5;
    public IReadOnlyDictionary<string, string> Metadata { get; private set; } = new Dictionary<string, string>();
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static DirectorExecutionNodeModel Create(
        Guid executionId,
        int sortOrder,
        string operationType,
        int operationVersion,
        string? pluginKey,
        string workerCapability,
        string instructionJson,
        IReadOnlyCollection<Guid> dependsOn,
        IReadOnlyDictionary<string, string>? metadata,
        Guid? nodeId = null)
    {
        if (string.IsNullOrWhiteSpace(operationType))
        {
            throw new InvalidOperationException("Operation type is required.");
        }

        if (string.IsNullOrWhiteSpace(workerCapability))
        {
            throw new InvalidOperationException("Worker capability is required.");
        }

        var now = DateTime.UtcNow;
        var node = new DirectorExecutionNodeModel
        {
            Id = nodeId ?? Guid.NewGuid(),
            ExecutionId = executionId,
            SortOrder = sortOrder,
            OperationType = operationType.Trim(),
            OperationVersion = operationVersion < 1 ? throw new InvalidOperationException("Operation version must be positive.") : operationVersion,
            PluginKey = string.IsNullOrWhiteSpace(pluginKey) ? null : pluginKey.Trim(),
            WorkerCapability = workerCapability.Trim(),
            InstructionJson = NormalizeJson(instructionJson),
            Metadata = metadata is null ? new Dictionary<string, string>() : new Dictionary<string, string>(metadata),
            CreatedAt = now,
            UpdatedAt = now
        };

        node._dependsOn.UnionWith(dependsOn.Where(id => id != Guid.Empty));
        return node;
    }

    public static DirectorExecutionNodeModel Restore(
        Guid id,
        Guid executionId,
        int sortOrder,
        string operationType,
        int operationVersion,
        string? pluginKey,
        string workerCapability,
        NodeStatus status,
        string instructionJson,
        string? errorMessage,
        double progress,
        int retryCount,
        int redispatchCount,
        int maxRedispatchAttempts,
        string? metadataJson,
        IEnumerable<Guid> dependsOn,
        DateTime createdAt,
        DateTime updatedAt)
    {
        var node = new DirectorExecutionNodeModel
        {
            Id = id,
            ExecutionId = executionId,
            SortOrder = sortOrder,
            OperationType = operationType,
            OperationVersion = operationVersion,
            PluginKey = pluginKey,
            WorkerCapability = workerCapability,
            Status = status,
            InstructionJson = instructionJson,
            ErrorMessage = errorMessage,
            Progress = progress,
            RetryCount = retryCount,
            RedispatchCount = redispatchCount,
            MaxRedispatchAttempts = maxRedispatchAttempts,
            Metadata = ParseMetadata(metadataJson),
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };

        node._dependsOn.UnionWith(dependsOn.Where(dependsOnId => dependsOnId != Guid.Empty));
        return node;
    }

    public bool CanRun() => Status == NodeStatus.Pending;

    public void ResetDependencies()
    {
        _dependsOn.Clear();
    }

    public void AddDependency(Guid nodeId)
    {
        if (nodeId == Guid.Empty)
        {
            throw new InvalidOperationException("Dependency node id is required.");
        }

        _dependsOn.Add(nodeId);
    }

    public void Start()
    {
        EnsureTransition(NodeTrigger.Start, NodeStatus.Running);
        Progress = Math.Max(Progress, 0.0);
        Touch();
    }

    public void ReportProgress(double progress)
    {
        if (Status != NodeStatus.Running)
        {
            throw new InvalidOperationException("Node progress can be reported only while running.");
        }

        Progress = Math.Clamp(progress, 0.0, 99.0);
        Touch();
    }

    public void Succeed()
    {
        EnsureTransition(NodeTrigger.Succeed, NodeStatus.Succeeded);
        Progress = 100.0;
        Touch();
    }

    public void Fail(string? errorMessage)
    {
        EnsureTransition(NodeTrigger.Fail, NodeStatus.Failed);
        ErrorMessage = errorMessage?.Trim();
        Touch();
    }

    public void Cancel()
    {
        if (Status is NodeStatus.Succeeded or NodeStatus.Failed or NodeStatus.Canceled)
        {
            return;
        }

        EnsureTransition(NodeTrigger.Cancel, NodeStatus.Canceled);
        Touch();
    }

    public void RecordRetry()
    {
        if (Status != NodeStatus.Failed)
        {
            throw new InvalidOperationException("Only failed nodes can be retried.");
        }

        RetryCount++;
        Status = NodeStatus.Pending;
        ErrorMessage = null;
        Progress = 0.0;
        Touch();
    }

    public void ResetForRetry()
    {
        if (Status != NodeStatus.Failed)
        {
            throw new InvalidOperationException("Only failed nodes can be retried.");
        }

        Status = NodeStatus.Pending;
        ErrorMessage = null;
        Progress = 0.0;
        Touch();
    }

    public void RecordRedispatch()
    {
        RedispatchCount++;
        Touch();
    }

    public bool CanRedispatch() => RedispatchCount < MaxRedispatchAttempts;

    public void ResetForRedispatch(string? reason = null)
    {
        if (Status is not (NodeStatus.Running or NodeStatus.Failed))
        {
            throw new InvalidOperationException("Only running or failed nodes can be reset for redispatch.");
        }

        Status = NodeStatus.Pending;
        ErrorMessage = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Progress = 0.0;
        Touch();
    }

    private void EnsureTransition(NodeTrigger trigger, NodeStatus expectedTarget)
    {
        var stateMachine = CreateStateMachine();
        if (!stateMachine.CanFire(trigger))
        {
            throw new InvalidOperationException($"Trigger '{trigger}' is invalid for node state '{Status}'.");
        }

        stateMachine.Fire(trigger);
        if (Status != expectedTarget)
        {
            throw new InvalidOperationException("Node state transition failed.");
        }
    }

    private StateMachine<NodeStatus, NodeTrigger> CreateStateMachine()
    {
        var stateMachine = new StateMachine<NodeStatus, NodeTrigger>(
            () => Status,
            state => Status = state);

        stateMachine.Configure(NodeStatus.Pending)
            .Permit(NodeTrigger.Start, NodeStatus.Running)
            .Permit(NodeTrigger.Cancel, NodeStatus.Canceled);

        stateMachine.Configure(NodeStatus.Running)
            .Permit(NodeTrigger.Succeed, NodeStatus.Succeeded)
            .Permit(NodeTrigger.Fail, NodeStatus.Failed)
            .Permit(NodeTrigger.Cancel, NodeStatus.Canceled);

        return stateMachine;
    }

    private void Touch() =>
        UpdatedAt = DateTime.UtcNow;

    private static string NormalizeJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException("JSON value is required.");
        }

        return json;
    }

    private static IReadOnlyDictionary<string, string> ParseMetadata(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
        {
            return new Dictionary<string, string>();
        }

        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(metadataJson) ?? new Dictionary<string, string>();
    }

    public enum NodeStatus
    {
        Pending = 0,
        Running = 1,
        Succeeded = 2,
        Failed = 3,
        Canceled = 4
    }

    private enum NodeTrigger
    {
        Start = 0,
        Succeed = 1,
        Fail = 2,
        Cancel = 3
    }
}

public sealed class DirectorExecutionLinkModel
{
    public Guid FromNodeId { get; private set; }
    public Guid ToNodeId { get; private set; }

    public static DirectorExecutionLinkModel Create(Guid fromNodeId, Guid toNodeId)
    {
        if (fromNodeId == Guid.Empty || toNodeId == Guid.Empty)
        {
            throw new InvalidOperationException("Link node ids are required.");
        }

        if (fromNodeId == toNodeId)
        {
            throw new InvalidOperationException("Link cannot reference the same node.");
        }

        return new DirectorExecutionLinkModel
        {
            FromNodeId = fromNodeId,
            ToNodeId = toNodeId
        };
    }
}

public sealed class DirectorArtifactModel
{
    public Guid Id { get; private set; }
    public Guid ExecutionId { get; private set; }
    public Guid? ExecutionNodeId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Kind { get; private set; } = "output";
    public string? StorageKey { get; private set; }
    public string? MetadataJson { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static DirectorArtifactModel Create(
        Guid executionId,
        string name,
        string kind,
        Guid? executionNodeId,
        string? storageKey = null,
        string? metadataJson = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Artifact name is required.");
        }

        var now = DateTime.UtcNow;
        return new DirectorArtifactModel
        {
            Id = Guid.NewGuid(),
            ExecutionId = executionId,
            ExecutionNodeId = executionNodeId,
            Name = name.Trim(),
            Kind = string.IsNullOrWhiteSpace(kind) ? "output" : kind.Trim(),
            StorageKey = storageKey,
            MetadataJson = metadataJson,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static DirectorArtifactModel Restore(
        Guid id,
        Guid executionId,
        Guid? executionNodeId,
        string name,
        string kind,
        string? storageKey,
        string? metadataJson,
        DateTime createdAt,
        DateTime updatedAt)
    {
        return new DirectorArtifactModel
        {
            Id = id,
            ExecutionId = executionId,
            ExecutionNodeId = executionNodeId,
            Name = name,
            Kind = kind,
            StorageKey = storageKey,
            MetadataJson = metadataJson,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }
}

public sealed record DirectorExecutionCreatedDomainEvent(
    Guid ProjectId,
    Guid PatchId,
    Guid ExecutionId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorExecutionPlannedDomainEvent(
    Guid ProjectId,
    Guid ExecutionId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorExecutionStartedDomainEvent(
    Guid ProjectId,
    Guid ExecutionId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorExecutionNodeStateChangedDomainEvent(
    Guid ProjectId,
    Guid ExecutionId,
    Guid ExecutionNodeId,
    string Status,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorExecutionCompletedDomainEvent(
    Guid ProjectId,
    Guid ExecutionId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorExecutionFailedDomainEvent(
    Guid ProjectId,
    Guid ExecutionId,
    string? ErrorSummary,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorExecutionCanceledDomainEvent(
    Guid ProjectId,
    Guid ExecutionId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public interface IDirectorExecutionRepository
{
    Task<DirectorExecutionModel?> GetByIdAsync(Guid executionId, CancellationToken ct);
    Task AddAsync(DirectorExecutionModel execution, CancellationToken ct);
    Task UpdateAsync(DirectorExecutionModel execution, CancellationToken ct);
    void Remove(DirectorExecutionModel execution);
    Task<IReadOnlyCollection<DirectorExecutionModel>> GetFailedWithRetryableNodesAsync(CancellationToken ct);
}
