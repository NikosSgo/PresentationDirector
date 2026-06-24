using DirectorWorkers;
using DirectorWorkers.Contracts;
using StackExchange.Redis;
using Wolverine;
using Wolverine.RabbitMQ;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration
    .AddJsonFile("directorworkerssettings.json", optional: true, reloadOnChange: false)
    .AddJsonFile($"directorworkerssettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: false)
    .AddEnvironmentVariables();

// Shared Redis connection for heartbeat and cancellation monitoring.
IConnectionMultiplexer redisMultiplexer = null!;
var redisConnectionString = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    redisMultiplexer = ConnectionMultiplexer.Connect(redisConnectionString);
}
builder.Services.AddSingleton<IConnectionMultiplexer>(redisMultiplexer);

builder.Services.AddSingleton(WorkerRuntimeInfo.FromConfiguration(builder.Configuration));
builder.Services.AddSingleton<WorkerTaskTracker>();

// Distributed tracing — continues the trace started in the monolith (Wolverine propagates
// W3C context through RabbitMQ), plus our own spans for node processing and ffmpeg.
builder.Services.AddDirectorTelemetry("DirectorWorkers");

// Wolverine + RabbitMQ for task consumption and event publishing
var rabbitMqConnectionString = builder.Configuration.GetConnectionString("RabbitMq");
builder.Services.AddWolverine(options =>
{
    options.ServiceName = "DirectorWorkers";

    // Long-running operations (video encode with subtitles) can take 30+ minutes.
    // Wolverine's default execution timeout is ~60s which is too short.
    options.DefaultExecutionTimeout = TimeSpan.FromHours(4);

    if (!string.IsNullOrWhiteSpace(rabbitMqConnectionString))
    {
        options.UseRabbitMq(rabbitMqConnectionString).AutoProvision();
    }

    // Listen for standard worker tasks on the core queue
    // ExecutionTimeLimit: long-running exports (7-min video encode) can take 30+ minutes
    options.ListenToRabbitQueue(DirectorExecutionWorkerRouting.StandardQueue)
        .Named(DirectorExecutionWorkerRouting.StandardQueue)
        .MaximumParallelMessages(1)
        .CircuitBreaker(cb => cb.PauseTime = TimeSpan.FromSeconds(5));

    // Explicitly register the handler since it's in the DirectorWorkers assembly
    options.Discovery.IncludeType<StandardWorkerExecutionTaskHandler>();
});

builder.Services.AddHostedService<WorkerRegistrationService>();
builder.Services.AddHostedService<WorkerHeartbeatService>();
builder.Services.AddSingleton<WorkerCancellationMonitor>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<WorkerCancellationMonitor>());

var host = builder.Build();
await host.RunAsync();
