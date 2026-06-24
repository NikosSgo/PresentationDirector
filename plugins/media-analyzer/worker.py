"""
Media Analyzer Plugin — RabbitMQ worker for the Director video editor.

Protocol (all messages are JSON via RabbitMQ):
  - Input queue:    director.plugin.media-analyzer  (WorkerExecutionTaskContract)
  - Progress queue: director.event.worker.progress   (WorkerExecutionProgressContract)
  - Completion:     director.event.worker.completion (WorkerExecutionCompletionContract)
  - Failure:        director.event.worker.failure    (WorkerExecutionFailureContract)

The worker registers itself in Redis with a TTL-based heartbeat.
"""

from __future__ import annotations

import asyncio
import json
import os
import signal
import subprocess
import sys
import tempfile
import time
import uuid
from collections.abc import AsyncIterator
from contextlib import asynccontextmanager
from dataclasses import dataclass, field, asdict
from pathlib import Path
from typing import Any

import aio_pika
import cv2
import numpy as np
from aiormq.abc import DeliveredMessage

from director_telemetry import init_logging, init_tracing, span_for_message

TRACER = None
LOG = None


# ---------------------------------------------------------------------------
# Configuration
# ---------------------------------------------------------------------------

RABBITMQ_URL = os.environ.get("RABBITMQ_URL", "amqp://guest:guest@localhost:5672")
QUEUE_TASKS = "director.plugin.media-analyzer"
QUEUE_PROGRESS = "director.event.worker.progress"
QUEUE_COMPLETION = "director.event.worker.completion"
QUEUE_FAILURE = "director.event.worker.failure"

REDIS_URL = os.environ.get("REDIS_URL", "redis://localhost:6379/0")

PLUGIN_KEY = "media-analyzer"
WORKER_ID = os.environ.get("WORKER_ID", str(uuid.uuid4().hex))
WORKER_NAME = os.environ.get("WORKER_NAME", f"media-analyzer-{WORKER_ID[:8]}")
WORKER_VERSION = os.environ.get("WORKER_VERSION", "1.0.0")

MONOLITH_URL = os.environ.get("MONOLITH_URL", "http://localhost:5118").rstrip("/")

HEARTBEAT_TTL = 90  # seconds
HEARTBEAT_INTERVAL = 30  # seconds

START_TIME = time.time()

# List of capabilities this worker supports — matches plugin.json
CAPABILITIES: list[str] = ["plugin.media-analyzer.detect-scenes", "plugin.media-analyzer.generate-thumbnail"]

# Per-capability mapping
OPERATION_MAP: dict[str, str] = {
    "detect-scenes": "plugin.media-analyzer.detect-scenes",
    "generate-thumbnail": "plugin.media-analyzer.generate-thumbnail",
}


# ---------------------------------------------------------------------------
# Message models (match C# contracts)
# ---------------------------------------------------------------------------

@dataclass
class WorkerExecutionTaskContract:
    project_id: str
    execution_id: str
    execution_node_id: str
    lease_id: str
    operation_type: str
    operation_version: int
    plugin_key: str | None
    worker_capability: str
    instruction_json: str
    metadata: dict[str, str]
    attempt_number: int
    lease_expires_at: str

    input_download_url: str | None = None
    output_upload_url: str | None = None
    output_storage_key: str | None = None
    output_upload_urls: dict[str, str | None] | None = None
    output_storage_keys: dict[str, str | None] | None = None

    @classmethod
    def from_json(cls, data: dict[str, Any]) -> "WorkerExecutionTaskContract":
        return cls(
            project_id=str(data["projectId"]),
            execution_id=str(data["executionId"]),
            execution_node_id=str(data["executionNodeId"]),
            lease_id=str(data["leaseId"]),
            operation_type=str(data["operationType"]),
            operation_version=int(data.get("operationVersion", 1)),
            plugin_key=data.get("pluginKey"),
            worker_capability=str(data["workerCapability"]),
            instruction_json=str(data["instructionJson"]),
            metadata=data.get("metadata", {}),
            attempt_number=int(data.get("attemptNumber", 1)),
            lease_expires_at=str(data.get("leaseExpiresAt", "")),
            input_download_url=data.get("inputDownloadUrl"),
            output_upload_url=data.get("outputUploadUrl"),
            output_storage_key=data.get("outputStorageKey"),
            output_upload_urls=data.get("outputUploadUrls"),
            output_storage_keys=data.get("outputStorageKeys"),
        )


