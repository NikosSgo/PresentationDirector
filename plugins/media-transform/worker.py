import asyncio
import json
import os
import signal
import subprocess
import tempfile
import time
import uuid
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import aio_pika

from director_telemetry import init_logging, init_tracing, span_for_message
from transcript import build_transcript

TRACER = None
LOG = None

QUEUE_TASKS = os.environ.get("QUEUE_TASKS", "director.plugin.media-transform")
QUEUE_PROGRESS = os.environ.get("QUEUE_PROGRESS", "director.event.worker.progress")
QUEUE_COMPLETION = os.environ.get("QUEUE_COMPLETION", "director.event.worker.completion")
QUEUE_FAILURE = os.environ.get("QUEUE_FAILURE", "director.event.worker.failure")

RABBITMQ_URL = os.environ.get("RABBITMQ_URL", "amqp://guest:guest@localhost:5672")
REDIS_URL = os.environ.get("REDIS_URL", "redis://localhost:6379/0")
HEARTBEAT_INTERVAL = int(os.environ.get("HEARTBEAT_INTERVAL", "15"))
HEARTBEAT_TTL = int(os.environ.get("HEARTBEAT_TTL", "45"))

PLUGIN_KEY = "media-transform"
WORKER_ID = os.environ.get("WORKER_ID", str(uuid.uuid4().hex))
WORKER_NAME = os.environ.get("WORKER_NAME", f"media-transform-{WORKER_ID[:8]}")
WORKER_VERSION = os.environ.get("WORKER_VERSION", "1.0.0")

MONOLITH_URL = os.environ.get("MONOLITH_URL", "http://localhost:5118").rstrip("/")

OPENAI_API_KEY = os.environ.get("OPENAI_API_KEY", "")
TRANSCRIBE_BASE_URL = os.environ.get("TRANSCRIBE_BASE_URL", os.environ.get("OPENAI_BASE_URL", "")).rstrip("/")
TRANSCRIBE_MODEL = os.environ.get("TRANSCRIBE_MODEL", "whisper-1")

CAPABILITIES = [
    "plugin.media-transform.compress-video",
    "plugin.media-transform.extract-audio",
    "plugin.media-transform.transcribe-media",
]

TRANSCRIPT_CACHE_TTL = 60 * 60 * 24 * 7  # 7 days


async def _get_cached_transcript_key(asset_id: str) -> str | None:
    if not asset_id:
        return None
    try:
        import redis.asyncio as aioredis
        r = aioredis.from_url(REDIS_URL)
        val = await r.get(f"transcript:v1:{asset_id}")
        return val.decode() if val else None
    except Exception as exc:
        print(f"[transcript-cache] Redis get failed: {exc}")
        return None


async def _set_cached_transcript_key(asset_id: str, storage_key: str) -> None:
    if not asset_id or not storage_key:
        return
    try:
        import redis.asyncio as aioredis
        r = aioredis.from_url(REDIS_URL)
        await r.set(f"transcript:v1:{asset_id}", storage_key.encode(), ex=TRANSCRIPT_CACHE_TTL)
    except Exception as exc:
        print(f"[transcript-cache] Redis set failed: {exc}")


async def _set_transcript_json_cache(asset_id: str, transcript: dict) -> None:
    """Write full transcript JSON to Redis so director-ai worker can reuse it without MinIO."""
    if not asset_id:
        return
    try:
        import redis.asyncio as aioredis
        r = aioredis.from_url(REDIS_URL)
        import json as _json
        await r.set(f"transcript:json:{asset_id}",
                    _json.dumps(transcript, ensure_ascii=False).encode(),
                    ex=TRANSCRIPT_CACHE_TTL)
    except Exception as exc:
        print(f"[transcript-cache] json set failed: {exc}")

OUTPUT_DIR = Path(os.environ.get("OUTPUT_DIR", "/app/output"))
OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

# ---------------------------------------------------------------------------
# Monolith API client
# ---------------------------------------------------------------------------

