using System.Text.Json;
using LooselyCoupledMonolith.Common.Domain;
using Stateless;
using static LooselyCoupledMonolith.Features.DirectorPatches.Domain.Aggregates.DirectorPatchModel;

namespace LooselyCoupledMonolith.Features.DirectorPatches.Domain.Aggregates;

public sealed class DirectorPatchModel : AggregateRoot<Guid>
{
    private readonly List<DirectorPatchOperationModel> _operations = [];

    public override Guid Id { get; protected set; }
    public Guid ProjectId { get; private set; }
    public PatchStatus Status { get; private set; } = PatchStatus.Draft;
    public Guid? ExecutionId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public IReadOnlyCollection<DirectorPatchOperationModel> Operations => _operations.AsReadOnly();

    public static DirectorPatchModel Create(Guid projectId)
    {
        if (projectId == Guid.Empty)
        {
            throw new InvalidOperationException("Project id is required.");
        }

        var now = DateTime.UtcNow;
        var patch = new DirectorPatchModel
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            CreatedAt = now,
            UpdatedAt = now
        };

        patch.AddDomainEvent(new DirectorPatchCreatedDomainEvent(
            patch.Id,
            patch.ProjectId,
            DateTimeOffset.UtcNow));

        return patch;
    }

    public static DirectorPatchModel Restore(
        Guid id,
        Guid projectId,
        PatchStatus status,
        Guid? executionId,
        DateTime createdAt,
        DateTime updatedAt,
        IEnumerable<DirectorPatchOperationModel> operations)
    {
        var patch = new DirectorPatchModel
        {
            Id = id,
            ProjectId = projectId,
            Status = status,
            ExecutionId = executionId,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };

        patch._operations.AddRange(operations.OrderBy(operation => operation.SortOrder));
        return patch;
    }

    public bool CanEdit() => Status == PatchStatus.Draft;

    public void AddOperation(
        string operationType,
        int operationVersion,
        string? pluginKey,
        string payloadJson,
        IReadOnlyDictionary<string, string>? outputs = null)
    {
        EnsureEditable();

        var operation = DirectorPatchOperationModel.Create(
            Id,
            _operations.Count + 1,
            operationType,
            operationVersion,
            pluginKey,
            payloadJson,
            outputs);

        _operations.Add(operation);
        Touch();

        AddDomainEvent(new DirectorPatchOperationAddedDomainEvent(
            Id,
            operation.Id,
            operation.OperationType,
            operation.OperationVersion,
            operation.PluginKey,
            DateTimeOffset.UtcNow));
    }

    public DirectorPatchOperationModel RemoveLastOperation() =>
        RemoveOperation(_operations.Count == 0 ? null : _operations[^1].Id);

    public DirectorPatchOperationModel RemoveOperation(Guid? operationId)
    {
        EnsureEditable();

        if (_operations.Count == 0)
        {
            throw new InvalidOperationException("Patch has no operations to remove.");
        }

        var operation = operationId is null
            ? _operations[^1]
            : _operations.FirstOrDefault(existing => existing.Id == operationId.Value)
                ?? throw new InvalidOperationException("Patch operation not found.");

        _operations.Remove(operation);
        ReindexOperations();
        Touch();

        AddDomainEvent(new DirectorPatchOperationRemovedDomainEvent(
            Id,
            operation.Id,
            DateTimeOffset.UtcNow));

        return operation;
    }

    public void Validate()
    {
        EnsureCanValidate();
        ApplyStateTrigger(PatchTrigger.Validate);
        Touch();

        AddDomainEvent(new DirectorPatchValidatedDomainEvent(
            Id,
            DateTimeOffset.UtcNow));
    }

    public void Submit()
    {
        if (Status == PatchStatus.Submitted)
        {
            return;
        }

        if (Status == PatchStatus.Draft)
        {
            Validate();
        }

        ApplyStateTrigger(PatchTrigger.Submit);
        Touch();

        AddDomainEvent(new DirectorPatchSubmittedDomainEvent(
            ProjectId,
            Id,
            ExecutionId,
            DateTimeOffset.UtcNow));
    }

    public void AttachExecution(Guid executionId)
    {
        if (executionId == Guid.Empty)
        {
            throw new InvalidOperationException("Execution id is required.");
        }

        if (Status != PatchStatus.Submitted)
        {
            throw new InvalidOperationException("Execution can be attached only after submit.");
        }

        if (ExecutionId is not null)
        {
            throw new InvalidOperationException("Execution is already attached.");
        }

        ExecutionId = executionId;
        Touch();
    }

    private void EnsureEditable()
    {
        if (!CanEdit())
        {
            throw new InvalidOperationException("Patch can be changed only while in draft status.");
        }
    }

    private void EnsureCanValidate()
    {
        EnsureEditable();

        if (_operations.Count == 0)
        {
            throw new InvalidOperationException("Patch has no operations to validate.");
        }
    }

    private void Touch() =>
        UpdatedAt = DateTime.UtcNow;

    private void ReindexOperations()
    {
        for (var index = 0; index < _operations.Count; index++)
        {
            _operations[index].SortOrder = index + 1;
        }
    }

    private void ApplyStateTrigger(PatchTrigger trigger)
    {
        var stateMachine = CreateStateMachine();
        if (!stateMachine.CanFire(trigger))
        {
            throw new InvalidOperationException(
                $"Trigger '{trigger}' is invalid for patch state '{Status}'.");
        }

        stateMachine.Fire(trigger);
    }

    private StateMachine<PatchStatus, PatchTrigger> CreateStateMachine()
    {
        var stateMachine = new StateMachine<PatchStatus, PatchTrigger>(
            () => Status,
            state => Status = state);

        stateMachine.Configure(PatchStatus.Draft)
            .Permit(PatchTrigger.Validate, PatchStatus.Validated)
            .Permit(PatchTrigger.Submit, PatchStatus.Submitted);

        stateMachine.Configure(PatchStatus.Validated)
            .Permit(PatchTrigger.Submit, PatchStatus.Submitted);

        return stateMachine;
    }

    public enum PatchStatus
    {
        Draft = 0,
        Validated = 1,
        Submitted = 2
    }

    private enum PatchTrigger
    {
        Validate = 0,
        Submit = 1
    }
}

