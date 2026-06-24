using System.Text.Json;
using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorRegistry.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorRegistry.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorRegistry.Domain.PluginSystem;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Application.UseCases;

public sealed class RegisterPluginHandler(
    IPluginManager pluginManager
) : IHandler<RegisterPluginCommand, Result<RegisterPluginResultDto>>
{
    public async Task<Result<RegisterPluginResultDto>> Handle(RegisterPluginCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(command.PluginKey))
            return Result.Fail<RegisterPluginResultDto>("PluginKey is required.");

        if (string.IsNullOrWhiteSpace(command.EndpointUrl))
            return Result.Fail<RegisterPluginResultDto>("EndpointUrl is required.");

        var manifest = new PluginManifestModel(
            PluginKey: command.PluginKey,
            Name: command.PluginKey,
            Version: "1.0.0",
            Description: command.Description,
            EndpointUrl: command.EndpointUrl,
            Operations: command.Operations.Select(op => new PluginManifestOperationModel(
                Type: op.OperationType,
                Version: op.Version,
                Description: op.Description,
                WorkerCapability: op.WorkerCapability,
                InputSchemaJson: op.InputSchemaJson,
                OutputSchemaJson: op.OutputSchemaJson,
                OperationIntent: op.OperationIntent
            )).ToArray(),
            WorkerRuntime: null,
            UiContributions: null
        );

        var result = await pluginManager.RegisterFromManifestAsync(manifest, ct);

        if (result.IsFailed)
            return Result.Fail<RegisterPluginResultDto>(
                string.Join("; ", result.Errors.Select(e => e.Message)));

        return Result.Ok(new RegisterPluginResultDto
        {
            PluginKey = command.PluginKey,
            Status = "active"
        });
    }
}

public sealed class ListPluginsHandler(
    DirectorRegistryDbContext dbContext
) : IHandler<ListPluginsQuery, Result<IReadOnlyCollection<DirectorPluginDto>>>
{
    public async Task<Result<IReadOnlyCollection<DirectorPluginDto>>> Handle(ListPluginsQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var plugins = await dbContext.PluginDefinitions.ToListAsync(ct);
        var allOps = await dbContext.OperationDefinitions.ToListAsync(ct);

        var result = plugins.Select(plugin => new DirectorPluginDto
        {
            PluginKey = plugin.PluginKey,
            Description = plugin.Description,
            EndpointUrl = plugin.EndpointUrl,
            Status = plugin.Status,
            LastHeartbeatAt = plugin.LastHeartbeatAt,
            Operations = allOps
                .Where(op => op.PluginKey == plugin.PluginKey)
                .Select(ToOperationDto)
                .ToArray()
        }).ToArray();

        return Result.Ok<IReadOnlyCollection<DirectorPluginDto>>(result);
    }

    private static DirectorOperationDefinitionDto ToOperationDto(DirectorOperationDefinitionEntity entity) =>
        new()
        {
            OperationType = entity.OperationType,
            Version = entity.Version,
            PluginKey = entity.PluginKey,
            WorkerCapability = entity.WorkerCapability,
            Description = entity.Description,
            InputSchemaJson = entity.InputSchemaJson,
            OutputSchemaJson = entity.OutputSchemaJson,
            OperationIntent = entity.OperationIntent
        };
}

public sealed class ListOperationsHandler(
    DirectorRegistryDbContext dbContext
) : IHandler<ListOperationsQuery, Result<IReadOnlyCollection<DirectorOperationDefinitionDto>>>
{
    public async Task<Result<IReadOnlyCollection<DirectorOperationDefinitionDto>>> Handle(ListOperationsQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var entities = await dbContext.OperationDefinitions.ToListAsync(ct);
        var result = entities.Select(entity => new DirectorOperationDefinitionDto
        {
            OperationType = entity.OperationType,
            Version = entity.Version,
            PluginKey = entity.PluginKey,
            WorkerCapability = entity.WorkerCapability,
            Description = entity.Description,
            InputSchemaJson = entity.InputSchemaJson,
            OutputSchemaJson = entity.OutputSchemaJson,
            OperationIntent = entity.OperationIntent
        }).ToArray();
        return Result.Ok<IReadOnlyCollection<DirectorOperationDefinitionDto>>(result);
    }
}