@dataclass
class WorkerExecutionProgressContract:
    project_id: str
    execution_id: str
    execution_node_id: str
    lease_id: str
    worker_id: str
    progress: float


@dataclass
class WorkerExecutionArtifactContract:
    name: str
    kind: str
    storage_key: str | None = None
    metadata_json: str | None = None


@dataclass
class WorkerExecutionCompletionContract:
    project_id: str
    execution_id: str
    execution_node_id: str
    lease_id: str
    worker_id: str
    artifacts: list[WorkerExecutionArtifactContract] = field(default_factory=list)


@dataclass
class WorkerExecutionFailureContract:
    project_id: str
    execution_id: str
    execution_node_id: str
    lease_id: str
    worker_id: str
    error_message: str


# ---------------------------------------------------------------------------
# RabbitMQ helpers
# ---------------------------------------------------------------------------

def _camelize(name: str) -> str:
    """Convert snake_case to camelCase for C# contract compatibility."""
    parts = name.split("_")
    return parts[0] + "".join(p.capitalize() for p in parts[1:])


def _to_camel_dict(obj: Any) -> dict[str, Any]:
    """Convert a dataclass to a camelCase JSON dict."""
    if isinstance(obj, list):
        return [_to_camel_dict(item) if isinstance(item, (dict, list)) or hasattr(item, '__dataclass_fields__') else item for item in obj]  # type: ignore
    if hasattr(obj, '__dataclass_fields__'):
        result = {}
        for field_name in obj.__dataclass_fields__:  # type: ignore
            value = getattr(obj, field_name)
            if isinstance(value, list):
                value = [_to_camel_dict(v) if hasattr(v, '__dataclass_fields__') else v for v in value]
            elif hasattr(value, '__dataclass_fields__'):
                value = _to_camel_dict(value)
            result[_camelize(field_name)] = value
        return result
    return dict(obj)


@asynccontextmanager
async def rabbitmq_connection() -> AsyncIterator[aio_pika.RobustConnection]:
    connection = await aio_pika.connect_robust(RABBITMQ_URL)
    try:
        yield connection
    finally:
        await connection.close()


async def declare_queues(channel: aio_pika.Channel) -> None:
    """Ensure all required queues exist (idempotent)."""
    # Input queue
    await channel.declare_queue(QUEUE_TASKS, durable=True)
    # Event queues
    for q in [QUEUE_PROGRESS, QUEUE_COMPLETION, QUEUE_FAILURE]:
        await channel.declare_queue(q, durable=True)


async def publish_event(
    connection: aio_pika.RobustConnection,
    queue_name: str,
    message: Any,
) -> None:
    """Publish a worker event to the given queue."""
    async with connection.channel() as channel:
        body = json.dumps(_to_camel_dict(message), ensure_ascii=False).encode("utf-8")
        await channel.default_exchange.publish(
            aio_pika.Message(
                body=body,
                delivery_mode=aio_pika.DeliveryMode.PERSISTENT,
                content_type="application/json",
            ),
            routing_key=queue_name,
        )


async def publish_progress(
    connection: aio_pika.RobustConnection,
    task: WorkerExecutionTaskContract,
    progress: float,
) -> None:
    msg = WorkerExecutionProgressContract(
        project_id=task.project_id,
        execution_id=task.execution_id,
        execution_node_id=task.execution_node_id,
        lease_id=task.lease_id,
        worker_id=WORKER_ID,
        progress=progress,
    )
    await publish_event(connection, QUEUE_PROGRESS, msg)


async def publish_completion(
    connection: aio_pika.RobustConnection,
    task: WorkerExecutionTaskContract,
    artifacts: list[WorkerExecutionArtifactContract] | None = None,
) -> None:
    msg = WorkerExecutionCompletionContract(
        project_id=task.project_id,
        execution_id=task.execution_id,
        execution_node_id=task.execution_node_id,
        lease_id=task.lease_id,
        worker_id=WORKER_ID,
        artifacts=artifacts or [],
    )
    await publish_event(connection, QUEUE_COMPLETION, msg)


