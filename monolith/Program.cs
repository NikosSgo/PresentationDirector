using LooselyCoupledMonolith.Common.Infrastructure.Messaging;
using LooselyCoupledMonolith.Features.Auth;
using LooselyCoupledMonolith.Features.Chat;
using LooselyCoupledMonolith.Features.Chat.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorAI;
using LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorFile;
using LooselyCoupledMonolith.Features.DirectorProjects;
using LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorPatches;
using LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorExecution;
using LooselyCoupledMonolith.Features.DirectorExecution.Contracts;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorRegistry;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence.Entities;
using DirectorWorkers.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using OpenTelemetry.Trace;
using Wolverine.RabbitMQ;

var builder = WebApplication.CreateBuilder(args);

// Distributed tracing: one trace per execution across HTTP → Wolverine → RabbitMQ → workers.
builder.Services.AddDirectorTelemetry(
    "LooselyCoupledMonolith",
    tracing => tracing.AddAspNetCoreInstrumentation());

var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    builder.Services
        .AddDataProtection()
        .SetApplicationName("LooselyCoupledMonolith")
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
}

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Loosely Coupled Monolith API",
        Version = "v1"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Bearer token for API calls.",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            }
        ] = []
    });
});
builder.Services.AddApplicationMessaging(builder.Configuration, "LooselyCoupledMonolith");
builder.Services.AddAuthFeature(builder.Configuration);
builder.Services.AddChatFeature(builder.Configuration);
builder.Services.AddDirectorFileFeature(builder.Configuration);
builder.Services.AddDirectorProjectsFeature(builder.Configuration);
builder.Services.AddDirectorRegistryFeature(builder.Configuration);
builder.Services.AddDirectorPatchesFeature(builder.Configuration);
builder.Services.AddDirectorExecutionFeature(builder.Configuration);

