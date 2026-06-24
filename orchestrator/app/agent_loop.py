"""
Agent Loop — the core orchestration loop for the Director AI.

Coordinates LLM calls, tool execution, approval gates, memory,
and observability.  Yields SSE events for the streaming endpoint.
"""

import asyncio
import json
import time
import uuid
from collections.abc import AsyncGenerator
from datetime import datetime, timezone
from typing import Any

from app.ai_memory import InteractionRecord, ProjectMemory, ToolCallRecord
from app.config import Settings
from app.model_router import ModelRouter
from app.models import (
    DirectorAiAction,
    DirectorRespondRequest,
    DirectorToolResult,
)
from app.observability import AiMetricsTracker, AiRequestMetrics
from app.openai_runtime import OpenAIRuntime
from app.tools import DIRECTOR_INSTRUCTIONS, DIRECTOR_TOOL_DEFINITIONS, DirectorToolExecutor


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

# Render/execution-triggering tools — these kick off the actual (expensive) render. In
# "stepwise" mode they are gated so the user can review the composed timeline before rendering.
# Composition tools (add_patch_operation, keyframes, …) are NOT gated: they just build the
# patch, which is immediately visible/editable on the timeline (the plan IS the timeline).
_RENDER_TOOLS = frozenset({
    "submit_patch",
    "create_execution",
    "retry_execution",
    "run_ready_execution_nodes",
})


class ApprovalRequest:
    """Represents a pending user approval for a mutation tool call."""

    __slots__ = ("action_id", "event", "decision", "comment")
    action_id: str
    event: asyncio.Event
    decision: str | None  # "approved" | "rejected"
    comment: str | None

    def __init__(self, action_id: str) -> None:
        self.action_id = action_id
        self.event = asyncio.Event()
        self.decision = None
        self.comment = None


# In-memory registry of pending approvals, keyed by action_id.
# The SSE stream holds the event; POST /director/approval resolves it.
_pending_approvals: dict[str, ApprovalRequest] = {}


def resolve_approval(action_id: str, decision: str, comment: str | None = None) -> bool:
    """Resolve a pending approval.  Called from the HTTP endpoint."""
    req = _pending_approvals.get(action_id)
    if req is None:
        return False
    req.decision = decision
    req.comment = comment
    req.event.set()
    return True


def _requires_approval(tool: str, mode: str = "stepwise") -> bool:
    # oneshot: nothing is gated (build + render automatically).
    # stepwise: only render-triggering tools are gated (review the timeline before rendering);
    #           composition ops apply automatically and show up on the timeline.
    if mode == "oneshot":
        return False
    return tool in _RENDER_TOOLS


def _map_action_type(tool: str) -> str:
    if tool in _MUTATION_TOOLS:
        return "mutate"
    if tool in ("list_plugin_operations", "get_plugin_details",
                 "describe_asset", "analyze_frame"):
        return "observe"
    if tool in ("auto_color", "detect_scenes", "transcribe_media"):
        return "propose"
    return "read"


def _summarize_tool_result(tool_name: str, result: Any) -> str:
    if isinstance(result, dict):
        if tool_name == "get_project":
            project = result.get("project") or result
            return f"Loaded project '{project.get('name', '?')}' ({str(project.get('id', '?'))[:8]}...)"
        if tool_name == "list_patches":
            patches = result.get("patches") or []
            return f"Found {len(patches)} patch(es)"
        if tool_name == "get_patch":
            patch = result.get("patch") or result
            return f"Patch '{patch.get('title', '?')}' ({str(patch.get('id', '?'))[:8]}...) — {len(patch.get('operations') or [])} operation(s)"
        if tool_name == "create_patch":
            patch = result.get("patch") or result
            return f"Created patch '{patch.get('title', '?')}'"
        if "error" in result:
            return f"Error: {result['error']}"
        if "success" in result or "id" in result:
            return f"{tool_name} completed successfully"
    return f"{tool_name} returned {type(result).__name__}"


