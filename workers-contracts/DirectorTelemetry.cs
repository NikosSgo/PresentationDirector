using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace DirectorWorkers.Contracts;

/// <summary>
/// Shared OpenTelemetry tracing setup for the Director services (monolith + workers).
///
/// One trace spans an entire execution: the inbound HTTP call (run-ready / submit) →
/// Wolverine "send" span → RabbitMQ → Wolverine "receive" span in the worker →
/// our custom node/ffmpeg spans. Wolverine emits the "Wolverine" ActivitySource and
/// propagates W3C trace context through message headers automatically, so the trace
/// stays continuous across the queue.
///
/// Exporter target is read from the standard OTEL_EXPORTER_OTLP_ENDPOINT env var
/// (e.g. http://jaeger:4317). When unset, OTLP defaults to localhost:4317.
/// </summary>
public static class DirectorTelemetry
{
    /// <summary>Custom spans we emit ourselves (dispatch, node processing, ffmpeg render).</summary>
    public static readonly ActivitySource Source = new("Director.Execution");

    public static IServiceCollection AddDirectorTelemetry(
        this IServiceCollection services,
        string serviceName,
        Action<TracerProviderBuilder>? configure = null)
    {
        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource("Wolverine")     // Wolverine send/receive spans (cross-queue)
                    .AddSource(Source.Name)     // our dispatch/ffmpeg spans
                    .AddHttpClientInstrumentation();
                configure?.Invoke(tracing);     // app-specific (e.g. ASP.NET Core for the monolith)
                tracing.AddOtlpExporter();       // endpoint from OTEL_EXPORTER_OTLP_ENDPOINT
            });

        return services;
    }
}
