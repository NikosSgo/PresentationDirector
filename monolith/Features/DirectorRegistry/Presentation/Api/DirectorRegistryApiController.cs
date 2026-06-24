using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorRegistry.Application;
using LooselyCoupledMonolith.Features.DirectorRegistry.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorRegistry.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorRegistry.Contracts;
using LooselyCoupledMonolith.Features.DirectorRegistry.Domain.PluginSystem;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.PluginSystem;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Presentation.Api;

[ApiController]
[Authorize]
[Route("api/director/registry")]
public sealed class DirectorRegistryApiController(
    IHandler<ListPluginsQuery, Result<IReadOnlyCollection<DirectorPluginDto>>> listPlugins,
    IHandler<ListOperationsQuery, Result<IReadOnlyCollection<DirectorOperationDefinitionDto>>> listOperations,
    IHandler<ListWorkerCapabilitiesQuery, Result<IReadOnlyCollection<DirectorWorkerCapabilityDto>>> listWorkerCapabilities,
    IHandler<ResolveOperationDefinitionQuery, Result<DirectorOperationDefinitionDto>> resolveOperationDefinition,
    IHandler<ValidateOperationPayloadQuery, Result<DirectorOperationValidationResultDto>> validateOperationPayload,
    IHandler<BuildPlannerDescriptorQuery, Result<DirectorPlannerDescriptorDto>> buildPlannerDescriptor,
    IHandler<RegisterPluginCommand, Result<RegisterPluginResultDto>> registerPlugin,
    IPluginManager pluginManager,
    CapabilityMatcherService capabilityMatcher
) : ControllerBase
{
    [HttpGet("plugins")]
    public async Task<ActionResult<IReadOnlyCollection<DirectorPluginResponse>>> GetPlugins(CancellationToken ct)
    {
        var result = await listPlugins.Handle(new ListPluginsQuery(), ct);
        return result.ToOk(this).Convert(plugins => (IReadOnlyCollection<DirectorPluginResponse>)plugins.Select(p => p.ToContract()).ToArray());
    }

    [HttpGet("plugins/{pluginKey}")]
    public async Task<ActionResult<DirectorPluginResponse>> GetPlugin(string pluginKey, CancellationToken ct)
    {
        var manifest = await pluginManager.GetPluginAsync(pluginKey, ct);
        if (manifest is null)
            return NotFound();

        var allPluginsResult = await listPlugins.Handle(new ListPluginsQuery(), ct);
        if (allPluginsResult.IsFailed)
            return BadRequest();

        var pluginDto = allPluginsResult.Value.FirstOrDefault(p => p.PluginKey == pluginKey);
        return pluginDto is null ? NotFound() : Ok(pluginDto.ToContract());
    }

    [HttpGet("operations")]
    public async Task<ActionResult<IReadOnlyCollection<DirectorOperationDefinitionResponse>>> GetOperations(
        [FromQuery] string? pluginKey = null,
        CancellationToken ct = default)
    {
        var result = await listOperations.Handle(new ListOperationsQuery(), ct);
        var operations = result.Value;
        if (!string.IsNullOrWhiteSpace(pluginKey))
        {
            operations = operations.Where(op => op.PluginKey == pluginKey).ToArray();
        }
        return result.ToOk(this).Convert(ops => (IReadOnlyCollection<DirectorOperationDefinitionResponse>)ops.Select(o => o.ToContract()).ToArray());
    }

    [HttpGet("capabilities")]
    public async Task<ActionResult<IReadOnlyCollection<DirectorWorkerCapabilityResponse>>> GetCapabilities(CancellationToken ct)
    {
        var result = await listWorkerCapabilities.Handle(new ListWorkerCapabilitiesQuery(), ct);
        return result.ToOk(this).Convert(caps => (IReadOnlyCollection<DirectorWorkerCapabilityResponse>)caps.Select(c => c.ToContract()).ToArray());
    }

    [HttpGet("capabilities/workers")]
    public ActionResult<IReadOnlyCollection<object>> GetLiveWorkers()
    {
        var workers = capabilityMatcher.GetLiveWorkers();
        var result = workers.Select(w => new
        {
            w.WorkerId,
            w.WorkerName,
            w.WorkerKind,
            w.QueueName,
            w.PluginKey,
            Capabilities = w.Capabilities.ToArray(),
            LastSeenAt = w.LastSeenAt
        }).ToArray();
        return Ok(result);
    }

    [HttpGet("operations/{operationType}")]
    public async Task<ActionResult<DirectorOperationDefinitionResponse>> ResolveOperationDefinition(
        string operationType,
        [FromQuery] int version = 1,
        [FromQuery] string? pluginKey = null,
        CancellationToken ct = default)
    {
        var result = await resolveOperationDefinition.Handle(new ResolveOperationDefinitionQuery
        {
            OperationType = operationType,
            Version = version,
            PluginKey = pluginKey
        }, ct);

        return result.ToOk(this).Convert(item => item.ToContract());
    }

    [HttpPost("operations/validate")]
    public async Task<ActionResult<DirectorOperationValidationResponse>> ValidateOperationPayload(
        [FromBody] DirectorOperationValidationRequest request,
        CancellationToken ct)
    {
        var result = await validateOperationPayload.Handle(new ValidateOperationPayloadQuery
        {
            OperationType = request.OperationType,
            Version = request.Version,
            PluginKey = request.PluginKey,
            PayloadJson = request.PayloadJson
        }, ct);

        return result.ToOk(this).Convert(item => new DirectorOperationValidationResponse(item.IsValid, item.Errors));
    }

    [HttpGet("operations/descriptor")]
    public async Task<ActionResult<DirectorPlannerDescriptorResponse>> BuildPlannerDescriptor(
        [FromQuery] string operationType,
        [FromQuery] int version = 1,
        [FromQuery] string? pluginKey = null,
        CancellationToken ct = default)
    {
        var result = await buildPlannerDescriptor.Handle(new BuildPlannerDescriptorQuery
        {
            OperationType = operationType,
            Version = version,
            PluginKey = pluginKey
        }, ct);

        return result.ToOk(this).Convert(item => new DirectorPlannerDescriptorResponse(
            item.OperationType, item.Version, item.PluginKey, item.WorkerCapability,
            item.Description, item.InputSchemaJson, item.OutputSchemaJson, item.Metadata));
    }

    [AllowAnonymous]
    [HttpPost("plugins")]
    public async Task<ActionResult<RegisterPluginResponse>> RegisterPlugin(
        [FromBody] RegisterPluginRequest request,
        CancellationToken ct)
    {
        var result = await registerPlugin.Handle(new RegisterPluginCommand
        {
            PluginKey = request.PluginKey,
            Description = request.Description,
            EndpointUrl = request.EndpointUrl,
            Operations = request.Operations.Select(op => new RegisterPluginOperationDto
            {
                OperationType = op.OperationType,
                Version = op.Version,
                WorkerCapability = op.WorkerCapability,
                Description = op.Description,
                InputSchemaJson = op.InputSchemaJson,
                OutputSchemaJson = op.OutputSchemaJson
            }).ToArray()
        }, ct);

        return result.ToOk(this).Convert(r => new RegisterPluginResponse(r.PluginKey, r.Status));
    }

    [HttpDelete("plugins/{pluginKey}")]
    public async Task<IActionResult> UnregisterPlugin(string pluginKey, CancellationToken ct)
    {
        var result = await pluginManager.UnregisterPluginAsync(pluginKey, ct);
        return result.IsSuccess ? NoContent() : BadRequest(result.Errors.Select(e => e.Message));
    }

    [AllowAnonymous]
    [HttpPost("plugins/heartbeat")]
    public async Task<IActionResult> PluginHeartbeat(
        [FromBody] PluginHeartbeatRequest request,
        CancellationToken ct)
    {
        var plugin = await pluginManager.GetPluginAsync(request.PluginKey, ct);
        if (plugin is null)
            return NotFound($"Plugin '{request.PluginKey}' not found.");

        await pluginManager.RefreshPluginStatusAsync(request.PluginKey, ct);
        return Ok();
    }

    [AllowAnonymous]
    [HttpPost("capabilities/register-worker")]
    public IActionResult RegisterWorker([FromBody] RegisterWorkerRequest request)
    {
        var registration = new LiveWorkerRegistration(
            request.WorkerId,
            request.WorkerName,
            request.WorkerKind,
            request.QueueName,
            request.Capabilities.ToArray(),
            request.PluginKey,
            DateTime.UtcNow);

        capabilityMatcher.RegisterWorker(registration);
        return Ok();
    }

    [AllowAnonymous]
    [HttpPost("capabilities/unregister-worker")]
    public IActionResult UnregisterWorker([FromBody] UnregisterWorkerRequest request)
    {
        capabilityMatcher.UnregisterWorker(request.WorkerId);
        return Ok();
    }
}

public sealed record RegisterWorkerRequest(
    string WorkerId,
    string WorkerName,
    string WorkerKind,
    string QueueName,
    IReadOnlyCollection<string> Capabilities,
    string? PluginKey = null);

public sealed record UnregisterWorkerRequest(string WorkerId);