public sealed class DirectorPatchOperationModel
{
    public Guid Id { get; private set; }
    public Guid PatchId { get; private set; }
    public int SortOrder { get; internal set; }
    public string OperationType { get; private set; } = string.Empty;
    public int OperationVersion { get; private set; }
    public string? PluginKey { get; private set; }
    public string PayloadJson { get; private set; } = "{}";
    private readonly Dictionary<string, string> _outputs = [];
    public IReadOnlyDictionary<string, string> Outputs => _outputs;
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static DirectorPatchOperationModel Create(
        Guid patchId,
        int sortOrder,
        string operationType,
        int operationVersion,
        string? pluginKey,
        string payloadJson,
        IReadOnlyDictionary<string, string>? outputs = null)
    {
        var operation = new DirectorPatchOperationModel
        {
            Id = Guid.NewGuid(),
            PatchId = patchId,
            SortOrder = sortOrder,
            OperationType = NormalizeOperationType(operationType),
            OperationVersion = NormalizeOperationVersion(operationVersion),
            PluginKey = NormalizePluginKey(pluginKey),
            PayloadJson = NormalizePayloadJson(payloadJson),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        operation.SetOutputs(outputs);
        return operation;
    }

    public static DirectorPatchOperationModel Restore(
        Guid id,
        Guid patchId,
        int sortOrder,
        string operationType,
        int operationVersion,
        string? pluginKey,
        string payloadJson,
        string? outputsJson,
        DateTime createdAt,
        DateTime updatedAt)
    {
        var operation = new DirectorPatchOperationModel
        {
            Id = id,
            PatchId = patchId,
            SortOrder = sortOrder,
            OperationType = NormalizeOperationType(operationType),
            OperationVersion = NormalizeOperationVersion(operationVersion),
            PluginKey = NormalizePluginKey(pluginKey),
            PayloadJson = NormalizePayloadJson(payloadJson),
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };

        operation.SetOutputs(ParseOutputs(outputsJson));
        return operation;
    }

    private void SetOutputs(IReadOnlyDictionary<string, string>? outputs)
    {
        _outputs.Clear();

        if (outputs is null)
        {
            return;
        }

        foreach (var pair in outputs)
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
            {
                throw new InvalidOperationException("Output ref key is required.");
            }

            if (string.IsNullOrWhiteSpace(pair.Value))
            {
                throw new InvalidOperationException("Output ref value is required.");
            }

            _outputs[pair.Key.Trim()] = pair.Value.Trim();
        }
    }

    private static IReadOnlyDictionary<string, string> ParseOutputs(string? outputsJson)
    {
        if (string.IsNullOrWhiteSpace(outputsJson))
        {
            return new Dictionary<string, string>();
        }

        var outputs = JsonSerializer.Deserialize<Dictionary<string, string>>(outputsJson) ?? new Dictionary<string, string>();
        return outputs;
    }

    private static string NormalizeOperationType(string operationType)
    {
        if (string.IsNullOrWhiteSpace(operationType))
        {
            throw new InvalidOperationException("Operation type is required.");
        }

        return operationType.Trim();
    }

    private static int NormalizeOperationVersion(int operationVersion)
    {
        if (operationVersion < 1)
        {
            throw new InvalidOperationException("Operation version must be positive.");
        }

        return operationVersion;
    }

    private static string? NormalizePluginKey(string? pluginKey)
    {
        if (pluginKey is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(pluginKey))
        {
            throw new InvalidOperationException("Plugin key cannot be empty.");
        }

        return pluginKey.Trim();
    }

    private static string NormalizePayloadJson(string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            throw new InvalidOperationException("Payload JSON is required.");
        }

        try
        {
            using var document = JsonDocument.Parse(payloadJson);
            if (document.RootElement.ValueKind is not JsonValueKind.Object and not JsonValueKind.Array)
            {
                throw new InvalidOperationException("Payload must be a JSON object or array.");
            }
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("Payload JSON is invalid.", ex);
        }

        return payloadJson;
    }
}

public sealed record DirectorPatchCreatedDomainEvent(
    Guid PatchId,
    Guid ProjectId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorPatchOperationAddedDomainEvent(
    Guid PatchId,
    Guid PatchOperationId,
    string OperationType,
    int OperationVersion,
    string? PluginKey,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorPatchOperationRemovedDomainEvent(
    Guid PatchId,
    Guid PatchOperationId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorPatchValidatedDomainEvent(
    Guid PatchId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DirectorPatchSubmittedDomainEvent(
    Guid ProjectId,
    Guid PatchId,
    Guid? ExecutionId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public interface IDirectorPatchRepository
{
    Task<DirectorPatchModel?> GetByIdAsync(Guid patchId, CancellationToken ct);
    Task AddAsync(DirectorPatchModel patch, CancellationToken ct);
    Task UpdateAsync(DirectorPatchModel patch, CancellationToken ct);
    void Remove(DirectorPatchModel patch);
}
