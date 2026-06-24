import asyncio
import json
import time
import uuid
from typing import TYPE_CHECKING, Any, AsyncGenerator

from openai import AsyncOpenAI

from app.config import Settings
from app.models import (
    ChatGenerateRequest,
    ChatGenerateResponse,
    DirectorAiAction,
    DirectorRespondRequest,
    DirectorRespondResponse,
    DirectorToolResult,
)
from app.tools import DIRECTOR_INSTRUCTIONS, DIRECTOR_TOOL_DEFINITIONS, DirectorToolExecutor

if TYPE_CHECKING:
    from app.chat.store import ChatStore


class OpenAIConfigurationError(RuntimeError):
    pass


class OpenAIRuntime:
    def __init__(self, settings: Settings) -> None:
        self._settings = settings
        self._client = AsyncOpenAI(
            api_key=settings.openai_api_key,
            base_url=settings.openai_base_url,
            timeout=settings.openai_timeout_seconds,
        )

    def _ensure_enabled(self) -> None:
        if not self._settings.openai_api_key:
            raise OpenAIConfigurationError("OPENAI_API_KEY is not configured.")

    async def generate_chat_response(self, request: ChatGenerateRequest) -> ChatGenerateResponse:
        self._ensure_enabled()
        response = await self._client.responses.create(
            model=self._settings.openai_model,
            input=[
                {
                    "role": "system",
                    "content": [
                        {
                            "type": "input_text",
                            "text": (
                                "You are the assistant inside LooselyCoupledMonolith. "
                                "Answer clearly, briefly, and practically. "
                                "Do not invent project state you were not given."
                            ),
                        }
                    ],
                },
                {
                    "role": "user",
                    "content": [{"type": "input_text", "text": request.text}],
                },
            ],
        )
        return ChatGenerateResponse(
            messageText=self._extract_text(response) or "I do not have a usable answer yet.",
            model=getattr(response, "model", None),
            correlationId=request.message_id,
            usedTools=[],
        )

    async def raw_create(
        self,
        model: str,
        input_messages: list[dict[str, Any]] | None,
        previous_response_id: str | None,
        tools: list[dict[str, Any]] | None,
        instructions: str | None = None,
    ) -> Any:
        """
        Low-level call to the OpenAI Responses API.

        Used by agent_loop.py for custom orchestration.  Returns the raw
        response object with ``.id``, ``output``, ``output_text``, etc.
        """
        self._ensure_enabled()
        kwargs: dict[str, Any] = {
            "model": model,
            "tools": tools or [],
        }
        if previous_response_id:
            kwargs["previous_response_id"] = previous_response_id
            kwargs["input"] = input_messages or []
        else:
            kwargs["input"] = input_messages or []
            kwargs["instructions"] = instructions or (
                "You are the Director AI orchestrator for a video editing monolith."
            )

        return await self._client.responses.create(**kwargs)

    async def generate_director_response(
        self,
        request: DirectorRespondRequest,
        tool_executor: DirectorToolExecutor,
    ) -> DirectorRespondResponse:
        self._ensure_enabled()
        used_tools: list[str] = []
        tool_results: list[DirectorToolResult] = []

        # polza/openrouter does NOT preserve server-side state across previous_response_id
        # (verified — a chained turn forgot everything). So run STATELESS: pass instructions +
        # the full accumulating input on EVERY call. Otherwise follow-up rounds lose the system
        # prompt + history and the model just describes instead of continuing the multi-step build.
        _mode = (getattr(request, "mode", None) or "stepwise").lower()
        _mode_note = (
            "Mode: ONESHOT — after composing the timeline you MUST render it: add a 'render-preview' "
            "operation {quality:'draft'} to the patch, then call create_execution and "
            "run_ready_execution_nodes. Do not stop until the render is started."
            if _mode == "oneshot" else
            "Mode: STEPWISE — build the timeline on the patch, then STOP. Do NOT render or submit; "
            "the user will review the timeline and trigger the render themselves."
        )
        input_items: list[dict[str, Any]] = [
            {"role": "user", "content": [{"type": "input_text",
             "text": f"Project ID: {request.project_id}\n{_mode_note}\n\nUser request: {request.prompt}"}]}
        ]
        response = await self._client.responses.create(
            model=self._settings.openai_model,
            instructions=DIRECTOR_INSTRUCTIONS,
            input=input_items,
            tools=DIRECTOR_TOOL_DEFINITIONS,
        )

        actions: list[DirectorAiAction] = []
        for _ in range(self._settings.openai_max_tool_rounds):
            tool_calls = self._extract_function_calls(response)
            if not tool_calls:
                break

            for call in tool_calls:
                tool_name = call["name"]
                used_tools.append(tool_name)
                arguments = self._parse_tool_args(call["arguments"])
                # The orchestrator KNOWS the real project — never trust an LLM-supplied project_id
                # (weaker models invent names like "Demo Reel"/"default"). Force the request's id.
                arguments["project_id"] = request.project_id
                started_at = time.monotonic()

                action = DirectorAiAction(
                    id=str(uuid.uuid4()),
                    type="mutate" if tool_name in ("add_patch_operation", "add_patch_operations", "create_patch", "submit_patch",
                                                     "remove_patch_operation", "remove_last_patch_operation",
                                                     "create_execution", "retry_execution", "run_ready_execution_nodes")
                                else "read",
                    tool=tool_name,
                    status="running",
                    summary=f"Calling {tool_name}...",
                    payloadJson=json.dumps(arguments),
                )
                actions.append(action)

                # Tool errors must NOT abort the whole turn — feed the error back so the LLM can
                # correct (e.g. fix an operation_type) on the next round.
                try:
                    result = await tool_executor.execute(tool_name, arguments, request.access_token)
                    _ok = True
                except Exception as _exc:
                    result = {"error": str(_exc)}
                    _ok = False
                elapsed = (time.monotonic() - started_at) * 1000
                tool_results.append(DirectorToolResult(
                    tool=tool_name,
                    output=result,
                    durationMs=elapsed,
                ))
                action.status = "success" if _ok else "failed"
                action.duration_ms = elapsed
                action.summary = _summarize_tool_result(tool_name, result)
                action.result_json = json.dumps(result)

                # Keep the running conversation ourselves (stateless): the assistant's call + output.
                input_items.append({"type": "function_call", "call_id": call["call_id"],
                                    "name": call["name"], "arguments": call["arguments"]})
                input_items.append({"type": "function_call_output", "call_id": call["call_id"],
                                    "output": json.dumps(result)})

            response = await self._client.responses.create(
                model=self._settings.openai_model,
                instructions=DIRECTOR_INSTRUCTIONS,
                input=input_items,
                tools=DIRECTOR_TOOL_DEFINITIONS,
            )

        return DirectorRespondResponse(
            summary=(
                f"Assistant used {len(used_tools)} tool call(s)."
                if used_tools
                else "Assistant answered without tool calls."
            ),
            answer=self._extract_text(response) or "No assistant answer was generated.",
            model=getattr(response, "model", None),
            usedTools=used_tools,
            toolResults=tool_results,
            actions=actions,
        )

    async def generate_director_response_streaming(
        self,
        request: DirectorRespondRequest,
        tool_executor: DirectorToolExecutor,
        chat_store: "ChatStore | None" = None,
    ) -> AsyncGenerator[str, None]:
        self._ensure_enabled()
        used_tools: list[str] = []
        tool_results: list[DirectorToolResult] = []
        actions: list[DirectorAiAction] = []
        answer_parts: list[str] = []

        # --- Chat persistence: get/create conversation and save user message ---
        conversation_id: str | None = None
        if chat_store is not None:
            conv = await chat_store.get_or_create_conversation(request.project_id)
            conversation_id = conv.id
            await chat_store.add_message(conversation_id, role="user", text=request.prompt)

        # Build input from chat history + current user message
        _mode = (getattr(request, "mode", None) or "stepwise").lower()
        _mode_note = (
            "Mode: ONESHOT — after composing the timeline you MUST render it: add a 'render-preview' "
            "op {quality:'draft'}, then create_execution + run_ready_execution_nodes."
            if _mode == "oneshot" else
            "Mode: STEPWISE — build the timeline, then STOP; do NOT render (the user reviews and renders)."
        )
        # When the editor passes its active draft patch, edit THAT patch so the user watches the
        # operations land live on the timeline they're looking at — do NOT create a new patch.
        _active_patch = getattr(request, "patch_id", None)
        _patch_note = (
            f"Active patch: {_active_patch} — this is the patch the user is viewing. Add EVERY operation "
            f"to THIS patch (add_patch_operation with patch_id='{_active_patch}'). Do NOT call create_patch."
            if _active_patch else
            "No draft patch yet — call create_patch ONCE, then add all operations to that patch."
        )
        user_message: dict[str, Any] = {
            "role": "user",
            "content": [
                {
                    "type": "input_text",
                    "text": (
                        f"Project ID: {request.project_id}\n{_mode_note}\n{_patch_note}\n\n"
                        f"User request: {request.prompt}"
                    ),
                }
            ],
        }
        if chat_store is not None and conversation_id is not None:
            history = await chat_store.get_llm_context(conversation_id, max_pairs=15)
            # Last entry is the user message we just added — replace with enriched version
            input_items: list[dict[str, Any]] = [
                {
                    "role": msg["role"],
                    "content": [{"type": "output_text" if msg["role"] == "assistant" else "input_text", "text": msg["content"]}],
                }
                for msg in history[:-1]  # all but the last (current) message
            ] + [user_message]
        else:
            input_items = [user_message]

        for _ in range(self._settings.openai_max_tool_rounds):
            # STATELESS: polza has no server state across previous_response_id — send the system
            # prompt + the full accumulating input every round (shared DIRECTOR_INSTRUCTIONS).
            kwargs: dict[str, Any] = {
                "model": self._settings.openai_model,
                "input": input_items,
                "instructions": DIRECTOR_INSTRUCTIONS,
                "tools": DIRECTOR_TOOL_DEFINITIONS,
            }

            # NON-STREAMING per round. Reasoning models on polza (deepseek-v4-flash) emit
            # function_call items ONLY in non-streaming mode — with stream=True they "reason"
            # then answer in plain text and never tool-call (tool_choice is ignored too). So we
            # call non-streamed to get reliable tool calls, and surface progress to the UI via
            # our own SSE events below (tool_call status, then the final answer as one token).
            # A slow/failed round (e.g. provider read-timeout on a large context) must NOT silently
            # kill the whole turn — the patch ops already landed. Retry once, then stop gracefully so
            # the user keeps the partial build and a clear message.
            _llm_timeout = self._settings.openai_timeout_seconds + 60.0
            try:
                response = await asyncio.wait_for(
                    self._client.responses.create(**kwargs), timeout=_llm_timeout)
            except Exception as _llm_exc:
                yield (f"event: status\n"
                       f"data: {json.dumps({'phase': 'model_retry', 'error': str(_llm_exc)[:200]})}\n\n")
                try:
                    response = await asyncio.wait_for(
                        self._client.responses.create(**kwargs), timeout=_llm_timeout)
                except Exception as _llm_exc2:
                    answer_parts.append(
                        f"Остановился из-за ошибки модели после {len(used_tools)} операций: "
                        f"{str(_llm_exc2)[:200]}. Уже добавленное сохранено на патче."
                    )
                    yield (f"event: token\n"
                           f"data: {json.dumps({'delta': answer_parts[-1]})}\n\n")
                    break
            round_tool_calls = self._extract_function_calls(response)
            round_text = self._extract_text(response)

            if not round_tool_calls:
                # Final round — no more tools; stream the assistant's text answer in one chunk.
                if round_text:
                    answer_parts.append(round_text)
                    yield (
                        f"event: token\n"
                        f"data: {json.dumps({'delta': round_text})}\n\n"
                    )
                break

            # Discard pre-tool text — only the final round's response is meaningful
            answer_parts = []

            # Keep accumulating the conversation (stateless) — do NOT reset input_items.
            for call in round_tool_calls:
                tool_name = call["name"]
                # surface the tool call to the UI (same event the old streaming path emitted)
                yield (
                    f"event: status\n"
                    f"data: {json.dumps({'phase': 'tool_call', 'tool': tool_name})}\n\n"
                )
                used_tools.append(tool_name)
                arguments = self._parse_tool_args(call["arguments"])
                arguments["project_id"] = request.project_id  # force real project, ignore LLM-invented id
                # Robustness for weak models: when the editor gave its active patch, force ALL patch
                # ops onto it (overriding any id the model copied from chat history) so the build lands
                # on the patch the user is viewing — never on a stale patch from a previous turn.
                if _active_patch and tool_name in (
                    "add_patch_operation", "add_patch_operations", "submit_patch", "get_patch",
                    "remove_last_patch_operation", "remove_patch_operation", "create_execution",
                ):
                    arguments["patch_id"] = _active_patch
                input_items.append({"type": "function_call", "call_id": call["call_id"],
                                    "name": call["name"], "arguments": call["arguments"]})
                started_at = time.monotonic()

                print(f"[tool] {tool_name} args={json.dumps(arguments)[:300]}", flush=True)

                action = DirectorAiAction(
                    id=str(uuid.uuid4()),
                    type="mutate" if tool_name in ("add_patch_operation", "add_patch_operations", "create_patch", "submit_patch",
                                                     "remove_patch_operation", "remove_last_patch_operation",
                                                     "create_execution", "retry_execution", "run_ready_execution_nodes")
                                else "read",
                    tool=tool_name,
                    status="running",
                    summary=f"Calling {tool_name}...",
                    payloadJson=json.dumps(arguments),
                )
                actions.append(action)

                import asyncio as _asyncio
                _tool_task = _asyncio.create_task(
                    tool_executor.execute(tool_name, arguments, request.access_token)
                )
                # Keep SSE connection alive while long-running tools execute. A tool that raises
                # (e.g. MonolithApiError on a bad payload) makes wait_for re-raise here — that must
                # NOT abort the whole turn: break out and let _tool_task.result() below capture the
                # error as a tool result so the model can self-correct on the next round.
                while not _tool_task.done():
                    try:
                        await _asyncio.wait_for(_asyncio.shield(_tool_task), timeout=8.0)
                    except _asyncio.TimeoutError:
                        yield ": keepalive\n\n"
                    except Exception:
                        break
                try:
                    result = _tool_task.result()
                except Exception as _tool_exc:
                    result = {"error": str(_tool_exc)}
                elapsed = (time.monotonic() - started_at) * 1000
                action.status = "error" if "error" in result else "success"
                action.duration_ms = elapsed
                action.summary = _summarize_tool_result(tool_name, result)
                action.result_json = json.dumps(result)

                tool_results.append(DirectorToolResult(
                    tool=tool_name,
                    output=result,
                    durationMs=elapsed,
                ))
                input_items.append({
                    "type": "function_call_output",
                    "call_id": call["call_id"],
                    "output": json.dumps(result),
                })

        summary = (
            f"Assistant used {len(used_tools)} tool call(s)."
            if used_tools
            else "Assistant answered without tool calls."
        )

        # --- Chat persistence: save assistant response ---
        if chat_store is not None and conversation_id is not None:
            answer_text = "".join(answer_parts).strip() or summary
            await chat_store.add_message(
                conversation_id,
                role="assistant",
                text=answer_text,
            )

        yield (
            f"event: done\n"
            f"data: {json.dumps({
                'summary': summary,
                'usedTools': used_tools,
                'toolResults': [t.model_dump() for t in tool_results],
                'actions': [a.model_dump() for a in actions],
            })}\n\n"
        )

    @staticmethod
    def _parse_tool_args(raw: str | None) -> dict[str, Any]:
        """Tolerant tool-argument parse. Some providers (deepseek via polza/openrouter) return
        loose/duplicated JSON ('Extra data') — take the first valid JSON object."""
        raw = (raw or "").strip()
        if not raw:
            return {}
        try:
            obj = json.loads(raw)
        except json.JSONDecodeError:
            try:
                obj, _ = json.JSONDecoder().raw_decode(raw)
            except Exception:
                return {}
        return obj if isinstance(obj, dict) else {}

    @staticmethod
    def _extract_function_calls(response: Any) -> list[dict[str, str]]:
        payload = response.model_dump() if hasattr(response, "model_dump") else response
        output = payload.get("output", [])
        return [
            {
                "call_id": item["call_id"],
                "name": item["name"],
                "arguments": item["arguments"],
            }
            for item in output
            if item.get("type") == "function_call"
        ]

    @staticmethod
    def _extract_text(response: Any) -> str:
        output_text = getattr(response, "output_text", None)
        if output_text:
            return str(output_text).strip()

        payload = response.model_dump() if hasattr(response, "model_dump") else response
        parts: list[str] = []
        for item in payload.get("output", []):
            if item.get("type") != "message":
                continue
            for content in item.get("content", []):
                text = content.get("text")
                if text:
                    parts.append(str(text))
        return "\n".join(part.strip() for part in parts if part.strip())


def _summarize_tool_result(tool_name: str, result: Any) -> str:
    if isinstance(result, dict):
        if tool_name == "get_project":
            project = result.get("project") or result
            return f"Loaded project '{project.get('name', '?')}' ({project.get('id', '?')[:8]}...)"
        if tool_name == "list_patches":
            patches = result.get("patches") or []
            return f"Found {len(patches)} patch(es)"
        if tool_name == "get_patch":
            patch = result.get("patch") or result
            return f"Patch '{patch.get('title', '?')}' ({patch.get('id', '?')[:8]}...) — {len(patch.get('operations') or [])} operation(s)"
        if tool_name == "create_patch":
            patch = result.get("patch") or result
            return f"Created patch '{patch.get('title', '?')}'"
        if "error" in result:
            return f"Error: {result['error']}"
        if "success" in result or "id" in result:
            return f"{tool_name} completed successfully"
    return f"{tool_name} returned {type(result).__name__}"
