using System.Text.Json;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

public sealed class DirectorChunkedRenderPlanner
{
    private const int DefaultChunkDurationSeconds = 30;
    private const int MaxChunkCount = 16;

    public IReadOnlyCollection<DirectorExecutionNodeModel> PlanChunks(
        Guid executionId,
        DirectorExecutionNodeModel originalNode,
        double totalDurationSeconds,
        int sortOrderStart)
    {
        if (originalNode.OperationType is not ("render-preview" or "export-video"))
            return [originalNode];

        if (totalDurationSeconds <= 0)
            return [originalNode];

        var chunkCount = (int)Math.Ceiling(totalDurationSeconds / DefaultChunkDurationSeconds);
        chunkCount = Math.Min(chunkCount, MaxChunkCount);

        if (chunkCount <= 1)
            return [originalNode];

        var chunks = new List<DirectorExecutionNodeModel>();
        var chunkNodeIds = new List<Guid>();

        for (var i = 0; i < chunkCount; i++)
        {
            var chunkId = Guid.NewGuid();
            chunkNodeIds.Add(chunkId);
            var chunkStart = i * DefaultChunkDurationSeconds;
            var chunkDuration = Math.Min(DefaultChunkDurationSeconds, totalDurationSeconds - chunkStart);

            var chunkInstruction = JsonSerializer.Serialize(new
            {
                originalInstruction = JsonSerializer.Deserialize<JsonElement>(originalNode.InstructionJson),
                chunkIndex = i,
                chunkCount,
                chunkStartSeconds = chunkStart,
                chunkDurationSeconds = chunkDuration,
                totalDurationSeconds
            });

            chunks.Add(DirectorExecutionNodeModel.Create(
                executionId,
                sortOrderStart + i,
                "render-chunk",
                originalNode.OperationVersion,
                originalNode.PluginKey,
                originalNode.WorkerCapability,
                chunkInstruction,
                originalNode.DependsOn,
                new Dictionary<string, string>
                {
                    ["chunkIndex"] = i.ToString(),
                    ["isChunk"] = "true",
                    ["parentOperation"] = originalNode.OperationType
                },
                chunkId));
        }

        var mergeNodeId = Guid.NewGuid();
        var mergeInstruction = JsonSerializer.Serialize(new
        {
            parentOperation = originalNode.OperationType,
            chunkCount,
            outputConfig = "merge"
        });

        chunks.Add(DirectorExecutionNodeModel.Create(
            executionId,
            sortOrderStart + chunkCount,
            "merge-chunks",
            1,
            null,
            "core.merge-chunks",
            mergeInstruction,
            chunkNodeIds.AsReadOnly(),
            new Dictionary<string, string>
            {
                ["isMerge"] = "true",
                ["parentOperation"] = originalNode.OperationType
            },
            mergeNodeId));

        return chunks;
    }
}
