namespace LooselyCoupledMonolith.Features.DirectorPatches.Presentation.Dto;

public sealed class CreatePatchResponse
{
    public Guid PatchId { get; set; }
    public string Url { get; set; } = string.Empty;
}
