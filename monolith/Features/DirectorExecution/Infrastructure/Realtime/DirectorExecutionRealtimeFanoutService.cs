using LooselyCoupledMonolith.Features.DirectorExecution.Contracts;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Entities;
using LooselyCoupledMonolith.Features.DirectorExecution.Presentation.Realtime;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Realtime;

public sealed class DirectorExecutionRealtimeFanoutService(
    IServiceScopeFactory scopeFactory,
    IHubContext<DirectorExecutionHub> hubContext,
    ILogger<DirectorExecutionRealtimeFanoutService> logger
) : BackgroundService
{
    private DateTime _activityCursor = DateTime.MinValue;
    private bool _initialized;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await FanoutAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Director execution realtime fanout iteration failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }

    private async Task FanoutAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<DirectorExecutionDbContext>();

        if (!_initialized)
        {
            _activityCursor = await dbContext.Activities.AsNoTracking()
                .OrderByDescending(item => item.CreatedAt)
                .Select(item => (DateTime?)item.CreatedAt)
                .FirstOrDefaultAsync(ct)
                ?? DateTime.UtcNow;

            _initialized = true;
            return;
        }

        var newActivities = await dbContext.Activities.AsNoTracking()
            .Where(item => item.CreatedAt > _activityCursor)
            .OrderBy(item => item.CreatedAt)
            .ToListAsync(ct);

        foreach (var activity in newActivities)
        {
            await hubContext.Clients
                .Group(DirectorExecutionHubGroups.ExecutionGroup(activity.ExecutionId))
                .SendAsync(
                    DirectorExecutionHubMethods.ExecutionActivityAppended,
                    ToContract(activity),
                    ct);

            _activityCursor = activity.CreatedAt;
        }

    }

    private static ExecutionActivityAppendedMessage ToContract(DirectorExecutionActivityEntity entity) =>
        new(
            ActivityId: entity.Id,
            ExecutionId: entity.ExecutionId,
            ExecutionNodeId: entity.ExecutionNodeId,
            LeaseId: entity.LeaseId,
            Category: entity.ActivityType,
            Message: entity.Summary,
            MetadataJson: entity.DetailsJson,
            OccurredAt: entity.OccurredAt.ToString("O"),
            CreatedAt: entity.CreatedAt.ToString("O"));

}
