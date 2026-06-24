"""
OpenTelemetry tracing for the AI orchestrator.

FastAPI requests are auto-instrumented, and httpx is instrumented so calls to the monolith
carry the W3C traceparent — the monolith (ASP.NET Core OTel) continues the same trace, which
then flows through Wolverine → workers → plugins. So a single chat/compose request yields one
end-to-end trace across every service.

Exporter target: OTEL_EXPORTER_OTLP_ENDPOINT (e.g. http://jaeger:4317, gRPC). No-op when unset.
"""
from __future__ import annotations

import os

from opentelemetry import trace
from opentelemetry.exporter.otlp.proto.grpc.trace_exporter import OTLPSpanExporter
from opentelemetry.sdk.resources import Resource
from opentelemetry.sdk.trace import TracerProvider
from opentelemetry.sdk.trace.export import BatchSpanProcessor


def setup_tracing(app, service_name: str = "ai-orchestrator") -> None:
    endpoint = os.environ.get("OTEL_EXPORTER_OTLP_ENDPOINT")
    provider = TracerProvider(resource=Resource.create({"service.name": service_name}))
    if endpoint:
        provider.add_span_processor(
            BatchSpanProcessor(OTLPSpanExporter(endpoint=endpoint, insecure=True)))
    trace.set_tracer_provider(provider)

    try:
        from opentelemetry.instrumentation.fastapi import FastAPIInstrumentor
        FastAPIInstrumentor.instrument_app(app)
    except Exception as exc:  # instrumentation is best-effort, never break startup
        print(f"[telemetry] FastAPI instrumentation skipped: {exc}")
    try:
        from opentelemetry.instrumentation.httpx import HTTPXClientInstrumentor
        HTTPXClientInstrumentor().instrument()
    except Exception as exc:
        print(f"[telemetry] httpx instrumentation skipped: {exc}")
