"""remotion-renderer plugin worker — generate-motion-graphic."""
from __future__ import annotations

import asyncio
import json
import os
import signal
import time
import uuid
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import aio_pika
import httpx

from director_telemetry import init_logging, init_tracing, span_for_message

TRACER = None
LOG = None

# ---------------------------------------------------------------------------
# Config
# ---------------------------------------------------------------------------

QUEUE_TASKS      = os.environ.get("QUEUE_TASKS",      "director.plugin.remotion-renderer")
QUEUE_PROGRESS   = os.environ.get("QUEUE_PROGRESS",   "director.event.worker.progress")
QUEUE_COMPLETION = os.environ.get("QUEUE_COMPLETION", "director.event.worker.completion")
QUEUE_FAILURE    = os.environ.get("QUEUE_FAILURE",    "director.event.worker.failure")

RABBITMQ_URL       = os.environ.get("RABBITMQ_URL",       "amqp://guest:guest@localhost:5672")
REDIS_URL          = os.environ.get("REDIS_URL",          "redis://localhost:6379/0")
MONOLITH_URL       = os.environ.get("MONOLITH_URL",       "http://localhost:8080").rstrip("/")
HEARTBEAT_INTERVAL = int(os.environ.get("HEARTBEAT_INTERVAL", "15"))
HEARTBEAT_TTL      = int(os.environ.get("HEARTBEAT_TTL",      "45"))

OPENAI_API_KEY  = os.environ.get("OPENAI_API_KEY", "")
OPENAI_BASE_URL = os.environ.get("OPENAI_BASE_URL", "").rstrip("/")
OPENAI_MODEL    = os.environ.get("OPENAI_MODEL", "gpt-4.1-mini")

PLUGIN_KEY     = "remotion-renderer"
WORKER_ID      = os.environ.get("WORKER_ID", uuid.uuid4().hex)
WORKER_NAME    = os.environ.get("WORKER_NAME", f"remotion-renderer-{WORKER_ID[:8]}")
WORKER_VERSION = "1.0.0"
CAPABILITIES   = ["plugin.remotion-renderer.generate-motion-graphic"]

TSX_BIN  = Path("/app/node_modules/.bin/tsx")
RENDERER = Path("/app/renderer/index.ts")
MAX_RETRIES = 3

# ---------------------------------------------------------------------------
# Contracts (identical to director-ai pattern)
# ---------------------------------------------------------------------------

@dataclass
class WorkerExecutionTaskContract:
    project_id: str = ""
    execution_id: str = ""
    execution_node_id: str = ""
    lease_id: str = ""
    operation_type: str = ""
    instruction_json: str = "{}"
    input_download_url: str | None = None
    output_upload_url: str | None = None
    output_storage_key: str | None = None
    output_upload_urls: dict[str, str | None] | None = None
    output_storage_keys: dict[str, str | None] | None = None


@dataclass
class WorkerExecutionArtifactContract:
    name: str = ""
    kind: str = ""
    storage_key: str | None = None
    metadata_json: str = "{}"


@dataclass
class _ProgressMsg:
    project_id: str; execution_id: str; execution_node_id: str
    lease_id: str; worker_id: str; progress: float


@dataclass
class _CompletionMsg:
    project_id: str; execution_id: str; execution_node_id: str
    lease_id: str; worker_id: str
    artifacts: list[WorkerExecutionArtifactContract] = field(default_factory=list)


@dataclass
class _FailureMsg:
    project_id: str; execution_id: str; execution_node_id: str
    lease_id: str; worker_id: str; error_message: str


def _to_camel(obj: Any) -> Any:
    if hasattr(obj, "__dataclass_fields__"):
        result = {}
        for f in obj.__dataclass_fields__:
            parts = f.split("_")
            key = parts[0] + "".join(p.capitalize() for p in parts[1:])
            result[key] = _to_camel(getattr(obj, f))
        return result
    if isinstance(obj, list):
        return [_to_camel(v) for v in obj]
    return obj


