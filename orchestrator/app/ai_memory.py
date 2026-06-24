"""
Per-project persistent AI context storage for Director AI orchestrator.

Stores interaction history, user preferences, and session state
as JSON files on disk. No external dependencies.
"""

import json
import shutil
import tempfile
from collections.abc import Sequence
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, TypedDict


class ToolCallRecord(TypedDict):
    tool: str
    status: str  # success | failed | approved | rejected
    duration_ms: float
    requires_approval: bool


class OutcomeRecord(TypedDict):
    action_id: str
    decision: str  # approved | rejected | cancelled
    comment: str | None


class InteractionRecord(TypedDict):
    request_id: str
    project_id: str
    prompt: str
    answer: str
    model: str
    tool_calls: list[ToolCallRecord]
    outcomes: list[OutcomeRecord]
    timestamp: str
    duration_ms: float
    estimated_cost: float | None


class PreferenceRecord(TypedDict):
    key: str
    value: Any
    learned_at: str
    confidence: float  # 0.0–1.0


_DEFAULT_STORAGE = "ai_memory"
_MAX_INTERACTIONS = 500
_MAX_CONTEXT_TOKENS = 8000


class ProjectMemory:
    """
    Persistent context storage per project.

    Data layout on disk::

        ai_memory/{project_id}/
            interactions.json   # list[InteractionRecord]
            preferences.json    # dict[str, PreferenceRecord]
            session.json        # current session state (temporary)

    All I/O is synchronous — operations are fast (small JSON files).
    """

    def __init__(self, storage_dir: str | None = None) -> None:
        self._storage_dir = Path(storage_dir or _DEFAULT_STORAGE)
        self._storage_dir.mkdir(parents=True, exist_ok=True)

    # ------------------------------------------------------------------
    # Public API
    # ------------------------------------------------------------------

    def get_context(
        self, project_id: str, max_interactions: int = 20
    ) -> list[dict[str, Any]]:
        """
        Return recent interactions formatted for injection into LLM context.

        Each entry has the shape:
            {"role": "user" | "assistant", "content": "...",
             "tool_calls": [...], "outcomes": [...]}

        The list is truncated to *max_interactions* and capped at roughly
        ``_MAX_CONTEXT_TOKENS`` tokens (4 chars ≈ 1 token heuristic).
        """
        records: list[InteractionRecord] = self._load_json(
            self._project_path(project_id) / "interactions.json",
            default=[],
        )
        selected = records[-max_interactions:]
        context: list[dict[str, Any]] = []
        char_budget = _MAX_CONTEXT_TOKENS * 4

        for rec in selected:
            entry: dict[str, Any] = {
                "role": "user",
                "content": rec.get("prompt", ""),
            }
            entries = [entry]
            if rec.get("tool_calls"):
                entries.append({
                    "role": "assistant",
                    "content": rec.get("answer", ""),
                    "tool_calls": rec["tool_calls"],
                })
            if rec.get("outcomes"):
                entries[-1]["outcomes"] = rec["outcomes"]

            for e in entries:
                json_len = len(json.dumps(e, default=str))
                if char_budget - json_len < 0:
                    return context
                char_budget -= json_len
                context.append(e)

        return context

    def record_interaction(
        self, project_id: str, interaction: InteractionRecord
    ) -> None:
        path = self._project_path(project_id)
        path.mkdir(parents=True, exist_ok=True)
        records: list[InteractionRecord] = self._load_json(
            path / "interactions.json", default=[]
        )
        records.append(interaction)
        self._save_json(path / "interactions.json", records)
        self._prune_history(project_id)

    def record_outcome(
        self,
        project_id: str,
        request_id: str,
        action_id: str,
        decision: str,
        comment: str | None = None,
    ) -> None:
        path = self._project_path(project_id)
        records: list[InteractionRecord] = self._load_json(
            path / "interactions.json", default=[]
        )
        for rec in reversed(records):
            if rec["request_id"] == request_id:
                outcomes: list[OutcomeRecord] = rec.setdefault("outcomes", [])
                outcomes.append({
                    "action_id": action_id,
                    "decision": decision,
                    "comment": comment,
                })
                break
        self._save_json(path / "interactions.json", records)

    def get_preference(
        self, project_id: str, key: str
    ) -> PreferenceRecord | None:
        prefs: dict[str, PreferenceRecord] = self._load_json(
            self._project_path(project_id) / "preferences.json",
            default={},
        )
        return prefs.get(key)

    def learn_preference(
        self,
        project_id: str,
        key: str,
        value: Any,
        confidence: float = 0.5,
    ) -> None:
        path = self._project_path(project_id)
        path.mkdir(parents=True, exist_ok=True)
        prefs: dict[str, PreferenceRecord] = self._load_json(
            path / "preferences.json", default={}
        )
        prefs[key] = PreferenceRecord(
            key=key,
            value=value,
            learned_at=datetime.now(timezone.utc).isoformat(),
            confidence=confidence,
        )
        self._save_json(path / "preferences.json", prefs)

    def get_summary(self, project_id: str) -> dict[str, Any]:
        """Aggregate summary of a project's AI interaction history."""
        records: list[InteractionRecord] = self._load_json(
            self._project_path(project_id) / "interactions.json",
            default=[],
        )
        prefs: dict[str, PreferenceRecord] = self._load_json(
            self._project_path(project_id) / "preferences.json",
            default={},
        )
        total = len(records)
        tool_counts: dict[str, int] = {}
        rejections: dict[str, int] = {}
        for rec in records:
            for tc in rec.get("tool_calls", []):
                tool_counts[tc["tool"]] = tool_counts.get(tc["tool"], 0) + 1
            for oc in rec.get("outcomes", []):
                if oc["decision"] == "rejected":
                    rejections[oc["action_id"]] = (
                        rejections.get(oc["action_id"], 0) + 1
                    )
        return {
            "project_id": project_id,
            "total_interactions": total,
            "tool_usage": tool_counts,
            "rejected_action_count": len(rejections),
            "learned_preferences": {
                k: {"value": v["value"], "confidence": v["confidence"]}
                for k, v in prefs.items()
            },
        }

    def clear(self, project_id: str) -> None:
        """Delete all stored data for a project."""
        path = self._project_path(project_id)
        if path.exists():
            shutil.rmtree(path)

    # ------------------------------------------------------------------
    # Internal helpers
    # ------------------------------------------------------------------

    def _project_path(self, project_id: str) -> Path:
        return self._storage_dir / project_id

    def _load_json(
        self, path: Path, default: Any = None
    ) -> Any:
        if not path.exists():
            return default
        try:
            return json.loads(path.read_text(encoding="utf-8"))
        except (json.JSONDecodeError, OSError):
            return default

    def _save_json(self, path: Path, data: Any) -> None:
        path.parent.mkdir(parents=True, exist_ok=True)
        tmp = path.with_suffix(".tmp")
        tmp.write_text(
            json.dumps(data, ensure_ascii=False, indent=2, default=str),
            encoding="utf-8",
        )
        tmp.rename(path)

    def _prune_history(
        self, project_id: str, max_size: int = _MAX_INTERACTIONS
    ) -> None:
        path = self._project_path(project_id) / "interactions.json"
        if not path.exists():
            return
        try:
            records: list[InteractionRecord] = json.loads(
                path.read_text(encoding="utf-8")
            )
        except (json.JSONDecodeError, OSError):
            return
        if len(records) > max_size:
            self._save_json(path, records[-max_size:])

    def _learn_from_outcomes(self, project_id: str) -> None:
        """
        Analyse recent approval/rejection outcomes to infer preferences.

        Simple heuristic: if a tool was rejected >2 more times than it was
        approved, record a preference to avoid that tool.
        """
        records: list[InteractionRecord] = self._load_json(
            self._project_path(project_id) / "interactions.json",
            default=[],
        )
        tool_decisions: dict[str, list[str]] = {}
        for rec in records:
            for tc in rec.get("tool_calls", []):
                tool_decisions.setdefault(tc["tool"], [])
            for oc in rec.get("outcomes", []):
                for tc in rec.get("tool_calls", []):
                    tool_decisions.setdefault(tc["tool"], [])
                    if oc["action_id"]:
                        tool_decisions[tc["tool"]].append(
                            oc["decision"]
                        )

        for tool, decisions in tool_decisions.items():
            reject_count = decisions.count("rejected")
            approve_count = decisions.count("approved")
            total = reject_count + approve_count
            if total < 3:
                continue
            if reject_count > approve_count + 2:
                self.learn_preference(
                    project_id,
                    f"avoid_tool:{tool}",
                    True,
                    confidence=min(reject_count / total, 0.95),
                )