async def publish_failure(
    connection: aio_pika.RobustConnection,
    task: WorkerExecutionTaskContract,
    error_message: str,
) -> None:
    msg = WorkerExecutionFailureContract(
        project_id=task.project_id,
        execution_id=task.execution_id,
        execution_node_id=task.execution_node_id,
        lease_id=task.lease_id,
        worker_id=WORKER_ID,
        error_message=error_message,
    )
    await publish_event(connection, QUEUE_FAILURE, msg)


# ---------------------------------------------------------------------------
# Redis heartbeat
# ---------------------------------------------------------------------------

async def redis_heartbeat(stop_event: asyncio.Event) -> None:
    """Periodically write worker info to Redis with TTL."""
    try:
        import redis.asyncio as aioredis

        r = aioredis.from_url(REDIS_URL)
        while not stop_event.is_set():
            try:
                now = time.time()
                worker_data = json.dumps({
                    "workerId": WORKER_ID,
                    "workerName": WORKER_NAME,
                    "workerKind": "plugin",
                    "workerVersion": WORKER_VERSION,
                    "status": "online",
                    "lastSeenAt": now,
                    "currentTaskCount": 0,
                    "capabilities": CAPABILITIES,
                    "metadata": {"runtime": "python", "pluginKey": PLUGIN_KEY, "machine": os.uname().nodename},
                    "registeredAt": now,
                }, ensure_ascii=False)

                key = f"worker:instance:{WORKER_ID}"
                async with r.pipeline() as pipe:
                    pipe.set(key, worker_data, ex=HEARTBEAT_TTL)
                    pipe.sadd("worker:alive", WORKER_ID)
                    pipe.expire("worker:alive", HEARTBEAT_TTL)
                    await pipe.execute()

                print(f"[heartbeat] Worker {WORKER_ID} refreshed in Redis")
            except Exception as exc:
                print(f"[heartbeat] Redis update failed: {exc}")

            await asyncio.wait_for(
                asyncio.get_event_loop().create_future() if stop_event.is_set()
                else asyncio.sleep(HEARTBEAT_INTERVAL),
                timeout=HEARTBEAT_INTERVAL,
            )
    except ImportError:
        print("[heartbeat] redis-py not installed — skipping Redis registration")


# ---------------------------------------------------------------------------
# Instruction parsing
# ---------------------------------------------------------------------------

def parse_instruction(instruction_json: str) -> dict[str, Any]:
    """Extract the payload from an execution instruction."""
    try:
        instruction = json.loads(instruction_json)
        payload = instruction.get("payload", instruction)
        return payload if isinstance(payload, dict) else {}
    except (json.JSONDecodeError, TypeError):
        return {}


# ---------------------------------------------------------------------------
# File download helper (presigned URL)
# ---------------------------------------------------------------------------

async def download_to_temp(download_url: str, suffix: str = ".mp4") -> str | None:
    """Download file from a presigned URL to a temporary file."""
    import httpx
    try:
        async with httpx.AsyncClient(timeout=300.0) as client:
            response = await client.get(download_url)
            response.raise_for_status()
            tmp = tempfile.NamedTemporaryFile(suffix=suffix, delete=False)
            tmp.write(response.content)
            tmp.close()
            return tmp.name
    except Exception as exc:
        print(f"[download] Failed to download from presigned URL: {exc}")
        return None


async def resolve_source_path(instruction: dict[str, Any], task: WorkerExecutionTaskContract) -> str | None:
    """Resolve source media path: try presigned download URL first, then local path fallback."""
    if task.input_download_url:
        source_path = await download_to_temp(task.input_download_url)
        if source_path:
            return source_path
    # Fallback: direct filesystem path (local dev / docker volume)
    source_path = instruction.get("sourcePath") or instruction.get("storageKey", "")
    if source_path and os.path.isfile(source_path):
        return source_path
    return None


async def upload_file_to_presigned_url(file_path: str, upload_url: str | None, content_type: str = "application/octet-stream") -> bool:
    """Upload a file to a presigned URL. Returns True on success."""
    if not upload_url:
        print(f"[upload] No presigned upload URL provided, skipping upload")
        return False
    import httpx
    try:
        async with httpx.AsyncClient(timeout=600.0) as client:
            with open(file_path, "rb") as f:
                response = await client.put(upload_url, content=f, headers={"Content-Type": content_type})
            response.raise_for_status()
        print(f"[upload] Successfully uploaded {os.path.basename(file_path)}")
        return True
    except Exception as exc:
        print(f"[upload] Failed to upload to presigned URL: {exc}")
        return False


