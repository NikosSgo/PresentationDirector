using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence;

public sealed class DirectorRegistryDbContext(
    DbContextOptions<DirectorRegistryDbContext> options
) : DbContext(options)
{
    public DbSet<DirectorOperationDefinitionEntity> OperationDefinitions { get; set; } = null!;
    public DbSet<DirectorPluginDefinitionEntity> PluginDefinitions { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("director_registry");

        builder.Entity<DirectorOperationDefinitionEntity>(operation =>
        {
            operation.HasKey(entity => entity.Id);
            operation.Property(entity => entity.Id).ValueGeneratedNever();
            operation.Property(entity => entity.OperationType).HasMaxLength(256).IsRequired();
            operation.Property(entity => entity.Version).IsRequired();
            operation.Property(entity => entity.PluginKey).HasMaxLength(256);
            operation.Property(entity => entity.WorkerCapability).HasMaxLength(256).IsRequired();
            operation.Property(entity => entity.Description).HasMaxLength(2000);
            operation.Property(entity => entity.InputSchemaJson);
            operation.Property(entity => entity.OutputSchemaJson);
            operation.HasIndex(entity => new { entity.OperationType, entity.Version, entity.PluginKey }).IsUnique();
        });

        builder.Entity<DirectorPluginDefinitionEntity>(plugin =>
        {
            plugin.HasKey(entity => entity.PluginKey);
            plugin.Property(entity => entity.PluginKey).HasMaxLength(256).IsRequired();
            plugin.Property(entity => entity.Description).HasMaxLength(2000);
            plugin.Property(entity => entity.EndpointUrl).HasMaxLength(2000);
            plugin.Property(entity => entity.Status).HasMaxLength(64).IsRequired().HasDefaultValue("active");
            plugin.Property(entity => entity.LastHeartbeatAt);
        });
    }
}
