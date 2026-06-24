using LooselyCoupledMonolith.Common.Application.Messaging;
using LooselyCoupledMonolith.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence.Migrations;

public sealed class DirectorProjectsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<DirectorProjectsDbContext>
{
    public DirectorProjectsDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(ResolveProjectDirectory())
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile(
                $"appsettings.{Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development"}.json",
                optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("Director");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'Director' is not configured.");
        }

        var options = new DbContextOptionsBuilder<DirectorProjectsDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new DirectorProjectsDbContext(
            options,
            new DesignTimeDomainEventDispatcher());
    }

    private static string ResolveProjectDirectory()
    {
        var currentDirectory = Directory.GetCurrentDirectory();
        if (File.Exists(Path.Combine(currentDirectory, "appsettings.json")))
        {
            return currentDirectory;
        }

        var projectDirectory = Path.Combine(currentDirectory, "LooselyCoupledMonolith");
        if (File.Exists(Path.Combine(projectDirectory, "appsettings.json")))
        {
            return projectDirectory;
        }

        throw new DirectoryNotFoundException("Could not locate LooselyCoupledMonolith project directory.");
    }

    private sealed class DesignTimeDomainEventDispatcher : IDomainEventDispatcher
    {
        public Task DispatchAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken ct) =>
            Task.CompletedTask;
    }
}
