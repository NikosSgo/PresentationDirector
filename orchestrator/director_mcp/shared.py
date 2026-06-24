"""Shared helpers for Director MCP servers.

Each MCP server exposes a subset of Director Monolith capabilities as MCP tools.
They use a shared MonolithClient instance configured via environment variables.
"""

from app.config import Settings, get_settings
from app.monolith_client import MonolithClient  # noqa: F811


def create_monolith_client(settings: Settings | None = None) -> MonolithClient:
    """Create a MonolithClient configured from settings."""
    if settings is None:
        settings = get_settings()
    return MonolithClient(settings)