def get_upload_url(task: WorkerExecutionTaskContract, output_key: str = "default") -> str | None:
    """Get the upload URL for a given output key from the task contract."""
    if task.output_upload_urls and output_key in task.output_upload_urls:
        return task.output_upload_urls[output_key]
    if task.output_upload_url:
        return task.output_upload_url
    return None


def get_storage_key(task: WorkerExecutionTaskContract, output_key: str = "default") -> str | None:
    """Get the storage key for a given output key from the task contract."""
    if task.output_storage_keys and output_key in task.output_storage_keys:
        return task.output_storage_keys[output_key]
    if task.output_storage_key:
        return task.output_storage_key
    return None


# ---------------------------------------------------------------------------
# Operation: detect-scenes
# ---------------------------------------------------------------------------

async def handle_detect_scenes(
    connection: aio_pika.RobustConnection,
    task: WorkerExecutionTaskContract,
    instruction: dict[str, Any],
) -> None:
    """Detect scene changes using PySceneDetect or OpenCV fallback."""
    project_id = task.project_id
    node_id = task.execution_node_id

    await publish_progress(connection, task, 10)

    source_path = await resolve_source_path(instruction, task)
    if not source_path:
        print(f"[detect-scenes] No source file available (presigned URL failed, no local path)")
        await publish_progress(connection, task, 50)
        scenes_json = json.dumps({"scenes": [], "sceneCount": 0})
        artifact = WorkerExecutionArtifactContract(
            name=f"scene-detection-{node_id[:8]}.json",
            kind="scene-detection",
            metadata_json=scenes_json,
        )
        await publish_completion(connection, task, artifacts=[artifact])
        return

    threshold = float(instruction.get("threshold", 27.0))
    scenes = await asyncio.to_thread(run_scenedetect, source_path, threshold)
    print(f"[detect-scenes] Found {len(scenes)} scenes in {os.path.basename(source_path)}")

    await publish_progress(connection, task, 90)

    scenes_json = json.dumps({"scenes": scenes, "sceneCount": len(scenes)})
    artifact = WorkerExecutionArtifactContract(
        name=f"scene-detection-{node_id[:8]}.json",
        kind="scene-detection",
        metadata_json=scenes_json,
    )
    await publish_progress(connection, task, 100)
    await publish_completion(connection, task, artifacts=[artifact])


def run_scenedetect(video_path: str, threshold: float = 27.0) -> list[dict[str, Any]]:
    """Run PySceneDetect's ContentDetector (blocking IO)."""
    try:
        from scenedetect import ContentDetector, open_video, SceneManager
    except ImportError:
        print("[scenedetect] PySceneDetect not available, using OpenCV fallback")
        return fallback_scene_detect_cv(video_path, threshold)

    video = open_video(video_path)
    scene_manager = SceneManager()
    scene_manager.add_detector(ContentDetector(threshold=threshold))
    scene_manager.detect_scenes(video)

    scenes = []
    for i, (start, end) in enumerate(scene_manager.get_scene_list()):
        scenes.append({
            "sceneIndex": i + 1,
            "startTime": start.get_seconds(),
            "endTime": end.get_seconds(),
            "startFrame": start.get_frames(),
            "endFrame": end.get_frames(),
        })
    return scenes


def fallback_scene_detect_cv(video_path: str, threshold: float = 27.0) -> list[dict[str, Any]]:
    """Simple scene detection via OpenCV histogram difference."""
    cap = cv2.VideoCapture(video_path)
    scenes: list[dict[str, Any]] = []
    prev_hist: np.ndarray | None = None
    frame_count = 0
    fps = cap.get(cv2.CAP_PROP_FPS)
    scene_start = 0.0
    scene_start_frame = 0

    while True:
        ret, frame = cap.read()
        if not ret:
            break
        frame_count += 1
        gray = cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY)
        hist = cv2.calcHist([gray], [0], None, [256], [0, 256])
        hist = cv2.normalize(hist, hist).flatten()

        if prev_hist is not None:
            diff = cv2.compareHist(prev_hist, hist, cv2.HISTCMP_CHISQR)
            if diff > threshold:
                scene_end = (frame_count - 1) / fps
                scenes.append({
                    "sceneIndex": len(scenes) + 1,
                    "startTime": round(scene_start, 3),
                    "endTime": round(scene_end, 3),
                    "startFrame": scene_start_frame,
                    "endFrame": frame_count - 1,
                })
                scene_start = scene_end
                scene_start_frame = frame_count - 1
        prev_hist = hist

    if frame_count > 0 and (not scenes or scenes[-1]["endFrame"] < frame_count - 1):
        total_duration = frame_count / fps
        scenes.append({
            "sceneIndex": len(scenes) + 1,
            "startTime": round(scene_start, 3),
            "endTime": round(total_duration, 3),
            "startFrame": scene_start_frame,
            "endFrame": frame_count - 1,
        })

    cap.release()
    return scenes