class MonolithClient:
    def __init__(self, access_token: str) -> None:
        self._token = access_token

    def _headers(self) -> dict[str, str]:
        return {"Authorization": f"Bearer {self._token}", "Content-Type": "application/json"}

    async def register_asset_from_storage(
        self,
        project_id: str,
        name: str,
        original_filename: str,
        content_type: str,
        storage_key: str,
        metadata_json: str = "{}",
    ) -> str:
        """Register a MinIO file as a project asset. Returns the new assetId."""
        import httpx
        body = {
            "name": name,
            "originalFilename": original_filename,
            "contentType": content_type,
            "storageKey": storage_key,
            "metadataJson": metadata_json,
        }
        async with httpx.AsyncClient(timeout=30.0) as c:
            r = await c.post(
                f"{MONOLITH_URL}/api/director/projects/{project_id}/assets:register-from-storage",
                json=body,
                headers=self._headers(),
            )
            r.raise_for_status()
            return r.json()["assetId"]


# ---------------------------------------------------------------------------
# Contracts — must match the Director Execution protobuf / contract layer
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
class WorkerExecutionProgressContract:
    project_id: str = ""
    execution_id: str = ""
    execution_node_id: str = ""
    lease_id: str = ""
    worker_id: str = ""
    progress: float = 0.0

@dataclass
class WorkerExecutionArtifactContract:
    name: str = ""
    kind: str = ""
    storage_key: str | None = None
    metadata_json: str = "{}"

@dataclass
class WorkerExecutionCompletionContract:
    project_id: str = ""
    execution_id: str = ""
    execution_node_id: str = ""
    lease_id: str = ""
    worker_id: str = ""
    artifacts: list[WorkerExecutionArtifactContract] = field(default_factory=list)

@dataclass
class WorkerExecutionFailureContract:
    project_id: str = ""
    execution_id: str = ""
    execution_node_id: str = ""
    lease_id: str = ""
    worker_id: str = ""
    error_message: str = ""


def _to_camel_dict(obj: Any) -> dict[str, Any]:
    """Convert snake_case dataclass fields to camelCase JSON."""
    result = {}
    for field_name in [f.name for f in type(obj).__dataclass_fields__.values()]:
        parts = field_name.split("_")
        camel = parts[0] + "".join(p.capitalize() for p in parts[1:])
        val = getattr(obj, field_name)
        if isinstance(val, list):
            val = [_to_camel_dict(v) if hasattr(v, "__dataclass_fields__") else v for v in val]
        elif hasattr(val, "__dataclass_fields__"):
            val = _to_camel_dict(val)
        elif not isinstance(val, (str, int, float, bool, type(None))):
            val = str(val)
        result[camel] = val
    return result


def parse_task_message(body: bytes) -> WorkerExecutionTaskContract | None:
    try:
        data = json.loads(body.decode("utf-8"))
        return WorkerExecutionTaskContract(
            project_id=data.get("projectId", ""),
            execution_id=data.get("executionId", ""),
            execution_node_id=data.get("executionNodeId", ""),
            lease_id=data.get("leaseId", ""),
            operation_type=data.get("operationType", ""),
            instruction_json=data.get("instructionJson", "{}"),
            input_download_url=data.get("inputDownloadUrl"),
            output_upload_url=data.get("outputUploadUrl"),
            output_storage_key=data.get("outputStorageKey"),
            output_upload_urls=data.get("outputUploadUrls"),
            output_storage_keys=data.get("outputStorageKeys"),
        )
    except (json.JSONDecodeError, UnicodeDecodeError) as exc:
        print(f"[task] Failed to parse message: {exc}")
        return None


# ---------------------------------------------------------------------------
# Event publishing helpers
# ---------------------------------------------------------------------------

async def publish_event(
    connection: aio_pika.RobustConnection,
    queue_name: str,
    message: Any,
) -> None:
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

            try:
                await asyncio.wait_for(stop_event.wait(), timeout=HEARTBEAT_INTERVAL)
                break  # stop_event set — exit loop
            except asyncio.TimeoutError:
                pass  # normal interval expiry
    except ImportError:
        print("[heartbeat] redis-py not installed — skipping Redis registration")


# ---------------------------------------------------------------------------
# Self-registration with monolith
# ---------------------------------------------------------------------------

async def register_with_monolith(max_retries: int = 5) -> None:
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
# Instruction parsing
# ---------------------------------------------------------------------------

def parse_instruction(instruction_json: str) -> dict[str, Any]:
    try:
        instruction = json.loads(instruction_json)
        payload = instruction.get("payload", instruction)
        return payload if isinstance(payload, dict) else {}
    except (json.JSONDecodeError, TypeError):
        return {}