builder.Services.AddDirectorAIFeature(builder.Configuration);

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<ChatDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DirectorProjectsDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DirectorPatchesDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DirectorExecutionDbContext>().Database.MigrateAsync();
    
    await scope.ServiceProvider.GetRequiredService<DirectorAiDbContext>().Database.MigrateAsync();

    var registryDb = scope.ServiceProvider.GetRequiredService<DirectorRegistryDbContext>();
    await registryDb.Database.MigrateAsync();
    
    var builtInOperations = new (string operationType, string workerCapability, string? pluginKey, string description, string? operationIntent)[]
    {
        ("add-asset-to-timeline", "core.add-asset-to-timeline", null, "Built-in operation 'add-asset-to-timeline'", "timeline-mutating"),
        ("trim-clip", "core.trim-clip", null, "Built-in operation 'trim-clip'", "timeline-mutating"),
        ("move-clip", "core.move-clip", null, "Built-in operation 'move-clip'", "timeline-mutating"),
        ("remove-clip", "core.remove-clip", null, "Built-in operation 'remove-clip'", "timeline-mutating"),
        ("render-preview", "core.render-preview", null, "Built-in operation 'render-preview'", "output-operation"),
        ("export-video", "core.export-video", null, "Built-in operation 'export-video'", "output-operation"),
        ("detect-scenes", "plugin.media-analyzer.detect-scenes", "media-analyzer", "Detect scene changes using PySceneDetect", "read-only-analysis"),
        ("generate-thumbnail", "plugin.media-analyzer.generate-thumbnail", "media-analyzer", "Generate thumbnail from video frame", "output-operation"),
        // Track operations
        ("add-track", "core.add-track", null, "Create a new track", "timeline-mutating"),
        ("update-track", "core.update-track", null, "Update track properties (mute, lock, label, etc.)", "timeline-mutating"),
        ("remove-track", "core.remove-track", null, "Remove a track and all its clips", "timeline-mutating"),
        ("reorder-track", "core.reorder-track", null, "Change track stacking order", "timeline-mutating"),
        // Extended clip operations
        ("split-clip", "core.split-clip", null, "Split a clip at a given time into two", "timeline-mutating"),
        ("merge-clips", "core.merge-clips", null, "Merge consecutive clips on the same track into one", "timeline-mutating"),
        ("set-clip-speed", "core.set-clip-speed", null, "Change clip playback speed", "timeline-mutating"),
        ("set-clip-volume", "core.set-clip-volume", null, "Change clip audio volume", "timeline-mutating"),
        ("set-clip-transform", "core.set-clip-transform", null, "Set clip visual transform (position, scale, rotation, opacity)", "timeline-mutating"),
        ("set-clip-enabled", "core.set-clip-enabled", null, "Show or hide a clip", "timeline-mutating"),
        ("set-clip-motion-blur", "core.set-clip-motion-blur", null, "Set frame-averaging motion blur amount (0..1) on a clip", "timeline-mutating"),
        ("set-clip-fade", "core.set-clip-fade", null, "Set fade-in/out durations (seconds) on a clip — video fades from/to black, audio fades silence", "timeline-mutating"),
        // Keyframe operations
        ("add-keyframe", "core.add-keyframe", null, "Add a keyframe to a clip property", "timeline-mutating"),
        ("remove-keyframe", "core.remove-keyframe", null, "Remove a keyframe from a clip property", "timeline-mutating"),
        // High-level camera move: one op → cinematic zoom/pan keyframes on a clip (start→end)
        ("add-ken-burns", "core.add-ken-burns", null, "Apply a cinematic Ken Burns camera move (zoom/pan from start to end) to a clip in one operation", "timeline-mutating"),
        // Deterministic VLM camera: aim at a bbox; worker computes pan centre + box-fitting zoom
        ("add-focus-region", "core.add-focus-region", null, "Aim the camera at a region given its bbox [x,y,w,h] (0..1) — the worker computes the pan centre and a zoom that frames the box. Optional fromBbox glides from one region to another", "timeline-mutating"),
        // Spotlight (focus-blur) effect
        ("add-spotlight", "core.add-spotlight", null, "Add a focus-blur spotlight on a clip region (blurs everything outside a feathered box)", "timeline-mutating"),
        ("remove-spotlight", "core.remove-spotlight", null, "Remove a spotlight effect from a clip", "timeline-mutating"),
        // Text overlay
        ("add-text", "core.add-text", null, "Add a timeline text overlay (lower-third/title/callout) rendered via drawtext", "timeline-mutating"),
        ("remove-text", "core.remove-text", null, "Remove a text overlay", "timeline-mutating"),
        // Transition operations
        ("add-transition", "core.add-transition", null, "Add a transition between two clips", "timeline-mutating"),
        ("update-transition", "core.update-transition", null, "Update a transition's type or duration", "timeline-mutating"),
        ("remove-transition", "core.remove-transition", null, "Remove a transition", "timeline-mutating"),
        // Marker / Work area operations
        ("add-marker", "core.add-marker", null, "Add a marker on the timestamp ruler", "timeline-mutating"),
        ("remove-marker", "core.remove-marker", null, "Remove a marker", "timeline-mutating"),
        ("set-work-area", "core.set-work-area", null, "Set the render in/out range", "timeline-mutating"),
        // AI-generated subtitle track
        ("add-subtitle-track", "core.add-subtitle-track", null, "Apply subtitle track to timeline (soft: browser CC track; hard: burned into render)", "read-only-analysis"),
        // Motion graphic overlay (produced by remotion-renderer plugin, applied during render)
        ("add-motion-graphic", "core.add-motion-graphic", null, "Apply a pre-rendered WebM motion graphic as a video overlay at the specified timestamp", "timeline-mutating"),
    };

    foreach (var (operationType, workerCapability, pluginKey, description, operationIntent) in builtInOperations)
    {
        var existing = await registryDb.OperationDefinitions.FirstOrDefaultAsync(op =>
            op.OperationType == operationType &&
            op.Version == 1 &&
            op.PluginKey == pluginKey);
        if (existing is null)
        {
            registryDb.OperationDefinitions.Add(new DirectorOperationDefinitionEntity
            {
                Id = Guid.NewGuid(),
                OperationType = operationType,
                Version = 1,
                PluginKey = pluginKey,
                WorkerCapability = workerCapability,
                Description = description,
                OperationIntent = operationIntent,
            });
        }
        else if (existing.OperationIntent != operationIntent)
        {
            existing.OperationIntent = operationIntent;
        }
    }
    
    await registryDb.SaveChangesAsync();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(15),
});

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapChatFeature();
app.MapDirectorExecutionFeature();

app.Run();
