using LooselyCoupledMonolith.Common.Application.Messaging;
using LooselyCoupledMonolith.Common.Infrastructure.DomainEvents;
using Microsoft.Extensions.Configuration;
using Wolverine;
using Wolverine.RabbitMQ;

namespace LooselyCoupledMonolith.Common.Infrastructure.Messaging;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationMessaging(
        this IServiceCollection services,
        IConfiguration configuration,
        string serviceName,
        Action<WolverineOptions>? configure = null)
    {
        var rabbitMqConnectionString = configuration.GetConnectionString("RabbitMq");

        services.AddWolverine(options =>
        {
            options.ServiceName = serviceName;

            if (!string.IsNullOrWhiteSpace(rabbitMqConnectionString))
            {
                options.UseRabbitMq(rabbitMqConnectionString).AutoProvision();
            }

            configure?.Invoke(options);
        });

        services.AddScoped<IMessagePublisher, WolverineMessagePublisher>();
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<IDomainEventSourceTracker, DomainEventSourceTracker>();

        return services;
    }
}
