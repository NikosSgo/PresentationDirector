using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Persistence.Migrations;

public sealed class DirectorAiDbContextDesignTimeFactory : IDesignTimeDbContextFactory<DirectorAiDbContext>
{
    public DirectorAiDbContext CreateDbContext(string[] args)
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

        var options = new DbContextOptionsBuilder<DirectorAiDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "director_ai"))
            .Options;

        return new DirectorAiDbContext(options);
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
}