def _parse_task(body: bytes) -> WorkerExecutionTaskContract | None:
    try:
        d = json.loads(body)
        return WorkerExecutionTaskContract(
            project_id=d.get("projectId", ""),
            execution_id=d.get("executionId", ""),
            execution_node_id=d.get("executionNodeId", ""),
            lease_id=d.get("leaseId", ""),
            operation_type=d.get("operationType", ""),
            instruction_json=d.get("instructionJson", "{}"),
            input_download_url=d.get("inputDownloadUrl"),
            output_upload_url=d.get("outputUploadUrl"),
            output_storage_key=d.get("outputStorageKey"),
            output_upload_urls=d.get("outputUploadUrls"),
            output_storage_keys=d.get("outputStorageKeys"),
        )
    except Exception as exc:
        print(f"[task] parse error: {exc}")
        return None


def _parse_instruction(raw: str) -> dict[str, Any]:
    try:
        d = json.loads(raw)
        p = d.get("payload", d)
        return p if isinstance(p, dict) else {}
    except Exception:
        return {}

# ---------------------------------------------------------------------------
# RabbitMQ event helpers
# ---------------------------------------------------------------------------

async def _publish(conn: aio_pika.RobustConnection, queue: str, msg: Any) -> None:
    async with conn.channel() as ch:
        body = json.dumps(_to_camel(msg), ensure_ascii=False).encode()
        await ch.default_exchange.publish(
            aio_pika.Message(body=body, delivery_mode=aio_pika.DeliveryMode.PERSISTENT,
                             content_type="application/json"),
            routing_key=queue,
        )


async def progress(conn: aio_pika.RobustConnection, task: WorkerExecutionTaskContract, pct: float) -> None:
    await _publish(conn, QUEUE_PROGRESS, _ProgressMsg(
        task.project_id, task.execution_id, task.execution_node_id,
        task.lease_id, WORKER_ID, pct))


async def complete(conn: aio_pika.RobustConnection, task: WorkerExecutionTaskContract,
                   artifacts: list[WorkerExecutionArtifactContract]) -> None:
    await _publish(conn, QUEUE_COMPLETION, _CompletionMsg(
        task.project_id, task.execution_id, task.execution_node_id,
        task.lease_id, WORKER_ID, artifacts))


async def fail(conn: aio_pika.RobustConnection, task: WorkerExecutionTaskContract, msg: str) -> None:
    await _publish(conn, QUEUE_FAILURE, _FailureMsg(
        task.project_id, task.execution_id, task.execution_node_id,
        task.lease_id, WORKER_ID, msg))

# ---------------------------------------------------------------------------
# Redis heartbeat + registration
# ---------------------------------------------------------------------------

async def redis_heartbeat(stop: asyncio.Event) -> None:
    try:
        import redis.asyncio as aioredis
        r = aioredis.from_url(REDIS_URL)
        while not stop.is_set():
            try:
                now = time.time()
                data = json.dumps({
                    "workerId": WORKER_ID, "workerName": WORKER_NAME,
                    "workerKind": "plugin", "workerVersion": WORKER_VERSION,
                    "status": "online", "lastSeenAt": now, "currentTaskCount": 0,
                    "capabilities": CAPABILITIES,
                    "metadata": {"runtime": "python", "pluginKey": PLUGIN_KEY,
                                 "machine": os.uname().nodename},
                    "registeredAt": now,
                }, ensure_ascii=False)
                key = f"worker:instance:{WORKER_ID}"
                async with r.pipeline() as pipe:
                    pipe.set(key, data, ex=HEARTBEAT_TTL)
                    pipe.sadd("worker:alive", WORKER_ID)
                    pipe.expire("worker:alive", HEARTBEAT_TTL)
                    await pipe.execute()
                print(f"[heartbeat] refreshed")
            except Exception as exc:
                print(f"[heartbeat] Redis error: {exc}")
            try:
                await asyncio.wait_for(stop.wait(), timeout=HEARTBEAT_INTERVAL)
                break
            except asyncio.TimeoutError:
                pass
    except ImportError:
        print("[heartbeat] redis-py not installed")


