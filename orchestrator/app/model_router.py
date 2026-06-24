"""
Multi-model routing for Director AI orchestrator.

Selects the appropriate LLM model based on prompt complexity:
- FAST_MODEL for simple queries (status, summary, listing)
- SMART_MODEL for complex editing decisions
- VISION_MODEL (reserved) for frame analysis
"""

from typing import Any

# Mutation tools that require the smart model
_MUTATION_TOOLS = frozenset({
    "create_patch",
    "add_patch_operation",
    "remove_last_patch_operation",
    "submit_patch",
    "add_clip_to_timeline",
    "trim_clip",
    "add_transition",
    "add_keyframe",
    "create_execution",
    "retry_execution",
    "run_ready_execution_nodes",
})

# Keywords that suggest a simple informational query
_SIMPLE_KEYWORDS = frozenset({
    "status",
    "summary",
    "what",
    "how many",
    "list",
    "show",
    "who",
    "when",
    "where",
    "count",
    "help",
    "explain",
    "describe",
})

# Keywords that suggest a complex editing/mutation task
_COMPLEX_KEYWORDS = frozenset({
    "create",
    "add",
    "trim",
    "edit",
    "patch",
    "operation",
    "suggest",
    "analyze",
    "detect",
    "transcribe",
    "color",
    "render",
    "export",
    "split",
    "move",
    "delete",
    "remove",
    "change",
    "update",
    "modify",
    "configure",
    "apply",
})

# Vision / frame analysis keywords (reserved)
_VISION_KEYWORDS = frozenset({
    "frame",
    "scene",
    "vision",
    "image",
    "picture",
    "screenshot",
})


class ModelRouter:
    """
    Routes AI requests to the appropriate model based on complexity.

    Usage:
        router = ModelRouter()
        model = router.select(prompt, recent_tool_calls=["get_project"])
    """

    FAST_MODEL: str = "openai/gpt-4.1-mini"
    SMART_MODEL: str = "openai/gpt-4.1"
    VISION_MODEL: str | None = None

    def __init__(
        self,
        fast_model: str | None = None,
        smart_model: str | None = None,
        vision_model: str | None = None,
    ) -> None:
        if fast_model is not None:
            self.FAST_MODEL = fast_model
        if smart_model is not None:
            self.SMART_MODEL = smart_model
        if vision_model is not None:
            self.VISION_MODEL = vision_model

    def select(
        self,
        prompt: str,
        recent_tool_calls: list[str] | None = None,
    ) -> str:
        """
        Select the appropriate model based on prompt content and context.

        Args:
            prompt: The user's request text.
            recent_tool_calls: Tool calls from the previous LLM round.
                               If any are mutations, route to SMART_MODEL.

        Returns:
            Model identifier string (e.g. "openai/gpt-4.1-mini").
        """
        # If there were recent mutation tool calls, the conversation
        # requires planning context — use smart model.
        if recent_tool_calls:
            for tool in recent_tool_calls:
                if tool in _MUTATION_TOOLS:
                    return self.SMART_MODEL

        # Simple informational queries → fast/cheap model
        if self._is_simple_query(prompt):
            return self.FAST_MODEL

        # Check for vision/frame analysis requests (reserved)
        if self.VISION_MODEL and self._has_vision_context(prompt):
            return self.VISION_MODEL

        # Complex editing or planning keywords → smart model
        if self._needs_planning(prompt):
            return self.SMART_MODEL

        # Default: fast model for simple queries
        return self.FAST_MODEL

    def _is_simple_query(self, prompt: str) -> bool:
        """Check if the prompt is a simple informational query."""
        cleaned = prompt.lower().strip()
        for kw in _SIMPLE_KEYWORDS:
            if cleaned.startswith(kw) or f" {kw} " in f" {cleaned} ":
                return True
        return False

    def _needs_planning(self, prompt: str) -> bool:
        """Check if the prompt requires complex planning or editing."""
        cleaned = prompt.lower().strip()
        for kw in _COMPLEX_KEYWORDS:
            if kw in cleaned:
                return True
        # If it contains a project/asset/patch ID, it's likely contextual
        if len(cleaned) > 100:
            return True
        return False

    def _has_vision_context(self, prompt: str) -> bool:
        """Check if the prompt references visual/frame analysis."""
        cleaned = prompt.lower().strip()
        for kw in _VISION_KEYWORDS:
            if kw in cleaned:
                return True
        return False