public sealed class ListWorkerCapabilitiesHandler(
    DirectorRegistryDbContext dbContext
) : IHandler<ListWorkerCapabilitiesQuery, Result<IReadOnlyCollection<DirectorWorkerCapabilityDto>>>
{
    public async Task<Result<IReadOnlyCollection<DirectorWorkerCapabilityDto>>> Handle(ListWorkerCapabilitiesQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var entities = await dbContext.OperationDefinitions.ToListAsync(ct);

        var result = entities
            .GroupBy(entity => string.IsNullOrWhiteSpace(entity.WorkerCapability) ? "core.default" : entity.WorkerCapability)
            .Select(group => new DirectorWorkerCapabilityDto
            {
                Capability = group.Key,
                Operations = group.Select(entity => entity.OperationType).OrderBy(op => op).ToArray()
            })
            .OrderBy(cap => cap.Capability)
            .ToArray();

        return Result.Ok<IReadOnlyCollection<DirectorWorkerCapabilityDto>>(result);
    }
}

public sealed class ResolveOperationDefinitionHandler(
    DirectorRegistryDbContext dbContext
) : IHandler<ResolveOperationDefinitionQuery, Result<DirectorOperationDefinitionDto>>
{
    public async Task<Result<DirectorOperationDefinitionDto>> Handle(ResolveOperationDefinitionQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var entity = await dbContext.OperationDefinitions
            .FirstOrDefaultAsync(op =>
                op.OperationType == query.OperationType &&
                op.Version == query.Version &&
                (query.PluginKey == null ? op.PluginKey == null : op.PluginKey == query.PluginKey),
                ct);

        return entity is null
            ? Result.Fail<DirectorOperationDefinitionDto>("Operation definition not found")
            : Result.Ok(new DirectorOperationDefinitionDto
            {
                OperationType = entity.OperationType,
                Version = entity.Version,
                PluginKey = entity.PluginKey,
                WorkerCapability = entity.WorkerCapability,
                Description = entity.Description,
                InputSchemaJson = entity.InputSchemaJson,
                OutputSchemaJson = entity.OutputSchemaJson,
                OperationIntent = entity.OperationIntent
            });
    }
}

public sealed class ValidateOperationPayloadHandler(
    DirectorRegistryDbContext dbContext
) : IHandler<ValidateOperationPayloadQuery, Result<DirectorOperationValidationResultDto>>
{
    public async Task<Result<DirectorOperationValidationResultDto>> Handle(ValidateOperationPayloadQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var errors = new List<string>();
        var definition = await dbContext.OperationDefinitions
            .FirstOrDefaultAsync(op =>
                op.OperationType == query.OperationType &&
                op.Version == query.Version &&
                (query.PluginKey == null ? op.PluginKey == null : op.PluginKey == query.PluginKey),
                ct);

        if (definition is null)
        {
            errors.Add($"Operation '{query.OperationType}' is not registered.");
        }

        if (string.IsNullOrWhiteSpace(query.PayloadJson))
        {
            errors.Add("Payload JSON is required.");
        }
        else
        {
            try
            {
                using var document = JsonDocument.Parse(query.PayloadJson);
                if (document.RootElement.ValueKind is not JsonValueKind.Object and not JsonValueKind.Array)
                {
                    errors.Add("Payload must be a JSON object or array.");
                }
            }
            catch (JsonException)
            {
                errors.Add("Payload JSON is invalid.");
            }
        }

        return Result.Ok(new DirectorOperationValidationResultDto
        {
            IsValid = errors.Count == 0,
            Errors = errors
        });
    }
}

public sealed class BuildPlannerDescriptorHandler(
    DirectorRegistryDbContext dbContext
) : IHandler<BuildPlannerDescriptorQuery, Result<DirectorPlannerDescriptorDto>>
{
    public async Task<Result<DirectorPlannerDescriptorDto>> Handle(BuildPlannerDescriptorQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var entity = await dbContext.OperationDefinitions
            .FirstOrDefaultAsync(op =>
                op.OperationType == query.OperationType &&
                op.Version == query.Version &&
                (query.PluginKey == null ? op.PluginKey == null : op.PluginKey == query.PluginKey),
                ct);

        if (entity is null)
        {
            return Result.Fail<DirectorPlannerDescriptorDto>("Operation definition not found");
        }

        return Result.Ok(new DirectorPlannerDescriptorDto
        {
            OperationType = entity.OperationType,
            Version = entity.Version,
            PluginKey = entity.PluginKey,
            WorkerCapability = entity.WorkerCapability,
            Description = entity.Description,
            InputSchemaJson = entity.InputSchemaJson,
            OutputSchemaJson = entity.OutputSchemaJson,
            OperationIntent = entity.OperationIntent,
            Metadata = new Dictionary<string, string>
            {
                ["operationType"] = entity.OperationType,
                ["version"] = entity.Version.ToString(),
                ["workerCapability"] = entity.WorkerCapability
            }
        });
    }
}