async def register_with_monolith() -> None:
    manifest = json.loads((Path(__file__).parent / "plugin.json").read_text())
    payload = {
        "pluginKey": manifest["pluginKey"],
        "description": manifest.get("description"),
        "endpointUrl": manifest.get("endpointUrl", ""),
        "operations": [
            {
                "operationType": op["type"],
                "version": op.get("version", 1),
                "workerCapability": op.get("workerCapability"),
                "description": op.get("description"),
                "inputSchemaJson": json.dumps(op.get("inputSchema")) if op.get("inputSchema") else None,
                "outputSchemaJson": json.dumps(op.get("outputSchema")) if op.get("outputSchema") else None,
            }
            for op in manifest.get("operations", [])
        ],
    }
    for attempt in range(1, 6):
        try:
            async with httpx.AsyncClient(timeout=15.0) as client:
                r = await client.post(f"{MONOLITH_URL}/api/director/registry/plugins", json=payload)
                if r.is_success:
                    print(f"[registration] Plugin '{PLUGIN_KEY}' registered")
                    return
                print(f"[registration] Attempt {attempt}/5: HTTP {r.status_code}: {r.text[:100]}")
        except Exception as exc:
            print(f"[registration] Attempt {attempt}/5: {exc}")
        if attempt < 5:
            await asyncio.sleep(min(5 * (2 ** (attempt - 1)), 60))
    print("[registration] Failed after 5 attempts — continuing anyway")

# ---------------------------------------------------------------------------
# Monolith API client
# ---------------------------------------------------------------------------

class MonolithClient:
    def __init__(self, access_token: str) -> None:
        self._token = access_token

    def _headers(self) -> dict[str, str]:
        return {"Authorization": f"Bearer {self._token}", "Content-Type": "application/json"}

    async def create_patch(self, project_id: str) -> str:
        async with httpx.AsyncClient(timeout=30.0) as c:
            r = await c.post(f"{MONOLITH_URL}/api/director/projects/{project_id}/patches",
                             json={}, headers=self._headers())
            r.raise_for_status()
            return r.json()["patchId"]

    async def add_op(self, project_id: str, patch_id: str,
                     op_type: str, payload: dict[str, Any],
                     plugin_key: str | None = None) -> None:
        body = {"operationType": op_type, "operationVersion": 1,
                "pluginKey": plugin_key, "payloadJson": json.dumps(payload)}
        async with httpx.AsyncClient(timeout=30.0) as c:
            r = await c.post(
                f"{MONOLITH_URL}/api/director/projects/{project_id}/patches/{patch_id}/operations",
                json=body, headers=self._headers())
            r.raise_for_status()

    async def submit_patch(self, project_id: str, patch_id: str) -> None:
        async with httpx.AsyncClient(timeout=30.0) as c:
            r = await c.post(
                f"{MONOLITH_URL}/api/director/projects/{project_id}/patches/{patch_id}:submit",
                headers=self._headers())
            r.raise_for_status()

    async def register_asset_from_storage(
        self,
        project_id: str,
        name: str,
        original_filename: str,
        content_type: str,
        storage_key: str,
        metadata_json: str | None = None,
    ) -> str:
        """Register an already-uploaded MinIO file as a project asset. Returns assetId."""
        body = {
            "name": name,
            "originalFileName": original_filename,
            "contentType": content_type,
            "storageKey": storage_key,
            "metadataJson": metadata_json,
        }
        async with httpx.AsyncClient(timeout=30.0) as c:
            r = await c.post(
                f"{MONOLITH_URL}/api/director/projects/{project_id}/assets:register-from-storage",
                json=body, headers=self._headers())
            r.raise_for_status()
            return r.json()["assetId"]

# ---------------------------------------------------------------------------
# Render helpers
# ---------------------------------------------------------------------------