# ---------------------------------------------------------------------------
# ffmpeg helper
# ---------------------------------------------------------------------------

def run_ffmpeg(args: list[str], description: str) -> None:
    print(f"[ffmpeg] {description}")
    print(f"[ffmpeg] {' '.join(args)}")
    result = subprocess.run(
        ["ffmpeg", "-y", "-hide_banner", "-loglevel", "error"] + args,
        capture_output=True, text=True, timeout=3600,
    )
    if result.returncode != 0:
        raise RuntimeError(f"ffmpeg failed for {description}: {result.stderr.strip()}")
    print(f"[ffmpeg] Done: {description}")


def get_media_info(source_path: str) -> dict[str, Any]:
    result = subprocess.run(
        [
            "ffprobe", "-v", "quiet",
            "-print_format", "json",
            "-show_format", "-show_streams",
            source_path,
        ],
        capture_output=True, text=True, timeout=30,
    )
    if result.returncode != 0:
        return {}
    return json.loads(result.stdout)


# ---------------------------------------------------------------------------
# File download / upload helpers (presigned URL)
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
        with open(file_path, "rb") as f:
            data = f.read()
        async with httpx.AsyncClient(timeout=600.0) as client:
            response = await client.put(upload_url, content=data, headers={"Content-Type": content_type})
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
# Operation: compress-video
# ---------------------------------------------------------------------------

async def handle_compress_video(
    connection: aio_pika.RobustConnection,
    task: WorkerExecutionTaskContract,
    instruction: dict[str, Any],
) -> None:
    await publish_progress(connection, task, 10)

    source_path = await resolve_source_path(instruction, task)
    if not source_path:
        await publish_failure(connection, task, "Source file not available (presigned URL failed, no local path)")
        return

    codec = instruction.get("codec", "h264")
    crf = int(instruction.get("crf", 23))
    max_width = int(instruction.get("maxWidth", 1920))

    orig_size = os.path.getsize(source_path)
    filename = Path(source_path).stem
    ext = Path(source_path).suffix
    output_path = str(OUTPUT_DIR / f"{filename}_compressed_{codec}_{crf}_{int(time.time())}{ext}")

    await publish_progress(connection, task, 30)

    codec_map = {"h264": "libx264", "h265": "libx265"}
    codec_name = codec_map.get(codec, "libx264")

    # Build ffmpeg filter for scaling
    vf = f"scale='min({max_width},iw)':min'(trunc(ow/2)*2)':force_original_aspect_ratio=decrease" if max_width else ""

    ffmpeg_args = [
        "-i", source_path,
        "-c:v", codec_name,
        "-crf", str(crf),
        "-preset", "medium",
        "-c:a", "aac", "-b:a", "128k",
    ]
    if vf:
        ffmpeg_args += ["-vf", vf]
    ffmpeg_args.append(output_path)

    await publish_progress(connection, task, 50)

    try:
        run_ffmpeg(ffmpeg_args, f"compress-video {codec} crf={crf} maxWidth={max_width}")
    except (subprocess.TimeoutExpired, RuntimeError) as exc:
        await publish_failure(connection, task, str(exc))
        return

    if not os.path.isfile(output_path):
        await publish_failure(connection, task, "Compressed output not created")
        return

    new_size = os.path.getsize(output_path)

    # Get output dimensions
    info = get_media_info(output_path)
    stream = next((s for s in info.get("streams", []) if s.get("codec_type") == "video"), {})
    width = stream.get("width", 0)
    height = stream.get("height", 0)

    # Upload compressed file via presigned URL
    upload_url = get_upload_url(task, "default")
    storage_key = get_storage_key(task, "default")
    if upload_url:
        await upload_file_to_presigned_url(output_path, upload_url)

    meta = json.dumps({
        "fileSize": new_size,
        "originalSize": orig_size,
        "compressionRatio": round(orig_size / new_size, 2) if new_size > 0 else 0,
        "codec": codec,
        "width": width,
        "height": height,
        "crf": crf,
    })

    artifact = WorkerExecutionArtifactContract(
        name=f"compress-video-{time.strftime('%Y%m%d%H%M%S')}.mp4",
        kind="compress-video",
        storage_key=storage_key or output_path,
        metadata_json=meta,
    )

    await publish_progress(connection, task, 100)
    await publish_completion(connection, task, artifacts=[artifact])


