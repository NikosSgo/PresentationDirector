from dataclasses import dataclass, asdict
from datetime import datetime, timezone
from pathlib import Path
import json


@dataclass
class AiRequestMetrics:
    request_id: str
    project_id: str
    model: str
    prompt_tokens: int | None = None
    completion_tokens: int | None = None
    duration_ms: float | None = None
    tool_calls_count: int = 0
    tool_success_count: int = 0
    tool_fail_count: int = 0
    estimated_cost: float | None = None
    approval_requested: bool = False
    approval_granted: bool | None = None
    error: str | None = None
    timestamp: str = ""

    def __post_init__(self):
        if not self.timestamp:
            self.timestamp = datetime.now(timezone.utc).isoformat()

    def model_dump(self) -> dict:
        return asdict(self)


@dataclass
class ToolMetrics:
    tool: str
    call_count: int = 0
    success_count: int = 0
    fail_count: int = 0
    total_duration_ms: float = 0.0
    estimated_cost: float = 0.0


class AiMetricsTracker:
    """
    Tracks AI request metrics in memory + persists to JSONL file.
    Provides latest N requests for debugging and dashboard.
    """

    def __init__(self, log_dir: str = "logs", max_in_memory: int = 500):
        self._log_dir = Path(log_dir)
        self._log_dir.mkdir(parents=True, exist_ok=True)
        self._recent_requests: list[AiRequestMetrics] = []
        self._max_in_memory = max_in_memory

    def record_request(self, metrics: AiRequestMetrics) -> None:
        self._recent_requests.append(metrics)
        if len(self._recent_requests) > self._max_in_memory:
            self._recent_requests.pop(0)
        self._write_to_log(metrics)

    def get_latest(self, n: int = 10) -> list[dict]:
        return [m.model_dump() for m in self._recent_requests[-n:]]

    def get_summary(self) -> dict:
        """
        Returns aggregate stats:
        - total_requests
        - total_cost
        - avg_duration_ms
        - success_rate
        - tool_usage: dict[str, ToolMetrics]
        - model_usage: dict[str, int]
        """
        total = len(self._recent_requests)
        if total == 0:
            return {
                "total_requests": 0,
                "total_cost": 0.0,
                "avg_duration_ms": 0.0,
                "success_rate": 0.0,
                "tool_usage": {},
                "model_usage": {},
            }

        total_cost = 0.0
        total_duration = 0.0
        success_count = 0
        tool_usage: dict[str, ToolMetrics] = {}
        model_usage: dict[str, int] = {}

        for m in self._recent_requests:
            if m.estimated_cost is not None:
                total_cost += m.estimated_cost
            if m.duration_ms is not None:
                total_duration += m.duration_ms
            if m.error is None:
                success_count += 1

            m_key = m.model
            model_usage[m_key] = model_usage.get(m_key, 0) + 1

            if m.tool_calls_count > 0:
                tool_label = "unknown"
                if tool_label not in tool_usage:
                    tool_usage[tool_label] = ToolMetrics(tool=tool_label)
                tm = tool_usage[tool_label]
                tm.call_count += m.tool_calls_count
                tm.success_count += m.tool_success_count
                tm.fail_count += m.tool_fail_count
                if m.estimated_cost is not None:
                    tm.estimated_cost += m.estimated_cost
                if m.duration_ms is not None:
                    tm.total_duration_ms += m.duration_ms

        return {
            "total_requests": total,
            "total_cost": round(total_cost, 6),
            "avg_duration_ms": round(total_duration / total, 2) if total > 0 else 0.0,
            "success_rate": round(success_count / total, 4) if total > 0 else 0.0,
            "tool_usage": {k: asdict(v) for k, v in tool_usage.items()},
            "model_usage": model_usage,
        }

    def _write_to_log(self, metrics: AiRequestMetrics) -> None:
        today = datetime.now(timezone.utc).strftime("%Y-%m-%d")
        log_path = self._log_dir / f"ai_metrics_{today}.jsonl"
        with open(log_path, "a") as f:
            f.write(json.dumps(metrics.model_dump(), default=str) + "\n")

    @staticmethod
    def estimate_cost(model: str, prompt_tokens: int, completion_tokens: int) -> float:
        pricing = {
            "openai/gpt-4.1-mini": {"prompt": 0.15 / 1e6, "completion": 0.60 / 1e6},
            "openai/gpt-4.1": {"prompt": 2.0 / 1e6, "completion": 8.0 / 1e6},
            "openai/gpt-4.1-nano": {"prompt": 0.10 / 1e6, "completion": 0.40 / 1e6},
        }
        model_key = model if model in pricing else "openai/gpt-4.1-mini"
        p = pricing[model_key]
        return prompt_tokens * p["prompt"] + completion_tokens * p["completion"]