# ---------------------------------------------------------------------------
# Operation: generate-thumbnail
# ---------------------------------------------------------------------------

async def handle_generate_thumbnail(
    connection: aio_pika.RobustConnection,
    task: WorkerExecutionTaskContract,
    instruction: dict[str, Any],
) -> None:
    """Extract a thumbnail frame from the video and upload via presigned URL."""
    node_id = task.execution_node_id

    await publish_progress(connection, task, 10)

    source_path = await resolve_source_path(instruction, task)
    if not source_path:
        msg = f"No source file available for thumbnail (presigned URL failed, no local path)"
        print(f"[thumbnail] {msg}")
        await publish_failure(connection, task, msg)
        return

    time_seconds = float(instruction.get("timeSeconds", 0.0))
    width = int(instruction.get("width", 320))

    output_dir = Path(tempfile.gettempdir()) / "director-plugin" / node_id
    output_dir.mkdir(parents=True, exist_ok=True)
    thumb_path = str(output_dir / "thumbnail.jpg")

    ffmpeg_cmd = [
        "ffmpeg",
        "-y",
        "-ss", str(time_seconds),
        "-i", source_path,
        "-vframes", "1",
        "-vf", f"scale={width}:-1",
        "-q:v", "2",
        thumb_path,
    ]

    await publish_progress(connection, task, 30)

    loop = asyncio.get_event_loop()
    result = await loop.run_in_executor(
        None,
        lambda: subprocess.run(ffmpeg_cmd, capture_output=True, text=True, timeout=120),
    )

    if result.returncode != 0 or not os.path.isfile(thumb_path):
        msg = f"ffmpeg thumbnail extraction failed: {result.stderr}"
        print(f"[thumbnail] {msg}")
        await publish_failure(connection, task, msg)
        return

    await publish_progress(connection, task, 70)

    # Upload thumbnail via presigned URL
    upload_url = get_upload_url(task, "thumbnail")
    storage_key = get_storage_key(task, "thumbnail")
    if upload_url:
        uploaded = await upload_file_to_presigned_url(thumb_path, upload_url, "image/jpeg")
        if not uploaded:
            print(f"[thumbnail] Upload failed, completing with local path fallback")
    elif storage_key:
        print(f"[thumbnail] No upload URL, using storage key as local path: {storage_key}")

    thumb_size = os.path.getsize(thumb_path)
    metadata = json.dumps({
        "sourceTimeSeconds": time_seconds,
        "width": width,
        "contentType": "image/jpeg",
        "fileSize": thumb_size,
        "operationType": "generate-thumbnail",
    })

    artifact = WorkerExecutionArtifactContract(
        name=f"thumbnail-{node_id[:8]}.jpg",
        kind="thumbnail",
        storage_key=storage_key or thumb_path,
        metadata_json=metadata,
    )
    await publish_progress(connection, task, 100)
    await publish_completion(connection, task, artifacts=[artifact])


# ---------------------------------------------------------------------------
# Self-registration with monolith
# ---------------------------------------------------------------------------

