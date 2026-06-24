using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorPatches.Contracts;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Messaging;

public sealed class DirectorPatchSubmittedHandler(
    IDirectorExecutionReadQueries executionReadQueries,
    IHandler<CreateExecutionCommand, Result<Guid>> createExecution,
    IHandler<AttachPatchExecutionCommand, Result<DirectorPatchSnapshotDto>> attachPatchExecution
)
{
    public async Task Handle(DirectorPatchSubmitted message, CancellationToken ct)
    {
        var existing = await executionReadQueries.GetByPatchAsync(message.ProjectId, message.PatchId, ct);
        if (existing is not null)
        {
            var existingAttachResult = await attachPatchExecution.Handle(new AttachPatchExecutionCommand
            {
                ProjectId = message.ProjectId,
                PatchId = message.PatchId,
                ExecutionId = existing.ExecutionId
            }, ct);

            if (existingAttachResult.IsFailed && !existingAttachResult.Errors.Any(error => error.Message.Contains("already attached", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(string.Join("; ", existingAttachResult.Errors.Select(error => error.Message)));
            }

            return;
        }

        var created = await createExecution.Handle(new CreateExecutionCommand
        {
            ProjectId = message.ProjectId,
            PatchId = message.PatchId
        }, ct);

        if (created.IsFailed)
        {
            throw new InvalidOperationException(string.Join("; ", created.Errors.Select(error => error.Message)));
        }

        var createdAttachResult = await attachPatchExecution.Handle(new AttachPatchExecutionCommand
        {
            ProjectId = message.ProjectId,
            PatchId = message.PatchId,
            ExecutionId = created.Value
        }, ct);

        if (createdAttachResult.IsFailed)
        {
            throw new InvalidOperationException(string.Join("; ", createdAttachResult.Errors.Select(error => error.Message)));
        }
    }
}