async def render_generated_component(
    comp_file: str, comp_id: str, frames: int, fps: int, width: int, height: int
) -> str:
    """Run the Node.js renderer subprocess. Returns path to output WebM."""
    output = f"/tmp/motion-{uuid.uuid4().hex}.webm"
    cmd = [
        str(TSX_BIN), str(RENDERER),
        "--comp-file", comp_file,
        "--comp-id", comp_id,
        "--output", output,
        "--frames", str(frames),
        "--fps", str(fps),
        "--width", str(width),
        "--height", str(height),
    ]
    proc = await asyncio.create_subprocess_exec(
        *cmd,
        stdout=asyncio.subprocess.PIPE,
        stderr=asyncio.subprocess.STDOUT,
        env={**os.environ, "PUPPETEER_EXECUTABLE_PATH": "/usr/bin/chromium"},
    )
    stdout, _ = await asyncio.wait_for(proc.communicate(), timeout=300)
    if proc.returncode != 0:
        raise RuntimeError(stdout.decode()[-2000:])
    return output

# ---------------------------------------------------------------------------
# Operation handler
# ---------------------------------------------------------------------------

async def handle_generate_motion_graphic(
        conn: aio_pika.RobustConnection,
        task: WorkerExecutionTaskContract,
        instr: dict[str, Any]) -> None:
    from codegen import generate_component

    project_id    = instr.get("projectId") or instr.get("project_id", "")
    access_token  = instr.get("accessToken") or instr.get("access_token", "")
    prompt        = instr.get("prompt", "")
    start_seconds = float(instr.get("startSeconds", instr.get("start_seconds", 0)))
    fps           = int(instr.get("fps", 30))
    width         = int(instr.get("width", 1920))
    height        = int(instr.get("height", 1080))

    await progress(conn, task, 5)

    # ── Step 1: GPT generates component code (with retry on render failure) ──
    error_feedback: str | None = None
    comp_id = ""
    frames  = 0
    code    = ""
    output_path: str | None = None

    for attempt in range(MAX_RETRIES):
        try:
            gen = await generate_component(prompt, fps, width, height, error_feedback)
        except ValueError as e:
            # Code generation/validation produced nothing usable — feed the error
            # back and retry rather than killing the task on a transient bad answer.
            print(f"[codegen] attempt {attempt + 1} failed: {str(e)[:200]}")
            error_feedback = f"Code generation failed validation: {e}"
            if attempt == MAX_RETRIES - 1:
                await fail(conn, task,
                           f"Code generation failed after {MAX_RETRIES} attempts. Last error:\n{str(e)[:500]}")
                return
            continue

        if "clarification" in gen:
            # Prompt too ambiguous — return clarification without rendering
            await complete(conn, task, [WorkerExecutionArtifactContract(
                name="clarification.json",
                kind="motion-graphic-clarification",
                metadata_json=json.dumps({"clarification": gen["clarification"]}, ensure_ascii=False),
            )])
            return

        comp_id = gen["compositionId"]
        frames  = gen["durationInFrames"]
        code    = gen["code"]

        await progress(conn, task, 20 + attempt * 10)

        comp_file = f"/tmp/comp-{uuid.uuid4().hex}.tsx"
        Path(comp_file).write_text(code)

        try:
            output_path = await render_generated_component(comp_file, comp_id, frames, fps, width, height)
            print(f"[render] success on attempt {attempt + 1}")
            break
        except RuntimeError as e:
            print(f"[render] attempt {attempt + 1} failed: {str(e)[:200]}")
            error_feedback = str(e)
            if attempt == MAX_RETRIES - 1:
                await fail(conn, task,
                           f"Render failed after {MAX_RETRIES} attempts. Last error:\n{str(e)[:500]}")
                return
        finally:
            try:
                os.unlink(comp_file)
            except OSError:
                pass

    if output_path is None:
        await fail(conn, task, "Render produced no output")
        return

    duration_seconds = frames / fps
    await progress(conn, task, 60)

    # ── Step 2: Upload rendered WebM to MinIO ──
    upload_url  = task.output_upload_url
    storage_key = task.output_storage_key
    if not upload_url:
        await fail(conn, task, "No output_upload_url — dispatcher did not generate presigned URL")
        return

    try:
        data = Path(output_path).read_bytes()
        async with httpx.AsyncClient(timeout=120) as client:
            r = await client.put(upload_url, content=data, headers={"Content-Type": "video/webm"})
            r.raise_for_status()
        print(f"[upload] {len(data)} bytes → {storage_key}")
    finally:
        try:
            os.unlink(output_path)
        except OSError:
            pass

    await progress(conn, task, 80)

    # ── Step 3: Register rendered WebM as a project asset (reusable) ──
    mono = MonolithClient(access_token)

    asset_name      = f"motion-{comp_id}-{task.execution_node_id[:8]}"
    original_fname  = f"{comp_id}.webm"
    asset_meta      = json.dumps({
        "compositionId":   comp_id,
        "durationSeconds": duration_seconds,
        "prompt":          prompt,
        "componentCode":   code,   # TypeScript source stored in asset metadata
        "generatedBy":     "remotion-renderer",
    }, ensure_ascii=False)

    asset_id = await mono.register_asset_from_storage(
        project_id    = project_id,
        name          = asset_name,
        original_filename = original_fname,
        content_type  = "video/webm",
        storage_key   = storage_key,
        metadata_json = asset_meta,
    )

    await progress(conn, task, 100)
    await complete(conn, task, [WorkerExecutionArtifactContract(
        name=f"motion-graphic-{task.execution_node_id[:8]}.json",
        kind="motion-graphic",
        metadata_json=json.dumps({
            "assetId":         asset_id,
            "assetName":       asset_name,
            "componentCode":   code,
            "compositionId":   comp_id,
            "durationSeconds": duration_seconds,
            "storageKey":      storage_key,
        }, ensure_ascii=False),
    )])

