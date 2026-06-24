using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Presentation.Realtime;

public static class DirectorExecutionHubRoutes
{
    public const string Execution = "/hubs/director/execution";
}

public static class DirectorExecutionHubGroups
{
    public const string RuntimeWorkers = "director:runtime:workers";

    public static string ExecutionGroup(Guid executionId) => $"director:execution:{executionId:N}";
}

public static class DirectorExecutionHubMethods
{
    public const string ExecutionActivityAppended = "director.execution.activity.appended";
    public const string WorkerSnapshotUpdated = "director.execution.worker.updated";

    public const string ExecutionStatusChanged = "director.execution.status.changed";
    public const string ExecutionNodeStatusChanged = "director.execution.node.status.changed";
    public const string ExecutionNodeProgress = "director.execution.node.progress";
}

[Authorize]
public sealed class DirectorExecutionHub(
    IDirectorProjectReadQueries projectReadQueries,
    IHandler<GetExecutionQuery, Result<DirectorExecutionDto>> getExecution,
    IHandler<ListExecutionsQuery, Result<IReadOnlyCollection<DirectorExecutionDto>>> listExecutions,
    ILogger<DirectorExecutionHub> logger
) : Hub
{
    public async Task JoinExecution(string projectId, string executionId)
    {
        if (!Guid.TryParse(projectId, out var parsedProjectId))
        {
            throw new HubException("Invalid project id");
        }

        if (!Guid.TryParse(executionId, out var parsedExecutionId))
        {
            throw new HubException("Invalid execution id");
        }

        if (await projectReadQueries.GetByIdAsync(parsedProjectId, Context.ConnectionAborted) is null)
        {
            throw new HubException("Project not found");
        }

        var executionResult = await getExecution.Handle(new GetExecutionQuery
        {
            ProjectId = parsedProjectId,
            ExecutionId = parsedExecutionId
        }, Context.ConnectionAborted);

        if (executionResult.IsFailed)
        {
            throw new HubException(executionResult.Errors[0].Message);
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, DirectorExecutionHubGroups.ExecutionGroup(parsedExecutionId));
        logger.LogInformation(
            "DirectorExecutionHub JoinExecution ok. ConnectionId={ConnectionId}, ProjectId={ProjectId}, ExecutionId={ExecutionId}",
            Context.ConnectionId,
            parsedProjectId,
            parsedExecutionId);
    }

    public Task LeaveExecution(string executionId)
    {
        if (!Guid.TryParse(executionId, out var parsedExecutionId))
        {
            throw new HubException("Invalid execution id");
        }

        return Groups.RemoveFromGroupAsync(Context.ConnectionId, DirectorExecutionHubGroups.ExecutionGroup(parsedExecutionId));
    }

    public async Task<IReadOnlyCollection<string>> JoinProjectExecutions(string projectId)
    {
        try
        {
            if (!Guid.TryParse(projectId, out var parsedProjectId))
            {
                throw new HubException("Invalid project id");
            }

            if (await projectReadQueries.GetByIdAsync(parsedProjectId, Context.ConnectionAborted) is null)
            {
                throw new HubException("Project not found");
            }

            var executionsResult = await listExecutions.Handle(
                new ListExecutionsQuery { ProjectId = parsedProjectId },
                Context.ConnectionAborted);

            if (executionsResult.IsFailed)
            {
                throw new HubException(executionsResult.Errors[0].Message);
            }

            var executionIds = new List<string>();
            foreach (var execution in executionsResult.Value)
            {
                var groupName = DirectorExecutionHubGroups.ExecutionGroup(execution.ExecutionId);
                await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
                executionIds.Add(execution.ExecutionId.ToString());
            }

            logger.LogInformation(
                "DirectorExecutionHub JoinProjectExecutions ok. ConnectionId={ConnectionId}, ProjectId={ProjectId}, ExecutionCount={Count}",
                Context.ConnectionId,
                parsedProjectId,
                executionIds.Count);

            return executionIds.AsReadOnly();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "DirectorExecutionHub JoinProjectExecutions FAILED. ProjectId={ProjectId}, Error={Error}", projectId, ex.Message);
            throw;
        }
    }

    public Task<string> Ping()
    {
        logger.LogInformation("DirectorExecutionHub Ping received from {ConnectionId}", Context.ConnectionId);
        return Task.FromResult("pong");
    }

    public override async Task OnConnectedAsync()
    {
        logger.LogInformation("DirectorExecutionHub connected. ConnectionId={ConnectionId}, User={User}", Context.ConnectionId, Context.UserIdentifier);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (exception is not null)
            logger.LogError(exception, "DirectorExecutionHub disconnected with error. ConnectionId={ConnectionId}", Context.ConnectionId);
        else
            logger.LogInformation("DirectorExecutionHub disconnected. ConnectionId={ConnectionId}", Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    public Task JoinRuntime()
    {
        return Groups.AddToGroupAsync(Context.ConnectionId, DirectorExecutionHubGroups.RuntimeWorkers);
    }

    public Task LeaveRuntime()
    {
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, DirectorExecutionHubGroups.RuntimeWorkers);
    }
}
