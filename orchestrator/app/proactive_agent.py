"""
Proactive AI — event-driven suggestions for the Director orchestrator.

Watches project state and generates contextual suggestions without
waiting for explicit user requests.
"""

import asyncio
import json
import time
from collections.abc import Callable
from dataclasses import dataclass, field
from datetime import datetime, timezone
from typing import Any

from app.ai_memory import ProjectMemory
from app.monolith_client import MonolithClient


@dataclass
class ProactiveSuggestion:
    id: str
    project_id: str
    type: str  # add_to_timeline | create_execution | promote_artifact | probe_asset
    title: str
    description: str
    confidence: float  # 0.0–1.0
    context: dict[str, Any] = field(default_factory=dict)
    created_at: str = ""

    def __post_init__(self) -> None:
        if not self.created_at:
            self.created_at = datetime.now(timezone.utc).isoformat()


# Minimum intervals between suggestions of the same type
_COOLDOWN_SECONDS: dict[str, float] = {
    "add_to_timeline": 120,
    "create_execution": 60,
    "promote_artifact": 120,
    "probe_asset": 300,
}

# Max suggestions per project
_MAX_SUGGESTIONS_PER_PROJECT = 5


class ProactiveEngine:
    """
    Periodically scans project state and generates contextual suggestions.

    Not a full event listener — uses polling since the Monolith does not
    expose webhooks yet.  The ``GET /proactive/suggestions/<project_id>``
    endpoint triggers a scan on demand.
    """

    def __init__(
        self,
        monolith: MonolithClient,
        memory: ProjectMemory | None = None,
    ) -> None:
        self._monolith = monolith
        self._memory = memory
        self._suggestions: dict[str, list[ProactiveSuggestion]] = {}
        self._last_scan: dict[str, float] = {}
        self._cooldowns: dict[str, dict[str, float]] = {}

    async def scan(self, project_id: str, access_token: str | None) -> list[dict[str, Any]]:
        """
        Scan a project for actionable suggestions.
        Returns the current list of suggestions as dicts.
        """
        now = time.monotonic()

        # Rate limit: scan at most once every 30 seconds per project
        last = self._last_scan.get(project_id, 0)
        if now - last < 30:
            return self._to_dicts(self._suggestions.get(project_id, []))
        self._last_scan[project_id] = now

        fresh: list[ProactiveSuggestion] = []
        project = None

        try:
            project = await self._monolith.get_project(project_id, access_token)
        except Exception:
            return self._to_dicts(self._suggestions.get(project_id, []))

        if not project:
            return []

        project_data = project.get("project", project)
        pid = project_data.get("id", project_id)

        # Check for patches without executions
        fresh.extend(await self._check_patches(pid, access_token))

        # Check for recent assets
        fresh.extend(await self._check_assets(pid, access_token))

        # Deduplicate by type (keep highest confidence)
        merged: dict[str, ProactiveSuggestion] = {}
        existing = self._suggestions.get(project_id, [])
        for s in existing + fresh:
            if not self._is_on_cooldown(pid, s.type):
                key = f"{s.type}"
                if key not in merged or s.confidence > merged[key].confidence:
                    merged[key] = s
                    self._set_cooldown(pid, s.type)

        # Keep only top N
        suggestions = sorted(merged.values(), key=lambda s: s.confidence, reverse=True)
        self._suggestions[project_id] = suggestions[:_MAX_SUGGESTIONS_PER_PROJECT]

        return self._to_dicts(self._suggestions[project_id])

    # ------------------------------------------------------------------
    # Scan heuristics
    # ------------------------------------------------------------------

    async def _check_patches(
        self, project_id: str, access_token: str | None
    ) -> list[ProactiveSuggestion]:
        results: list[ProactiveSuggestion] = []
        try:
            patches_data = await self._monolith.list_patches(project_id, access_token)
        except Exception:
            return results

        patches = patches_data.get("patches", patches_data) if isinstance(patches_data, dict) else patches_data
        if not isinstance(patches, list):
            return results

        # Filter patches that have operations but no execution
        for patch in patches[-3:]:  # only the latest 3
            patch_id = patch.get("id", "")
            title = patch.get("title", "Untitled")
            operations = patch.get("operations", [])
            if isinstance(operations, list) and len(operations) > 0:
                # Check if there's an execution for this patch
                try:
                    executions_data = await self._monolith.list_executions(project_id, access_token)
                    executions = (
                        executions_data.get("executions", executions_data)
                        if isinstance(executions_data, dict) else executions_data
                    )
                    has_execution = any(
                        p.get("patchId") == patch_id or p.get("id") == patch_id
                        for p in (executions if isinstance(executions, list) else [])
                    )
                except Exception:
                    has_execution = False

                if not has_execution and len(operations) >= 2:
                    results.append(ProactiveSuggestion(
                        id=f"exec_{patch_id[:8]}",
                        project_id=project_id,
                        type="create_execution",
                        title="Render this patch?",
                        description=f"Patch '{title}' has {len(operations)} operations ready to render.",
                        confidence=0.7,
                        context={"patch_id": patch_id, "patch_title": title},
                    ))

        return results

    async def _check_assets(
        self, project_id: str, access_token: str | None
    ) -> list[ProactiveSuggestion]:
        results: list[ProactiveSuggestion] = []
        try:
            assets_data = await self._monolith.list_assets(project_id, access_token)
        except Exception:
            return results

        assets = (
            assets_data.get("assets", assets_data)
            if isinstance(assets_data, dict) else assets_data
        )
        if not isinstance(assets, list):
            return results

        # Check for recent unprobed assets
        unprobed = [
            a for a in assets
            if isinstance(a, dict)
            and a.get("mediaType") == "video"
            and a.get("probedDurationSeconds") is None
        ]
        if unprobed:
            results.append(ProactiveSuggestion(
                id=f"probe_{project_id[:8]}",
                project_id=project_id,
                type="probe_asset",
                title="Probe new assets?",
                description=f"{len(unprobed)} video asset(s) not yet probed. "
                            f"Probing detects duration, resolution, and codec info.",
                confidence=0.8,
                context={"asset_count": len(unprobed)},
            ))

        # Check for assets not on timeline
        with_timeline = [a for a in assets if isinstance(a, dict) and a.get("id")]
        if len(with_timeline) >= 2:
            results.append(ProactiveSuggestion(
                id=f"timeline_{project_id[:8]}",
                project_id=project_id,
                type="add_to_timeline",
                title="Build a timeline?",
                description=f"{len(with_timeline)} assets available. "
                            f"Add clips to a new patch to start editing.",
                confidence=0.5,
                context={"asset_count": len(with_timeline)},
            ))

        return results

    # ------------------------------------------------------------------
    # Cooldown helpers
    # ------------------------------------------------------------------

    def _is_on_cooldown(self, project_id: str, suggestion_type: str) -> bool:
        cooldown = _COOLDOWN_SECONDS.get(suggestion_type, 120)
        project_cd = self._cooldowns.setdefault(project_id, {})
        last = project_cd.get(suggestion_type, 0)
        return (time.monotonic() - last) < cooldown

    def _set_cooldown(self, project_id: str, suggestion_type: str) -> None:
        self._cooldowns.setdefault(project_id, {})[suggestion_type] = time.monotonic()

    @staticmethod
    def _to_dicts(suggestions: list[ProactiveSuggestion]) -> list[dict[str, Any]]:
        return [
            {
                "id": s.id,
                "projectId": s.project_id,
                "type": s.type,
                "title": s.title,
                "description": s.description,
                "confidence": s.confidence,
                "context": s.context,
                "createdAt": s.created_at,
            }
            for s in suggestions
        ]
