using System.Text;
using System.Text.Json;
using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using DirectorWorkers.Contracts;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorExecution.Contracts;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Repositories;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.UseCases;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

using System.Collections.Concurrent;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Realtime;

public sealed class WorkerEventConsumerService : BackgroundService
{
    private readonly IConnectionFactory _rabbitMqConnectionFactory;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WorkerEventConsumerService> _logger;
    private readonly IServiceProvider _serviceProvider;

    // Throttles DB writes for rapid progress updates — still forwards to SignalR.
    private readonly ConcurrentDictionary<Guid, DateTime> _lastProgressDbWrite = new();
    private static readonly TimeSpan ProgressDbThrottleInterval = TimeSpan.FromSeconds(1);

    public WorkerEventConsumerService(
        IConnectionFactory rabbitMqConnectionFactory,
        IServiceScopeFactory scopeFactory,
        ILogger<WorkerEventConsumerService> logger,
        IServiceProvider serviceProvider)
    {
        _rabbitMqConnectionFactory = rabbitMqConnectionFactory;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _serviceProvider = serviceProvider;
    }

    private IExecutionSignalRNotifier? Notifier => _serviceProvider.GetService<IExecutionSignalRNotifier>();

    private const string ProgressQueue = "director.event.worker.progress";
    private const string CompletionQueue = "director.event.worker.completion";
    private const string FailureQueue = "director.event.worker.failure";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connection = await _rabbitMqConnectionFactory.CreateConnectionAsync(stoppingToken);
        await using var _ = connection.ConfigureAwait(false);

        var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await using var __ = channel.ConfigureAwait(false);

