from contextlib import asynccontextmanager

from fastapi import FastAPI, HTTPException, Request
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import StreamingResponse

from app.config import get_settings
from app.ai_memory import ProjectMemory
from app.agent_loop import resolve_approval, run_agent_loop
from app.chat.db import init_db, make_engine
from app.chat.router import router as chat_router
from app.chat.store import ChatStore
from app.models import (
    ApprovalRequest,
    ChatGenerateRequest,
    ChatGenerateResponse,
    DirectorRespondRequest,
    DirectorRespondResponse,
)
from app.model_router import ModelRouter
from app.monolith_client import MonolithApiError, MonolithClient
from app.observability import AiMetricsTracker
from app.openai_runtime import OpenAIConfigurationError, OpenAIRuntime
from app.proactive_agent import ProactiveEngine
from app.tools import DirectorToolExecutor
from app.edit_command.router import router as edit_command_router

settings = get_settings()
runtime = OpenAIRuntime(settings)
monolith = MonolithClient(settings)
metrics_tracker = AiMetricsTracker()
model_router = ModelRouter(
    fast_model=settings.openai_model,
    smart_model=settings.openai_smart_model,
    vision_model=settings.openai_vision_model,
)
memory = ProjectMemory()
proactive_engine = ProactiveEngine(monolith, memory)
executor = DirectorToolExecutor(monolith)


@asynccontextmanager
async def lifespan(_app: FastAPI):
    db_engine = make_engine(settings.chat_db_path)
    await init_db(db_engine)
    _app.state.chat_store = ChatStore(db_engine)
    _app.state.monolith = monolith
    _app.state.executor = executor
    yield
    await monolith.close()
    await db_engine.dispose()


app = FastAPI(title=settings.app_name, lifespan=lifespan)

# Distributed tracing — FastAPI + httpx; propagates into the monolith and on to workers/plugins.
from app.telemetry import setup_tracing  # noqa: E402
setup_tracing(app)

app.add_middleware(
    CORSMiddleware,
    allow_origins=[
        "http://localhost:5173",
        "http://127.0.0.1:5173",
        "http://localhost:4173",
        "http://localhost:5118",
        "http://127.0.0.1:5118",
    ],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)

app.include_router(edit_command_router)
app.include_router(chat_router)


@app.get("/health")
async def health() -> dict[str, object]:
    return {
        "status": "ok",
        "openaiConfigured": bool(settings.openai_api_key),
        "model": settings.openai_model,
    }


@app.get("/metrics")
async def metrics_summary() -> dict[str, object]:
    return metrics_tracker.summary()


@app.get("/metrics/latest")
async def metrics_latest(n: int = 20) -> dict[str, object]:
    return {"requests": metrics_tracker.latest(n)}


@app.post("/chat/generate-response", response_model=ChatGenerateResponse)
async def generate_chat_response(request: ChatGenerateRequest) -> ChatGenerateResponse:
    try:
        return await runtime.generate_chat_response(request)
    except OpenAIConfigurationError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc


def _resolve_access_token(raw: Request, body: DirectorRespondRequest) -> str | None:
    if body.access_token:
        return body.access_token
    auth_header = raw.headers.get("Authorization", "")
    if auth_header.startswith("Bearer "):
        return auth_header[len("Bearer "):].strip()
    return None


@app.post("/director/respond", response_model=DirectorRespondResponse)
async def director_respond(request: DirectorRespondRequest) -> DirectorRespondResponse:
    try:
        return await runtime.generate_director_response(
            request,
            executor,
        )
    except OpenAIConfigurationError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    except MonolithApiError as exc:
        raise HTTPException(status_code=502, detail=f"Monolith API error: {exc}") from exc


@app.post("/director/respond/stream")
async def director_respond_stream(raw: Request, body: DirectorRespondRequest):
    try:
        token = _resolve_access_token(raw, body)
        req = DirectorRespondRequest(projectId=body.project_id, prompt=body.prompt, accessToken=token,
                                     mode=body.mode, patchId=body.patch_id)
        chat_store = raw.app.state.chat_store
        return StreamingResponse(
            runtime.generate_director_response_streaming(req, executor, chat_store=chat_store),
            media_type="text/event-stream",
            headers={"Cache-Control": "no-cache", "Connection": "keep-alive", "X-Accel-Buffering": "no"},
        )
    except OpenAIConfigurationError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    except MonolithApiError as exc:
        raise HTTPException(status_code=502, detail=f"Monolith API error: {exc}") from exc


@app.post("/director/loop/stream")
async def director_loop_stream(raw: Request, body: DirectorRespondRequest):
    """Agent Loop streaming endpoint — uses approval gate, memory, model router."""
    try:
        token = _resolve_access_token(raw, body)
        req = DirectorRespondRequest(projectId=body.project_id, prompt=body.prompt, accessToken=token, mode=body.mode)
        return StreamingResponse(
            run_agent_loop(req, runtime, executor, model_router, memory, metrics_tracker, settings, stream=True),
            media_type="text/event-stream",
            headers={"Cache-Control": "no-cache", "Connection": "keep-alive", "X-Accel-Buffering": "no"},
        )
    except OpenAIConfigurationError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    except MonolithApiError as exc:
        raise HTTPException(status_code=502, detail=f"Monolith API error: {exc}") from exc


@app.post("/director/approval")
async def director_approval(body: ApprovalRequest) -> dict[str, object]:
    """Resolve a pending approval for a mutation tool call."""
    ok = resolve_approval(body.action_id, body.decision, body.comment)
    if not ok:
        raise HTTPException(status_code=404, detail=f"Approval {body.action_id} not found")
    return {"status": "ok", "actionId": body.action_id, "decision": body.decision}


@app.get("/proactive/suggestions/{project_id}")
async def proactive_suggestions(project_id: str, request: Request):
    """Return proactive AI suggestions for a project."""
    token = _resolve_access_token(request, DirectorRespondRequest(projectId=project_id, prompt="", accessToken=None))
    suggestions = await proactive_engine.scan(project_id, token)
    return {"projectId": project_id, "suggestions": suggestions}