# ---------------------------------------------------------------------------
# Operation: extract-audio
# ---------------------------------------------------------------------------

async def handle_extract_audio(
    connection: aio_pika.RobustConnection,
    task: WorkerExecutionTaskContract,
    instruction: dict[str, Any],
) -> None:
    await publish_progress(connection, task, 10)

    source_path = await resolve_source_path(instruction, task)
    if not source_path:
        await publish_failure(connection, task, "Source file not available (presigned URL failed, no local path)")
        return

    audio_format = instruction.get("format", "mp3")

    fmt_ext = {"mp3": "mp3", "wav": "wav", "aac": "aac"}
    ext = fmt_ext.get(audio_format, "mp3")

    filename = Path(source_path).stem
    output_path = str(OUTPUT_DIR / f"{filename}_audio_{audio_format}_{int(time.time())}.{ext}")

    await publish_progress(connection, task, 30)

    codec_map = {"mp3": "libmp3lame", "wav": "pcm_s16le", "aac": "aac"}
    audio_codec = codec_map.get(audio_format, "libmp3lame")

    ffmpeg_args = [
        "-i", source_path,
        "-vn",
        "-c:a", audio_codec,
    ]
    if audio_format != "wav":
        ffmpeg_args += ["-b:a", "192k"]
    ffmpeg_args.append(output_path)

    await publish_progress(connection, task, 50)

    try:
        run_ffmpeg(ffmpeg_args, f"extract-audio {audio_format}")
    except (subprocess.TimeoutExpired, RuntimeError) as exc:
        await publish_failure(connection, task, str(exc))
        return

    if not os.path.isfile(output_path):
        await publish_failure(connection, task, "Audio extraction output not created")
        return

    file_size = os.path.getsize(output_path)

    # Get media info for duration and sample rate
    info = get_media_info(source_path)
    format_info = info.get("format", {})
    stream = next((s for s in info.get("streams", []) if s.get("codec_type") == "audio"), {})

    duration = float(format_info.get("duration", 0))
    sample_rate = int(stream.get("sample_rate", 0)) if stream.get("sample_rate") else 0

    # Upload audio file via presigned URL
    upload_url = get_upload_url(task, "default")
    storage_key = get_storage_key(task, "default")
    if upload_url:
        await upload_file_to_presigned_url(output_path, upload_url)

    meta = json.dumps({
        "duration": duration,
        "format": audio_format,
        "sampleRate": sample_rate,
        "fileSize": file_size,
    })

    artifact = WorkerExecutionArtifactContract(
        name=f"extract-audio-{time.strftime('%Y%m%d%H%M%S')}.{ext}",
        kind="extract-audio",
        storage_key=storage_key or output_path,
        metadata_json=meta,
    )

    await publish_progress(connection, task, 100)
    await publish_completion(connection, task, artifacts=[artifact])


# ---------------------------------------------------------------------------
# Operation: transcribe-media
# ---------------------------------------------------------------------------