        await channel.QueueDeclareAsync(ProgressQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(CompletionQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(FailureQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);

        StartConsumer(channel, ProgressQueue, HandleProgressMessage, stoppingToken);
        StartConsumer(channel, CompletionQueue, HandleCompletionMessage, stoppingToken);
        StartConsumer(channel, FailureQueue, HandleFailureMessage, stoppingToken);

        _logger.LogInformation("Worker event consumers started on {Progress}, {Completion}, {Failure}",
            ProgressQueue, CompletionQueue, FailureQueue);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void StartConsumer(
        IChannel channel,
        string queueName,
        Func<string, CancellationToken, Task> handler,
        CancellationToken stoppingToken)
    {
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            var body = Encoding.UTF8.GetString(eventArgs.Body.Span);
            try
            {
                await handler(body, stoppingToken);
                await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process message from queue {Queue}", queueName);
                await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
            }
        };

        channel.BasicConsumeAsync(queue: queueName, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);
    }

    private async Task HandleProgressMessage(string body, CancellationToken ct)
    {
        var message = JsonSerializer.Deserialize<WorkerExecutionProgressContract>(body, JsonOptions);
        if (message is null)
        {
            _logger.LogWarning("Failed to deserialize progress message");
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var workerRuntimeStore = scope.ServiceProvider.GetRequiredService<IDirectorWorkerRuntimeStore>();
        var executionRepository = scope.ServiceProvider.GetRequiredService<IDirectorExecutionRepository>();

        // Throttle DB writes: skip if last write for this lease was <1s ago.
        var now = DateTime.UtcNow;
        var lastWrite = _lastProgressDbWrite.GetOrAdd(message.LeaseId, _ => DateTime.MinValue);
        var shouldTouchDb = (now - lastWrite) >= ProgressDbThrottleInterval || message.Progress >= 100;
        if (shouldTouchDb)
        {
            _lastProgressDbWrite[message.LeaseId] = now;
            try
            {
                await workerRuntimeStore.TouchLeaseProgressAsync(
                    message.LeaseId,
                    message.WorkerId,
                    message.Progress,
                    ct);
            }
            catch (InvalidOperationException ex)
            {
                // Lease bookkeeping must not poison the progress queue — a nack here would
                // requeue the message forever while the node itself keeps running fine.
                _logger.LogWarning("Could not touch lease {LeaseId}: {Error}. Forwarding progress anyway.",
                    message.LeaseId, ex.Message);
            }
        }

        var execution = await executionRepository.GetByIdAsync(message.ExecutionId, ct);
        if (execution is not null)
        {
            var notifier = Notifier;
            if (notifier is not null)
            {
                await notifier.NotifyNodeProgress(
                    message.ExecutionId,
                    message.ExecutionNodeId,
                    message.Progress,
                    ct,
                    message.Phase,
                    message.PhaseProgress,
                    message.EtaSeconds);
            }
        }
    }

    private async Task HandleCompletionMessage(string body, CancellationToken ct)
    {
        var message = JsonSerializer.Deserialize<WorkerExecutionCompletionContract>(body, JsonOptions);
        if (message is null) return;

        using var scope = _scopeFactory.CreateScope();
        var workerRuntimeStore = scope.ServiceProvider.GetRequiredService<IDirectorWorkerRuntimeStore>();
        var executionRepository = scope.ServiceProvider.GetRequiredService<IDirectorExecutionRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IDirectorExecutionUnitOfWork>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDirectorExecutionDispatcher>();

        var execution = await executionRepository.GetByIdAsync(message.ExecutionId, ct);
        if (execution is null)
        {
            _logger.LogWarning("Execution {ExecutionId} not found for completion event.", message.ExecutionId);
            return;
        }

        // Idempotency: if node already succeeded (e.g. duplicate delivery), skip processing
        // but still trigger follow-up dispatch in case it was missed.
        var targetNode = execution.Nodes.FirstOrDefault(n => n.Id == message.ExecutionNodeId);
        if (targetNode?.Status == DirectorExecutionNodeModel.NodeStatus.Succeeded)
        {
            await dispatcher.DispatchReadyAsync(execution.ProjectId, execution.Id, ct);
            return;
        }

        var previousStatus = execution.Status;
        var registerGeneratedAsset = scope.ServiceProvider.GetRequiredService<IHandler<RegisterGeneratedAssetCommand, Result<Guid>>>();

        foreach (var artifact in message.Artifacts)
        {
            execution.RegisterArtifact(DirectorArtifactModel.Create(
                execution.Id,
                artifact.Name,
                artifact.Kind,
                message.ExecutionNodeId,
                artifact.StorageKey,
                artifact.MetadataJson));

            // If the artifact has a storage key, also register it as a project asset.
            // When the key starts with "projects/", the file was uploaded by the worker
            // directly to its final location via a presigned URL — skip the copy.
            if (!string.IsNullOrWhiteSpace(artifact.StorageKey))
            {
                var skipCopy = artifact.StorageKey.StartsWith("projects/", StringComparison.Ordinal);
                var assetResult = await registerGeneratedAsset.Handle(
                    new RegisterGeneratedAssetCommand
                    {
                        ProjectId = message.ProjectId,
                        Name = Path.GetFileNameWithoutExtension(artifact.Name),
                        OriginalFileName = artifact.Name,
                        ContentType = DirectorArtifactMetadata.ReadContentType(artifact.MetadataJson),
                        SourceStorageKey = artifact.StorageKey,
                        MetadataJson = artifact.MetadataJson,
                        SkipCopy = skipCopy
                    }, ct);

                if (assetResult.IsFailed)
                {
                    _logger.LogWarning(
                        "Failed to register asset from completion artifact {ArtifactName} for execution {ExecutionId}: {Errors}",
                        artifact.Name,
                        message.ExecutionId,
                        string.Join("; ", assetResult.Errors.Select(e => e.Message)));
                }
            }
        }

        execution.ReportNodeProgress(message.ExecutionNodeId, 95);
        await SaveAsync(execution, executionRepository, unitOfWork, ct);

        execution.CompleteNode(message.ExecutionNodeId);
        await SaveAsync(execution, executionRepository, unitOfWork, ct);

        try
        {
            await workerRuntimeStore.CompleteLeaseAsync(message.LeaseId, message.WorkerId, ct);
        }
        catch (InvalidOperationException ex)
        {
            // The node is already completed and saved — a lease bookkeeping failure must not
            // nack the message: redelivery would hit the idempotency branch above and the
            // SignalR completion notifications below would never be sent.
            _logger.LogWarning("Could not complete lease {LeaseId} for worker {WorkerId}: {Error}. Proceeding.",
                message.LeaseId, message.WorkerId, ex.Message);
        }

        var notifier = Notifier;
        if (notifier is not null)
        {
            await notifier.NotifyNodeStatusChanged(
                message.ExecutionId,
                message.ExecutionNodeId,
                execution.Nodes.First(n => n.Id == message.ExecutionNodeId).OperationType,
                DirectorExecutionNodeModel.NodeStatus.Succeeded.ToString(),
                execution.Progress,
                null,
                ct);

            if (execution.Status != previousStatus)
            {
                await notifier.NotifyExecutionStatusChanged(
                    message.ExecutionId,
                    execution.Status.ToString(),
                    execution.Progress,
                    execution.ErrorSummary,
                    ct);
            }
        }

        var dispatchResult = await dispatcher.DispatchReadyAsync(execution.ProjectId, execution.Id, ct);
        if (dispatchResult.IsFailed)
        {
            _logger.LogWarning(
                "Follow-up dispatch after worker completion failed: {Errors}",
                string.Join("; ", dispatchResult.Errors.Select(e => e.Message)));
        }
    }

    private async Task HandleFailureMessage(string body, CancellationToken ct)
    {
        var message = JsonSerializer.Deserialize<WorkerExecutionFailureContract>(body, JsonOptions);
        if (message is null) return;

        using var scope = _scopeFactory.CreateScope();
        var workerRuntimeStore = scope.ServiceProvider.GetRequiredService<IDirectorWorkerRuntimeStore>();
        var executionRepository = scope.ServiceProvider.GetRequiredService<IDirectorExecutionRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IDirectorExecutionUnitOfWork>();

        try
        {
            await workerRuntimeStore.FailLeaseAsync(message.LeaseId, message.WorkerId, message.ErrorMessage, ct);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not owned") || ex.Message.Contains("not found"))
        {
            // Lease ownership changed (worker restarted) or lease already cleaned up — still fail the node.
            _logger.LogWarning("Could not fail lease {LeaseId} for worker {WorkerId}: {Error}. Proceeding to fail node.",
                message.LeaseId, message.WorkerId, ex.Message);
        }

        var execution = await executionRepository.GetByIdAsync(message.ExecutionId, ct);
        if (execution is null)
        {
            _logger.LogWarning("Execution {ExecutionId} not found for failure event.", message.ExecutionId);
            return;
        }

        var targetNode = execution.Nodes.FirstOrDefault(n => n.Id == message.ExecutionNodeId);
        if (targetNode?.Status == DirectorExecutionNodeModel.NodeStatus.Failed)
        {
            return; // Already failed, idempotent
        }

        execution.FailNode(message.ExecutionNodeId, message.ErrorMessage);
        await SaveAsync(execution, executionRepository, unitOfWork, ct);

        var notifier = Notifier;
        if (notifier is not null)
        {
            await notifier.NotifyNodeStatusChanged(
                message.ExecutionId,
                message.ExecutionNodeId,
                execution.Nodes.First(n => n.Id == message.ExecutionNodeId).OperationType,
                DirectorExecutionNodeModel.NodeStatus.Failed.ToString(),
                execution.Progress,
                message.ErrorMessage,
                ct);

            await notifier.NotifyExecutionStatusChanged(
                message.ExecutionId,
                execution.Status.ToString(),
                execution.Progress,
                execution.ErrorSummary,
                ct);
        }
    }

    private static async Task SaveAsync(
        DirectorExecutionModel execution,
        IDirectorExecutionRepository executionRepository,
        IDirectorExecutionUnitOfWork unitOfWork,
        CancellationToken ct)
    {
        await using var scope = await unitOfWork.BeginAsync(ct);
        await executionRepository.UpdateAsync(execution, ct);
        await scope.CommitAsync(ct);
    }
}
