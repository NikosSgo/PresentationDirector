using System.Text.Json;
using FluentResults;
using LooselyCoupledMonolith.Features.DirectorRegistry.Domain.PluginSystem;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.PluginSystem;

public sealed class PluginManager : IPluginManager
{
    private const string CorePluginKey = "core";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = false
    };

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PluginManager> _logger;

    public PluginManager(
        IServiceScopeFactory scopeFactory,
        ILogger<PluginManager> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<Result<PluginManifestModel>> RegisterFromManifestAsync(
        PluginManifestModel manifest, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(manifest.PluginKey))
            return Result.Fail<PluginManifestModel>("PluginKey is required.");

        if (manifest.PluginKey == CorePluginKey)
            return Result.Fail<PluginManifestModel>("'core' is a reserved plugin key.");

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DirectorRegistryDbContext>();

        var now = DateTime.UtcNow;

        var plugin = await db.PluginDefinitions
            .FirstOrDefaultAsync(p => p.PluginKey == manifest.PluginKey, ct);

        if (plugin is null)
        {
            plugin = new DirectorPluginDefinitionEntity
            {
                PluginKey = manifest.PluginKey,
                Description = manifest.Description,
                EndpointUrl = manifest.EndpointUrl,
                Status = "active",
                LastHeartbeatAt = now
            };
            db.PluginDefinitions.Add(plugin);
        }
        else
        {
            plugin.Description = manifest.Description ?? plugin.Description;
            plugin.EndpointUrl = manifest.EndpointUrl ?? plugin.EndpointUrl;
            plugin.Status = "active";
            plugin.LastHeartbeatAt = now;
        }

        var manifestOpTypes = manifest.Operations.Select(op => op.Type).ToHashSet();
        var existingOps = await db.OperationDefinitions
            .Where(op => op.PluginKey == manifest.PluginKey)
            .ToListAsync(ct);

        foreach (var existingOp in existingOps)
        {
            if (!manifestOpTypes.Contains(existingOp.OperationType))
            {
                db.OperationDefinitions.Remove(existingOp);
            }
        }

        foreach (var op in manifest.Operations)
        {
            var existingOp = existingOps.FirstOrDefault(e =>
                e.OperationType == op.Type && e.Version == op.Version);

            if (existingOp is null)
            {
                var entity = new DirectorOperationDefinitionEntity
                {
                    Id = Guid.NewGuid(),
                    OperationType = op.Type,
                    Version = op.Version,
                    PluginKey = manifest.PluginKey,
                    WorkerCapability = op.WorkerCapability,
                    Description = op.Description,
                    InputSchemaJson = op.InputSchemaJson,
                    OutputSchemaJson = op.OutputSchemaJson,
                    OperationIntent = op.OperationIntent
                };
                db.OperationDefinitions.Add(entity);
            }
            else
            {
                existingOp.WorkerCapability = op.WorkerCapability;
                existingOp.Description = op.Description ?? existingOp.Description;
                existingOp.InputSchemaJson = op.InputSchemaJson;
                existingOp.OutputSchemaJson = op.OutputSchemaJson;
                existingOp.OperationIntent = op.OperationIntent;
            }
        }

        await db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Plugin '{PluginKey}' v{Version} registered with {OperationCount} operations.",
            manifest.PluginKey, manifest.Version, manifest.Operations.Count);

        return Result.Ok(manifest);
    }

    public async Task<Result> UnregisterPluginAsync(string pluginKey, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DirectorRegistryDbContext>();

        if (pluginKey == CorePluginKey)
            return Result.Fail("Cannot unregister the 'core' plugin.");

        var plugin = await db.PluginDefinitions
            .FirstOrDefaultAsync(p => p.PluginKey == pluginKey, ct);

        if (plugin is null)
            return Result.Fail($"Plugin '{pluginKey}' not found.");

        var operations = await db.OperationDefinitions
            .Where(op => op.PluginKey == pluginKey)
            .ToListAsync(ct);

        foreach (var op in operations)
        {
            db.OperationDefinitions.Remove(op);
        }

        db.PluginDefinitions.Remove(plugin);
        await db.SaveChangesAsync(ct);

        _logger.LogInformation("Plugin '{PluginKey}' unregistered with {OperationCount} operations.", pluginKey, operations.Count);

        return Result.Ok();
    }

    public async Task<PluginManifestModel?> GetPluginAsync(string pluginKey, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DirectorRegistryDbContext>();

        var plugin = await db.PluginDefinitions
            .FirstOrDefaultAsync(p => p.PluginKey == pluginKey, ct);

        if (plugin is null) return null;

        var operations = await db.OperationDefinitions
            .Where(op => op.PluginKey == pluginKey)
            .ToListAsync(ct);

        return new PluginManifestModel(
            plugin.PluginKey,
            plugin.PluginKey,
            "1.0.0",
            plugin.Description,
            plugin.EndpointUrl,
            operations.Select(op => new PluginManifestOperationModel(
                op.OperationType, op.Version, op.Description,
                op.WorkerCapability, op.InputSchemaJson, op.OutputSchemaJson, op.OperationIntent)).ToArray(),
            null, null);
    }

    public async Task<IReadOnlyCollection<PluginManifestModel>> ListPluginsAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DirectorRegistryDbContext>();

        var plugins = await db.PluginDefinitions.ToListAsync(ct);
        var allOps = await db.OperationDefinitions.ToListAsync(ct);

        return plugins.Select(plugin =>
        {
            var ops = allOps.Where(op => op.PluginKey == plugin.PluginKey).ToList();
            return new PluginManifestModel(
                plugin.PluginKey, plugin.PluginKey, "1.0.0",
                plugin.Description, plugin.EndpointUrl,
                ops.Select(op => new PluginManifestOperationModel(
                    op.OperationType, op.Version, op.Description,
                    op.WorkerCapability, op.InputSchemaJson, op.OutputSchemaJson, op.OperationIntent)).ToArray(),
                null, null);
        }).ToArray();
    }

    public async Task<Result> RefreshPluginStatusAsync(string pluginKey, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DirectorRegistryDbContext>();

        var plugin = await db.PluginDefinitions
            .FirstOrDefaultAsync(p => p.PluginKey == pluginKey, ct);

        if (plugin is null)
            return Result.Fail($"Plugin '{pluginKey}' not found.");

        var staleThreshold = TimeSpan.FromMinutes(5);
        if (plugin.LastHeartbeatAt.HasValue &&
            DateTime.UtcNow - plugin.LastHeartbeatAt.Value > TimeSpan.FromMinutes(5))
        {
            plugin.Status = "stale";
        }
        else
        {
            plugin.Status = "active";
        }

        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

}