async def run_agent_loop(
    request: DirectorRespondRequest,
    runtime: OpenAIRuntime,
    tool_executor: DirectorToolExecutor,
    model_router: ModelRouter,
    memory: ProjectMemory | None,
    metrics_tracker: AiMetricsTracker | None,
    settings: Settings,
    stream: bool = True,
) -> AsyncGenerator[str, None]:
    """
    Main agent orchestration loop.

    For non-streaming usage, iterate the generator and collect the final
    ``event: done`` event.
    """
    project_id = request.project_id
    prompt = request.prompt
    access_token = request.access_token
    mode = getattr(request, "mode", "stepwise") or "stepwise"
    request_id = str(uuid.uuid4())
    started_at = time.monotonic()
    used_tools: list[str] = []
    tool_results: list[DirectorToolResult] = []
    actions: list[DirectorAiAction] = []
    llm_tool_calls: list[dict[str, str]] = []

    # ---- 1. Build context (from memory) ----
    context_messages: list[dict[str, Any]] = []
    if memory is not None:
        context_messages = memory.get_context(project_id)
    _mode_note = (
        "Mode: ONESHOT — after composing the timeline you MUST render it: add a 'render-preview' "
        "op {quality:'draft'}, then create_execution + run_ready_execution_nodes."
        if mode == "oneshot" else
        "Mode: STEPWISE — build the timeline, then STOP; do NOT render (the user reviews and "
        "triggers the render themselves)."
    )
    context_messages.append({
        "role": "user",
        "content": f"Project ID: {project_id}\n{_mode_note}\n\nUser request: {prompt}",
    })

    # ---- 2. Select model ----
    model = model_router.select(prompt)

    # ---- 3. LLM Tool Loop ----
    response_id: str | None = None

    for round_idx in range(settings.openai_max_tool_rounds):
        round_tool_calls: list[dict[str, str]] = []

        # Yield status event for UI
        if stream:
            yield (
                f"event: status\n"
                f"data: {json.dumps({'phase': 'thinking', 'tool': None, 'round': round_idx})}\n\n"
            )

        # Call LLM — STATELESS: send the full accumulating history + instructions each round.
        # polza/openrouter does not persist server-side state across previous_response_id, so
        # chaining would drop the system prompt + history and the agent would stop composing.
        response = await runtime.raw_create(
            model=model,
            input_messages=context_messages,
            previous_response_id=None,
            tools=DIRECTOR_TOOL_DEFINITIONS,
            instructions=DIRECTOR_INSTRUCTIONS,
        )

        # Extract text and tool calls
        answer_text = runtime._extract_text(response)
        if answer_text and stream:
            yield (
                f"event: token\n"
                f"data: {json.dumps({'delta': answer_text})}\n\n"
            )

        tool_calls = runtime._extract_function_calls(response)
        response_id = getattr(response, "id", None) or response.get("id")

        if not tool_calls:
            break

        round_tool_calls = tool_calls
        llm_tool_calls.extend(tool_calls)

        # --- Approval gate (handle mutations before building graph) ---
        approved_calls: list[dict[str, str]] = []
        for call in tool_calls:
            tool_name = call["name"]
            if not _requires_approval(tool_name, mode):
                approved_calls.append(call)
                continue

            arguments = json.loads(call["arguments"])
            action = DirectorAiAction(
                id=str(uuid.uuid4()),
                type="mutate",
                tool=tool_name,
                status="pending",
                summary=f"Awaiting approval: {tool_name}",
                payloadJson=json.dumps(arguments),
                requiresApproval=True,
            )
            actions.append(action)

            if stream:
                yield (
                    f"event: approval_requested\n"
                    f"data: {json.dumps({
                        'actionId': action.id,
                        'tool': tool_name,
                        'summary': f"Approve {tool_name}?",
                        'payload': arguments,
                    })}\n\n"
                )

            approval = ApprovalRequest(action.id)
            _pending_approvals[action.id] = approval
            try:
                await asyncio.wait_for(approval.event.wait(), timeout=300.0)
            except asyncio.TimeoutError:
                action.status = "failed"
                action.summary = f"{tool_name} timed out"
                tool_results.append(DirectorToolResult(
                    tool=tool_name,
                    output={"error": "Approval timed out"},
                ))
                break
            finally:
                _pending_approvals.pop(action.id, None)

            if approval.decision == "rejected":
                action.status = "rejected"
                action.summary = f"{tool_name} rejected"
                tool_results.append(DirectorToolResult(
                    tool=tool_name,
                    output={"status": "rejected", "comment": approval.comment},
                ))
                break

            action.status = "approved"
            action.summary = f"Approved: {tool_name}"
            approved_calls.append(call)

        if not approved_calls:
            break

        # --- Build & execute dependency graph ---
        from app.execution_graph import ExecutionGraph  # noqa: F811
        graph = ExecutionGraph()
        nodes = graph.build(approved_calls)
        await graph.execute(nodes, tool_executor, access_token)

        # Collect results from graph nodes
        round_outputs: list[dict[str, Any]] = []
        for node in nodes:
            used_tools.append(node.tool)

            action = DirectorAiAction(
                id=str(uuid.uuid4()),
                type=_map_action_type(node.tool),
                tool=node.tool,
                status=node.status,
                summary=(_summarize_tool_result(node.tool, node.result)
                         if node.status == "success" else node.error or node.status),
                payloadJson=json.dumps(node.arguments),
                resultJson=json.dumps(node.result) if node.status == "success" else None,
                durationMs=node.duration_ms,
            )
            actions.append(action)

            result = node.result if node.status == "success" else {"error": node.error}
            tool_results.append(DirectorToolResult(
                tool=node.tool,
                output=result,
                durationMs=node.duration_ms,
            ))

            round_outputs.append({
                "type": "function_call_output",
                "call_id": next(c["call_id"] for c in tool_calls if c["name"] == node.tool),
                "output": json.dumps(result),
            })

            if stream:
                yield (
                    f"event: status\n"
                    f"data: {json.dumps({
                        'phase': 'tool_result',
                        'tool': node.tool,
                        'actionId': action.id,
                        'status': node.status,
                    })}\n\n"
                )

        # Append this round to the running conversation (stateless): the assistant's function_call
        # items, then their outputs — so the next round still has the full context + system prompt.
        for call in approved_calls:
            context_messages.append({
                "type": "function_call",
                "call_id": call["call_id"],
                "name": call["name"],
                "arguments": call["arguments"],
            })
        context_messages.extend(round_outputs)

        # Stop if any mutation failed
        if any(n.status in ("failed", "skipped") for n in nodes
               if n.tool in _MUTATION_TOOLS):
            break

    # ---- 4. Record to memory ----
    if memory is not None:
        interaction = InteractionRecord(
            request_id=request_id,
            project_id=project_id,
            prompt=prompt,
            answer=runtime._extract_text(response) if response else "",
            model=model,
            tool_calls=[
                ToolCallRecord(
                    tool=tc["name"],
                    status="success",
                    duration_ms=0.0,
                    requires_approval=_requires_approval(tc["name"], mode),
                )
                for tc in llm_tool_calls
            ],
            outcomes=[
                {"action_id": a.id, "decision": a.status, "comment": None}
                for a in actions
                if a.status in ("approved", "rejected")
            ],
            timestamp=datetime.now(timezone.utc).isoformat(),
            duration_ms=(time.monotonic() - started_at) * 1000,
            estimated_cost=None,
        )
        memory.record_interaction(project_id, interaction)

    # ---- 5. Record metrics ----
    if metrics_tracker is not None:
        total_duration = (time.monotonic() - started_at) * 1000
        success_count = sum(1 for a in actions if a.status == "success")
        fail_count = sum(1 for a in actions if a.status in ("failed", "rejected"))
        metrics = AiRequestMetrics(
            request_id=request_id,
            project_id=project_id,
            model=model,
            duration_ms=total_duration,
            tool_calls_count=len(llm_tool_calls),
            tool_success_count=success_count,
            tool_fail_count=fail_count,
            approval_requested=any(a.requires_approval for a in actions),
            approval_granted=any(a.status == "approved" for a in actions),
        )
        metrics_tracker.record(metrics)

    # ---- 6. Yield final done event ----
    summary = (
        f"Assistant used {len(used_tools)} tool call(s)."
        if used_tools
        else "Assistant answered without tool calls."
    )

    if stream:
        yield (
            f"event: done\n"
            f"data: {json.dumps({
                'summary': summary,
                'usedTools': used_tools,
                'toolResults': [t.model_dump() for t in tool_results],
                'actions': [a.model_dump() for a in actions],
            })}\n\n"
        )