async def handle_transcribe_media(
    connection: aio_pika.RobustConnection,
    task: WorkerExecutionTaskContract,
    instruction: dict[str, Any],
) -> None:
    await publish_progress(connection, task, 5)

    asset_id = instruction.get("assetId", "")
    project_id = instruction.get("projectId", "")
    access_token = instruction.get("accessToken", "")

    # Cache hit: skip Whisper, return existing storage_key
    cached_key = await _get_cached_transcript_key(asset_id)
    if cached_key:
        print(f"[transcribe] Cache hit for assetId={asset_id}")
        artifact = WorkerExecutionArtifactContract(
            name=f"transcript-{task.execution_node_id[:8]}.json",
            kind="transcript",
            storage_key=cached_key,
            metadata_json=json.dumps({"fromCache": True}),
        )
        await publish_progress(connection, task, 100)
        await publish_completion(connection, task, artifacts=[artifact])
        return

    source_path = await resolve_source_path(instruction, task)
    if not source_path:
        await publish_failure(connection, task, "Source file not available for transcribe-media")
        return

    audio_path = os.path.join(tempfile.gettempdir(), f"asr_{uuid.uuid4().hex}.mp3")
    try:
        run_ffmpeg(["-i", source_path, "-vn", "-ac", "1", "-ar", "16000", "-b:a", "96k", audio_path],
                   "transcribe-media: extract audio")
        await publish_progress(connection, task, 35)

        language = instruction.get("language")
        verbose = await _transcribe_audio(audio_path, language)
        await publish_progress(connection, task, 75)

        transcript = build_transcript(verbose, fallback_duration=_probe_duration(audio_path))

        upload_url = get_upload_url(task, "default")
        storage_key = get_storage_key(task, "default")

        if upload_url and storage_key:
            transcript_bytes = json.dumps(transcript, ensure_ascii=False).encode("utf-8")
            tmp_json = os.path.join(tempfile.gettempdir(), f"transcript_{uuid.uuid4().hex}.json")
            uploaded = False
            try:
                with open(tmp_json, "wb") as f:
                    f.write(transcript_bytes)
                uploaded = await upload_file_to_presigned_url(tmp_json, upload_url, content_type="application/json")
            finally:
                try:
                    os.remove(tmp_json)
                except OSError:
                    pass
            if uploaded:
                await _set_cached_transcript_key(asset_id, storage_key)
                await _set_transcript_json_cache(asset_id, transcript)

                # Register transcript as a project asset if projectId/accessToken provided
                transcript_asset_id: str | None = None
                if project_id and access_token:
                    try:
                        mono = MonolithClient(access_token)
                        transcript_asset_id = await mono.register_asset_from_storage(
                            project_id=project_id,
                            name=f"transcript-{asset_id[:8]}",
                            original_filename=f"transcript-{task.execution_node_id[:8]}.json",
                            content_type="application/json",
                            storage_key=storage_key,
                            metadata_json=json.dumps({"kind": "transcript", "sourceVideoAssetId": asset_id}),
                        )
                        print(f"[transcribe] Registered transcript asset: {transcript_asset_id}")
                    except Exception as exc:
                        print(f"[transcribe] Warning: failed to register transcript asset: {exc}")
                        transcript_asset_id = None
            else:
                storage_key = None
                transcript_asset_id = None
        else:
            storage_key = None
            transcript_asset_id = None
            print("[transcribe] No presigned upload URL — storing transcript inline in metadata_json (local dev fallback)")

        meta_dict: dict[str, Any] = {
            "duration": transcript.get("duration", 0.0),
            "wordCount": len(transcript.get("words", [])),
            "segmentCount": len(transcript.get("segments", [])),
            "fromCache": False,
            "contentType": "application/json",
        }
        if transcript_asset_id:
            meta_dict["transcriptAssetId"] = transcript_asset_id
        meta = json.dumps(meta_dict)

        artifact = WorkerExecutionArtifactContract(
            name=f"transcript-{task.execution_node_id[:8]}.json",
            kind="transcript",
            storage_key=storage_key,
            metadata_json=meta if storage_key else json.dumps(transcript, ensure_ascii=False),
        )
        await publish_progress(connection, task, 100)
        await publish_completion(connection, task, artifacts=[artifact])
    finally:
        cleanup = [audio_path]
        if source_path and os.path.commonpath(
                [os.path.abspath(source_path), tempfile.gettempdir()]) == tempfile.gettempdir():
            cleanup.append(source_path)
        for p in cleanup:
            try:
                if p and os.path.exists(p):
                    os.remove(p)
            except OSError:
                pass


async def _transcribe_audio(audio_path: str, language: str | None) -> dict[str, Any]:
    import httpx
    if not OPENAI_API_KEY or not TRANSCRIBE_BASE_URL:
        raise RuntimeError("OPENAI_API_KEY/base URL not configured for transcribe-media")
    # List of tuples so the repeated timestamp_granularities[] field is sent twice.
    data = [
        ("model", TRANSCRIBE_MODEL),
        ("response_format", "verbose_json"),
        ("timestamp_granularities[]", "word"),
        ("timestamp_granularities[]", "segment"),
    ]
    if language:
        data.append(("language", language))
    # httpx 0.28 rejects data=list-of-tuples with AsyncClient; encode everything as multipart files.
    audio_bytes = open(audio_path, "rb").read()
    multipart = [("file", (os.path.basename(audio_path), audio_bytes, "audio/mpeg"))]
    for key, val in data:
        multipart.append((key, (None, val.encode() if isinstance(val, str) else val)))
    async with httpx.AsyncClient(timeout=600.0) as client:
        resp = await client.post(
            f"{TRANSCRIBE_BASE_URL}/audio/transcriptions",
            headers={"Authorization": f"Bearer {OPENAI_API_KEY}"},
            files=multipart,
        )
    if resp.status_code >= 400:
        raise RuntimeError(f"transcription API {resp.status_code}: {resp.text[:500]}")
    return resp.json()