async def register_with_monolith(max_retries: int = 5) -> None:
    """Register this plugin with the Director monolith via HTTP API."""
    manifest_path = Path(__file__).parent / "plugin.json"
    if not manifest_path.exists():
        print(f"[registration] plugin.json not found at {manifest_path}, skipping registration")
        return

    manifest = json.loads(manifest_path.read_text())
    payload = {
        "pluginKey": manifest["pluginKey"],
        "description": manifest.get("description"),
        "endpointUrl": manifest.get("endpointUrl", ""),
        "operations": [
            {
                "operationType": op["type"],
                "version": op.get("version", 1),
                "workerCapability": op.get("workerCapability", f"plugin.{manifest['pluginKey']}.{op['type']}"),
                "description": op.get("description"),
                "inputSchemaJson": json.dumps(op.get("inputSchema")) if op.get("inputSchema") else None,
                "outputSchemaJson": json.dumps(op.get("outputSchema")) if op.get("outputSchema") else None,
            }
            for op in manifest.get("operations", [])
        ],
    }

    import httpx

    last_error = ""
    for attempt in range(1, max_retries + 1):
        try:
            async with httpx.AsyncClient(timeout=15.0) as client:
                response = await client.post(
                    f"{MONOLITH_URL}/api/director/registry/plugins",
                    json=payload,
                )
                if response.is_success:
                    print(f"[registration] Successfully registered plugin '{PLUGIN_KEY}' with monolith")
                    return
                last_error = f"HTTP {response.status_code}: {response.text[:200]}"
        except httpx.RequestError as exc:
            last_error = str(exc)

        print(f"[registration] Attempt {attempt}/{max_retries} failed: {last_error}")
        if attempt < max_retries:
            wait = min(5 * (2 ** (attempt - 1)), 60)
            print(f"[registration] Retrying in {wait}s...")
            await asyncio.sleep(wait)

    print(f"[registration] Failed to register after {max_retries} attempts: {last_error}")


# ---------------------------------------------------------------------------
# Main task consumer
# ---------------------------------------------------------------------------

async def process_message(
    connection: aio_pika.RobustConnection,
    message: DeliveredMessage,
) -> None:
    """Process a single task from the plugin queue."""
    async with message.process(ignore_processed=True):
        try:
            data = json.loads(message.body)
        except json.JSONDecodeError as exc:
            print(f"[consumer] Invalid JSON: {exc}")
            return

        task = WorkerExecutionTaskContract.from_json(data)
        instruction = parse_instruction(task.instruction_json)

        try:
            _msg_headers = message.header.properties.headers  # aiormq DeliveredMessage
        except AttributeError:
            _msg_headers = getattr(message, "headers", None)

        with span_for_message(TRACER, _msg_headers,
                              task.operation_type, task.execution_node_id, PLUGIN_KEY):
            LOG.info("op=%s node=%s start", task.operation_type, task.execution_node_id[:8])
            try:
                if task.operation_type == "detect-scenes":
                    await handle_detect_scenes(connection, task, instruction)
                elif task.operation_type == "generate-thumbnail":
                    await handle_generate_thumbnail(connection, task, instruction)
                else:
                    msg = f"Unknown operation: {task.operation_type}"
                    LOG.error("%s", msg)
                    await publish_failure(connection, task, msg)
                    return
                LOG.info("op=%s node=%s done", task.operation_type, task.execution_node_id[:8])
            except Exception as exc:
                LOG.error("op=%s node=%s error: %s", task.operation_type, task.execution_node_id[:8], exc)
                await publish_failure(connection, task, str(exc))


async def main() -> None:
    global TRACER, LOG
    TRACER = init_tracing("media-analyzer")
    LOG = init_logging("media-analyzer")

    stop_event = asyncio.Event()

    def _signal_handler() -> None:
        print("\n[worker] Shutting down...")
        stop_event.set()

    loop = asyncio.get_event_loop()
    loop.add_signal_handler(signal.SIGINT, _signal_handler)
    loop.add_signal_handler(signal.SIGTERM, _signal_handler)

    # Register with monolith before starting consumer
    await register_with_monolith()

    # Start Redis heartbeat in background
    heartbeat_task = asyncio.create_task(redis_heartbeat(stop_event))

    async with rabbitmq_connection() as connection:
        # Create a dedicated channel for publishing
        # (consuming channel is different to avoid blocking)
        async with connection.channel() as channel:
            await declare_queues(channel)
            queue = await channel.declare_queue(QUEUE_TASKS, durable=True)
            print(f"[worker] Listening on {QUEUE_TASKS}...")
            print(f"[worker] Worker ID: {WORKER_ID}")
            print(f"[worker] Capabilities: {CAPABILITIES}")

            async with queue.iterator() as queue_iter:
                async for message in queue_iter:
                    if stop_event.is_set():
                        break
                    await process_message(connection, message)

    heartbeat_task.cancel()
    try:
        await heartbeat_task
    except asyncio.CancelledError:
        pass


# ---------------------------------------------------------------------------
# Entry point
# ---------------------------------------------------------------------------

if __name__ == "__main__":
    asyncio.run(main())
