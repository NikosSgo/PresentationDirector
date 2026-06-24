using StackExchange.Redis;

namespace LooselyCoupledMonolith.Common.Infrastructure.Redis;

public sealed class DirectorRedisConnection : IAsyncDisposable
{
    private readonly ConnectionMultiplexer _multiplexer;

    public DirectorRedisConnection(string connectionString)
    {
        _multiplexer = ConnectionMultiplexer.Connect(connectionString);
    }

    public IConnectionMultiplexer Multiplexer => _multiplexer;

    public IDatabase Database => _multiplexer.GetDatabase();

    public IServer Server => _multiplexer.GetServer(_multiplexer.GetEndPoints()[0]);

    public ValueTask DisposeAsync() => _multiplexer.DisposeAsync();
}

public static class DirectorRedisConnectionExtensions
{
    public static IServiceCollection AddDirectorRedis(
        this IServiceCollection services,
        string connectionString)
    {
        var connection = new DirectorRedisConnection(connectionString);
        services.AddSingleton(connection);
        services.AddSingleton(connection.Multiplexer);
        services.AddSingleton(connection.Database);

        return services;
    }
}