# ---------------------------------------------------------------------------
# Dispatcher + main
# ---------------------------------------------------------------------------

HANDLERS = {
    "generate-motion-graphic": handle_generate_motion_graphic,
}


async def _bounded_process(semaphore: asyncio.Semaphore,
                            conn: aio_pika.RobustConnection,
                            message: aio_pika.Message) -> None:
    async with semaphore:
        async with message.process():
            task = _parse_task(message.body)
            if task is None:
                return
            instr = _parse_instruction(task.instruction_json)
            handler = HANDLERS.get(task.operation_type)
            if handler is None:
                await fail(conn, task, f"Unknown operation: {task.operation_type}")
                return
            with span_for_message(TRACER, getattr(message, "headers", None),
                                  task.operation_type, task.execution_node_id, PLUGIN_KEY):
                LOG.info("op=%s node=%s start", task.operation_type, task.execution_node_id[:8])
                try:
                    await handler(conn, task, instr)
                    LOG.info("op=%s node=%s done", task.operation_type, task.execution_node_id[:8])
                except Exception as exc:
                    LOG.error("op=%s node=%s error: %s", task.operation_type, task.execution_node_id[:8], exc)
                    await fail(conn, task, str(exc))


async def main() -> None:
    global TRACER, LOG
    TRACER = init_tracing("remotion-renderer")
    LOG = init_logging("remotion-renderer")

    stop = asyncio.Event()
    loop = asyncio.get_event_loop()
    loop.add_signal_handler(signal.SIGINT,  stop.set)
    loop.add_signal_handler(signal.SIGTERM, stop.set)

    await register_with_monolith()
    hb = asyncio.create_task(redis_heartbeat(stop))

    conn = await aio_pika.connect_robust(RABBITMQ_URL)
    semaphore = asyncio.Semaphore(2)

    async with conn:
        async with conn.channel() as ch:
            await ch.declare_queue(QUEUE_TASKS, durable=True)
            print(f"[worker] Listening on {QUEUE_TASKS}")
            print(f"[worker] Worker ID: {WORKER_ID}")
            print(f"[worker] Capabilities: {CAPABILITIES}")

        q = await (await conn.channel()).declare_queue(QUEUE_TASKS, durable=True)
        running_tasks: set[asyncio.Task] = set()

        async with q.iterator() as it:
            async for msg in it:
                if stop.is_set():
                    break
                t = asyncio.create_task(_bounded_process(semaphore, conn, msg))
                running_tasks.add(t)
                t.add_done_callback(running_tasks.discard)

        if running_tasks:
            await asyncio.gather(*running_tasks, return_exceptions=True)

    hb.cancel()
    try:
        await hb
    except asyncio.CancelledError:
        pass


if __name__ == "__main__":
    asyncio.run(main())