def _probe_duration(path: str) -> float:
    try:
        out = subprocess.run(
            ["ffprobe", "-v", "error", "-show_entries", "format=duration",
             "-of", "default=noprint_wrappers=1:nokey=1", path],
            capture_output=True, text=True, check=True).stdout.strip()
        return float(out)
    except Exception:
        return 0.0


# ---------------------------------------------------------------------------
# Task dispatcher
# ---------------------------------------------------------------------------

OPERATION_HANDLERS: dict[str, Any] = {
    "compress-video": handle_compress_video,
    "extract-audio": handle_extract_audio,
    "transcribe-media": handle_transcribe_media,
}


async def process_message(
    connection: aio_pika.RobustConnection,
    message: aio_pika.Message,
) -> None:
    async with message.process():
        task = parse_task_message(message.body)
        if task is None:
            print("[worker] Skipping unparseable message")
            return

        instruction_raw = parse_instruction(task.instruction_json)

        handler = OPERATION_HANDLERS.get(task.operation_type)
        if handler is None:
            await publish_failure(connection, task, f"Unknown operation: {task.operation_type}")
            return

        with span_for_message(TRACER, getattr(message, "headers", None),
                              task.operation_type, task.execution_node_id, PLUGIN_KEY):
            LOG.info("op=%s node=%s start", task.operation_type, task.execution_node_id[:8])
            try:
                await handler(connection, task, instruction_raw)
                LOG.info("op=%s node=%s done", task.operation_type, task.execution_node_id[:8])
            except Exception as exc:
                LOG.error("op=%s node=%s error: %s", task.operation_type, task.execution_node_id[:8], exc)
                await publish_failure(connection, task, str(exc))


# ---------------------------------------------------------------------------
# RabbitMQ connection lifecycle
# ---------------------------------------------------------------------------

async def rabbitmq_connection():
    return await aio_pika.connect_robust(RABBITMQ_URL)


async def declare_queues(channel: aio_pika.Channel) -> None:
    for name in [QUEUE_TASKS]:
        queue = await channel.declare_queue(name, durable=True)
        print(f"[worker] Queue declared: {queue.name}")


# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------

async def _bounded_process(
    semaphore: asyncio.Semaphore,
    connection: aio_pika.RobustConnection,
    message: aio_pika.Message,
) -> None:
    async with semaphore:
        await process_message(connection, message)


async def main() -> None:
    global TRACER, LOG
    TRACER = init_tracing("media-transform")
    LOG = init_logging("media-transform")

    stop_event = asyncio.Event()

    def _signal_handler() -> None:
        print("\n[worker] Shutting down...")
        stop_event.set()

    loop = asyncio.get_event_loop()
    loop.add_signal_handler(signal.SIGINT, _signal_handler)
    loop.add_signal_handler(signal.SIGTERM, _signal_handler)

    await register_with_monolith()

    heartbeat_task = asyncio.create_task(redis_heartbeat(stop_event))

    connection = await rabbitmq_connection()
    async with connection:
        async with connection.channel() as channel:
            await declare_queues(channel)
            queue = await channel.declare_queue(QUEUE_TASKS, durable=True)
            print(f"[worker] Listening on {QUEUE_TASKS}...")
            print(f"[worker] Worker ID: {WORKER_ID}")
            print(f"[worker] Capabilities: {CAPABILITIES}")

            semaphore = asyncio.Semaphore(4)
            tasks: set[asyncio.Task] = set()

            async with queue.iterator() as queue_iter:
                async for message in queue_iter:
                    if stop_event.is_set():
                        break
                    task = asyncio.create_task(_bounded_process(semaphore, connection, message))
                    tasks.add(task)
                    task.add_done_callback(tasks.discard)

            if tasks:
                await asyncio.gather(*tasks, return_exceptions=True)

    heartbeat_task.cancel()
    try:
        await heartbeat_task
    except asyncio.CancelledError:
        pass


if __name__ == "__main__":
    asyncio.run(main())
