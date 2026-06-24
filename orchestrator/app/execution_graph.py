"""
Tool Execution Graph — DAG-based parallel tool execution for Director AI.

Analyses LLM tool calls, determines read/write dependencies, and executes
independent tools in parallel for maximum throughput.
"""

import asyncio
import json
import time
from collections import defaultdict
from typing import Any

from app.tools import DirectorToolExecutor


class ExecutionNode:
    """A single tool call within the execution graph."""

    __slots__ = (
        "node_id", "tool", "arguments", "depends_on",
        "status", "result", "error", "duration_ms",
    )

    node_id: str
    tool: str
    arguments: dict[str, Any]
    depends_on: list[str]
    status: str  # pending | running | success | failed | skipped
    result: Any
    error: str | None
    duration_ms: float

    def __init__(self, node_id: str, tool: str, arguments: dict[str, Any],
                 depends_on: list[str] | None = None) -> None:
        self.node_id = node_id
        self.tool = tool
        self.arguments = arguments
        self.depends_on = depends_on or []
        self.status = "pending"
        self.result = None
        self.error = None
        self.duration_ms = 0.0


# Tools that mutate state — must run sequentially after prior mutations
_MUTATION_TOOLS = frozenset({
    "create_patch", "add_patch_operation", "remove_last_patch_operation",
    "submit_patch", "add_clip_to_timeline", "trim_clip", "add_transition",
    "add_keyframe", "create_execution", "retry_execution",
    "run_ready_execution_nodes",
})

# Tools that read project state — safe to parallelise
_READ_TOOLS = frozenset({
    "get_project", "get_patch", "list_patches", "list_assets",
    "search_assets", "get_project_state", "list_executions",
    "get_execution", "list_plugin_operations", "get_plugin_details",
    "describe_asset",
})


class ExecutionGraph:
    """
    Builds and executes a DAG of tool calls.

    Usage::

        graph = ExecutionGraph()
        nodes = graph.build(tool_calls)
        results = await graph.execute(nodes, tool_executor, access_token)
        # nodes now have .status, .result, .duration_ms populated
    """

    # ------------------------------------------------------------------
    # Build phase
    # ------------------------------------------------------------------

    def build(self, tool_calls: list[dict[str, Any]]) -> list[ExecutionNode]:
        """
        Convert raw tool calls from the LLM into an execution DAG.

        Simple dependency heuristic:
        - All read tools are independent (can run in parallel).
        - Mutation tools depend on the *previous* mutation tool (sequential order).
        - Any tool whose arguments reference a prior tool's output ID is made
          dependent on that prior tool.
        """
        nodes: list[ExecutionNode] = []
        last_mutation_id: str | None = None
        prior_outputs: set[str] = set()

        for i, call in enumerate(tool_calls):
            node_id = f"n_{i}"
            tool = call.get("name", "unknown")
            arguments = call.get("arguments", {})
            if isinstance(arguments, str):
                arguments = json.loads(arguments)
            deps: list[str] = []

            # Mutations depend on prior mutation (sequential)
            if tool in _MUTATION_TOOLS and last_mutation_id is not None:
                deps.append(last_mutation_id)

            # Check if arguments reference prior tool outputs
            arg_str = str(arguments).lower()
            for prior_id in prior_outputs:
                if prior_id.lower() in arg_str:
                    deps.append(prior_id)

            node = ExecutionNode(node_id, tool, arguments, deps)
            nodes.append(node)

            if tool in _MUTATION_TOOLS:
                last_mutation_id = node_id

        return nodes

    # ------------------------------------------------------------------
    # Execute phase
    # ------------------------------------------------------------------

    async def execute(
        self,
        nodes: list[ExecutionNode],
        tool_executor: DirectorToolExecutor,
        access_token: str | None,
        max_retries: int = 3,
    ) -> list[ExecutionNode]:
        """
        Execute the DAG: independent nodes in parallel via ``asyncio.gather``,
        dependent nodes after their parents complete.

        Read tools are retried up to *max_retries* on failure.
        Mutation tools fail fast (no retry).
        """
        remaining = {n.node_id: n for n in nodes}
        completed: set[str] = set()

        while remaining:
            # Find nodes whose dependencies are all satisfied
            ready = [
                n for n in remaining.values()
                if all(dep in completed for dep in n.depends_on)
            ]
            if not ready:
                # Circular dependency or unresolvable — skip stuck nodes
                for n in remaining.values():
                    n.status = "skipped"
                    n.error = "Circular or unresolvable dependency"
                break

            # Execute ready nodes in parallel
            await self._execute_batch(ready, tool_executor, access_token, max_retries)

            for n in ready:
                if n.status == "success":
                    completed.add(n.node_id)
                else:
                    # Failed mutation → skip all dependants
                    if n.tool in _MUTATION_TOOLS:
                        self._skip_dependants(n.node_id, remaining)
                remaining.pop(n.node_id, None)

        return nodes

    async def _execute_batch(
        self,
        nodes: list[ExecutionNode],
        tool_executor: DirectorToolExecutor,
        access_token: str | None,
        max_retries: int,
    ) -> None:
        """Run a batch of independent nodes concurrently."""
        async def run_node(node: ExecutionNode) -> None:
            node.status = "running"
            started = time.monotonic()
            last_error: str | None = None

            for attempt in range(max_retries if node.tool in _READ_TOOLS else 1):
                if attempt > 0:
                    await asyncio.sleep(0.2 * attempt)  # progressive backoff
                try:
                    result = await tool_executor.execute(node.tool, node.arguments, access_token)
                    node.result = result
                    node.status = "success"
                    node.duration_ms = (time.monotonic() - started) * 1000
                    return
                except Exception as exc:
                    last_error = str(exc)

            node.error = last_error
            node.status = "failed"
            node.duration_ms = (time.monotonic() - started) * 1000

        await asyncio.gather(*[run_node(n) for n in nodes])

    def _skip_dependants(self, failed_id: str, remaining: dict[str, ExecutionNode]) -> None:
        """Mark all nodes that depend on *failed_id* as skipped."""
        for n in remaining.values():
            if failed_id in n.depends_on and n.status == "pending":
                n.status = "skipped"
                n.error = f"Dependency {failed_id} failed"



