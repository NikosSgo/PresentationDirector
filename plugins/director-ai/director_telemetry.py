"""
Shared OpenTelemetry tracing + structured logging for the Director Python services.

Infra pattern (uniform across every Python plugin/service — copy this file in, since plugins
build from isolated Docker contexts):

    from director_telemetry import init_tracing, init_logging, span_for_message
    TRACER = init_tracing("<service>")
    LOG = init_logging("<service>")
    ...
    with span_for_message(TRACER, message.headers, op_type, node_id, PLUGIN_KEY):
        LOG.info("op=%s start", op_type)   # log lines carry trace_id automatically
        ...

Wolverine (the .NET sender) injects the parent Activity's W3C id in the `parent-id` header
(it does NOT use a W3C `traceparent` header), so spans here join the monolith's end-to-end
trace. Logs are emitted with `trace_id=`/`span_id=` pulled from the active span, so logs and
traces correlate (grep a trace id across services / look it up in Jaeger).

Exporter target: OTEL_EXPORTER_OTLP_ENDPOINT (e.g. http://jaeger:4317, gRPC). No-op when unset.
"""
from __future__ import annotations

import logging
import os
from contextlib import contextmanager
from typing import Any

from opentelemetry import trace
from opentelemetry.context import Context
from opentelemetry.exporter.otlp.proto.grpc.trace_exporter import OTLPSpanExporter
from opentelemetry.sdk.resources import Resource
from opentelemetry.sdk.trace import TracerProvider
from opentelemetry.sdk.trace.export import BatchSpanProcessor
from opentelemetry.trace.propagation.tracecontext import TraceContextTextMapPropagator

_propagator = TraceContextTextMapPropagator()


def init_tracing(service_name: str) -> trace.Tracer:
    """Configure the global tracer provider with an OTLP exporter. Call once at startup."""
    endpoint = os.environ.get("OTEL_EXPORTER_OTLP_ENDPOINT")
    provider = TracerProvider(resource=Resource.create({"service.name": service_name}))
    if endpoint:
        provider.add_span_processor(
            BatchSpanProcessor(OTLPSpanExporter(endpoint=endpoint, insecure=True)))
    trace.set_tracer_provider(provider)
    return trace.get_tracer(service_name)


class _TraceContextFilter(logging.Filter):
    """Injects the active span's trace_id/span_id into every log record for correlation."""

    def filter(self, record: logging.LogRecord) -> bool:
        ctx = trace.get_current_span().get_span_context()
        if ctx.is_valid:
            record.trace_id = format(ctx.trace_id, "032x")
            record.span_id = format(ctx.span_id, "016x")
        else:
            record.trace_id = "-"
            record.span_id = "-"
        return True


def init_logging(service_name: str, level: int = logging.INFO) -> logging.Logger:
    """Structured logging with trace correlation: every line carries trace_id/span_id."""
    handler = logging.StreamHandler()
    handler.addFilter(_TraceContextFilter())
    handler.setFormatter(logging.Formatter(
        f"%(asctime)s level=%(levelname)s service={service_name} "
        "trace_id=%(trace_id)s span_id=%(span_id)s %(message)s"))
    root = logging.getLogger()
    root.handlers = [handler]
    root.setLevel(level)
    return logging.getLogger(service_name)


def context_from_headers(headers: dict[str, Any] | None) -> Context | None:
    """Extract the parent trace context from RabbitMQ message headers so our span continues
    the upstream trace. Wolverine puts the parent W3C id in `parent-id` (no `traceparent`)."""
    if not headers:
        return None

    def _get(key: str) -> str | None:
        val = headers.get(key)
        if val is None:
            return None
        return val.decode() if isinstance(val, (bytes, bytearray)) else str(val)

    carrier: dict[str, str] = {}
    traceparent = _get("traceparent") or _get("parent-id")
    if traceparent:
        carrier["traceparent"] = traceparent
    tracestate = _get("tracestate")
    if tracestate:
        carrier["tracestate"] = tracestate
    if not carrier:
        return None
    return _propagator.extract(carrier)


@contextmanager
def span_for_message(tracer: trace.Tracer | None, headers: dict[str, Any] | None,
                     op_type: str, node_id: str | None, plugin_key: str = ""):
    """Open a span for a plugin operation as a child of the upstream monolith trace
    (parent extracted from message headers). No-op when tracing is disabled."""
    if tracer is None:
        yield None
        return
    ctx = context_from_headers(headers)
    with tracer.start_as_current_span(f"plugin {op_type}", context=ctx) as span:
        span.set_attribute("operation.type", op_type)
        if plugin_key:
            span.set_attribute("plugin.key", plugin_key)
        if node_id:
            span.set_attribute("execution.node_id", node_id)
        yield span
