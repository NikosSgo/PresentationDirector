using LooselyCoupledMonolith.Features.DirectorRegistry.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorRegistry.Contracts;

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Application;

internal static class DirectorRegistryContractConversions
{
    public static DirectorOperationDefinitionResponse ToContract(this DirectorOperationDefinitionDto dto) =>
        new(dto.OperationType, dto.Version, dto.PluginKey, dto.WorkerCapability, dto.Description,
            dto.InputSchemaJson, dto.OutputSchemaJson);

    public static DirectorPluginResponse ToContract(this DirectorPluginDto dto) =>
        new(dto.PluginKey, dto.Description, dto.EndpointUrl, dto.Status, dto.LastHeartbeatAt,
            dto.Operations.Select(o => o.ToContract()).ToArray());

    public static DirectorWorkerCapabilityResponse ToContract(this DirectorWorkerCapabilityDto dto) =>
        new(dto.Capability, dto.Operations.ToArray());
}
