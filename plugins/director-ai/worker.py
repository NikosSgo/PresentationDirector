"""director-ai plugin worker — primitive AI capabilities (subtitles, pauses, chapters,
scene analysis, TTS). Planning/decisions live in the orchestrator, not here."""
from __future__ import annotations

import asyncio
import base64
import glob as globlib
import json
import os
import re
import signal
import subprocess
import tempfile
import time
import uuid
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import aio_pika
import httpx

from director_telemetry import init_logging, init_tracing, span_for_message

# Tracer/logger configured in main(); spans join the monolith's trace via the message headers,
# and log lines carry the active trace_id for correlation.
TRACER = None
LOG = None

# ---------------------------------------------------------------------------
# Config
# ---------------------------------------------------------------------------

QUEUE_TASKS      = os.environ.get("QUEUE_TASKS",      "director.plugin.director-ai")
QUEUE_PROGRESS   = os.environ.get("QUEUE_PROGRESS",   "director.event.worker.progress")
QUEUE_COMPLETION = os.environ.get("QUEUE_COMPLETION", "director.event.worker.completion")
QUEUE_FAILURE    = os.environ.get("QUEUE_FAILURE",    "director.event.worker.failure")

RABBITMQ_URL        = os.environ.get("RABBITMQ_URL",        "amqp://guest:guest@localhost:5672")
REDIS_URL           = os.environ.get("REDIS_URL",           "redis://localhost:6379/0")
MONOLITH_URL        = os.environ.get("MONOLITH_URL",        "http://localhost:5118").rstrip("/")
HEARTBEAT_INTERVAL  = int(os.environ.get("HEARTBEAT_INTERVAL", "15"))
HEARTBEAT_TTL       = int(os.environ.get("HEARTBEAT_TTL",      "45"))

OPENAI_API_KEY      = os.environ.get("OPENAI_API_KEY", "")
OPENAI_BASE_URL     = os.environ.get("OPENAI_BASE_URL", "").rstrip("/")
OPENAI_MODEL        = os.environ.get("OPENAI_MODEL", "gpt-4.1-mini")
TRANSCRIBE_BASE_URL = os.environ.get("TRANSCRIBE_BASE_URL", OPENAI_BASE_URL).rstrip("/")
TRANSCRIBE_MODEL    = os.environ.get("TRANSCRIBE_MODEL", "whisper-1")

# Vision (VLM) — provider-agnostic. Provider is "mock" until configured.
VISION_PROVIDER = os.environ.get("VISION_PROVIDER", "mock").lower()   # mock | anthropic | openai
VISION_MODEL    = os.environ.get("VISION_MODEL", "")
VISION_API_KEY  = os.environ.get("VISION_API_KEY", "")
VISION_BASE_URL = os.environ.get("VISION_BASE_URL", "").rstrip("/")

# Text-to-speech (закадровый голос). По умолчанию переиспользует ключ/провайдер VLM
# (polza отдаёт TTS тем же ключом). Бесплатные офлайн-варианты — провайдеры "silero"
# (нейро, лучшее качество для русского) и "espeak" (крайний фолбэк, роботизированный).
TTS_PROVIDER = os.environ.get("TTS_PROVIDER", "polza").lower()  # polza | openai | silero | espeak
TTS_MODEL    = os.environ.get("TTS_MODEL", "elevenlabs/text-to-speech-turbo-2-5")
TTS_VOICE    = os.environ.get("TTS_VOICE", "Rachel")
TTS_API_KEY  = os.environ.get("TTS_API_KEY", VISION_API_KEY)
TTS_BASE_URL = os.environ.get("TTS_BASE_URL", VISION_BASE_URL).rstrip("/")

# Silero TTS — бесплатный офлайн нейро-движок (лучшее качество русского из бесплатных).
# Модель v4_ru скачивается в образ на этапе сборки (см. Dockerfile). Голоса v4_ru:
# aidar, baya, kseniya, xenia, eugene (+ random). По умолчанию — baya (женский, ровный).
SILERO_MODEL_PATH  = os.environ.get("SILERO_MODEL_PATH", "/app/models/v4_ru.pt")
SILERO_VOICE       = os.environ.get("SILERO_VOICE", "baya")
SILERO_SAMPLE_RATE = int(os.environ.get("SILERO_SAMPLE_RATE", "48000"))

PLUGIN_KEY    = "director-ai"
WORKER_ID     = os.environ.get("WORKER_ID", uuid.uuid4().hex)
WORKER_NAME   = os.environ.get("WORKER_NAME", f"director-ai-{WORKER_ID[:8]}")
WORKER_VERSION = "1.0.0"
CAPABILITIES  = [
    "plugin.director-ai.generate-subtitles",
    "plugin.director-ai.detect-pauses",
    "plugin.director-ai.detect-chapters",
    "plugin.director-ai.analyze-scene",
    "plugin.director-ai.synthesize-speech",
]

TRANSCRIPT_CACHE_TTL = 60 * 60 * 24 * 7  # 7 days
MIN_CHAPTER_DURATION = 20.0

# ---------------------------------------------------------------------------
# Contracts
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
                print(f"[heartbeat] {WORKER_ID[:8]} refreshed")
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
# Transcript cache (Redis key shared with media-transform)
# ---------------------------------------------------------------------------

async def _get_transcript_cache(asset_id: str) -> dict[str, Any] | None:
    if not asset_id:
        return None
    try:
        import redis.asyncio as aioredis
        r = aioredis.from_url(REDIS_URL)
        val = await r.get(f"transcript:json:{asset_id}")
        return json.loads(val) if val else None
    except Exception as exc:
        print(f"[transcript-cache] get error: {exc}")
        return None


async def _set_transcript_cache(asset_id: str, transcript: dict[str, Any]) -> None:
    if not asset_id:
        return
    try:
        import redis.asyncio as aioredis
        r = aioredis.from_url(REDIS_URL)
        await r.set(f"transcript:json:{asset_id}",
                    json.dumps(transcript, ensure_ascii=False).encode(),
                    ex=TRANSCRIPT_CACHE_TTL)
    except Exception as exc:
        print(f"[transcript-cache] set error: {exc}")


async def _del_transcript_cache(asset_id: str) -> None:
    if not asset_id:
        return
    try:
        import redis.asyncio as aioredis
        r = aioredis.from_url(REDIS_URL)
        await r.delete(f"transcript:json:{asset_id}")
    except Exception as exc:
        print(f"[transcript-cache] del error: {exc}")

# ---------------------------------------------------------------------------
# Whisper transcription
# ---------------------------------------------------------------------------

def _run_ffmpeg_extract_audio(src: str, dst: str) -> None:
    result = subprocess.run(
        ["ffmpeg", "-y", "-hide_banner", "-loglevel", "error",
         "-i", src, "-vn", "-ac", "1", "-ar", "16000", "-b:a", "96k", dst],
        capture_output=True, text=True, timeout=3600,
    )
    if result.returncode != 0:
        raise RuntimeError(f"ffmpeg extract audio failed: {result.stderr.strip()}")


def _probe_duration(path: str) -> float:
    try:
        out = subprocess.run(
            ["ffprobe", "-v", "error", "-show_entries", "format=duration",
             "-of", "default=noprint_wrappers=1:nokey=1", path],
            capture_output=True, text=True, check=True).stdout.strip()
        return float(out)
    except Exception:
        return 0.0


async def _whisper_transcribe(audio_path: str) -> dict[str, Any]:
    if not OPENAI_API_KEY or not TRANSCRIBE_BASE_URL:
        raise RuntimeError("OPENAI_API_KEY / TRANSCRIBE_BASE_URL not configured")
    with open(audio_path, "rb") as f:
        audio_bytes = f.read()
    multipart = [("file", (os.path.basename(audio_path), audio_bytes, "audio/mpeg"))]
    for key, val in [
        ("model", TRANSCRIBE_MODEL),
        ("response_format", "verbose_json"),
        ("timestamp_granularities[]", "word"),
        ("timestamp_granularities[]", "segment"),
    ]:
        multipart.append((key, (None, val.encode())))
    async with httpx.AsyncClient(timeout=600.0) as client:
        resp = await client.post(
            f"{TRANSCRIBE_BASE_URL}/audio/transcriptions",
            headers={"Authorization": f"Bearer {OPENAI_API_KEY}"},
            files=multipart,
        )
    if resp.status_code >= 400:
        raise RuntimeError(f"Whisper API {resp.status_code}: {resp.text[:300]}")
    return resp.json()


async def get_transcript(asset_id: str, download_url: str | None,
                         transcript_asset_id: str | None = None,
                         project_id: str | None = None,
                         access_token: str | None = None) -> dict[str, Any]:
    """Return transcript dict from Redis cache, monolith asset, or transcribe via Whisper."""
    # Always check Redis cache first (keyed by videoAssetId)
    cached = await _get_transcript_cache(asset_id)
    if cached is not None:
        # Invalidate stale cache: subtitle generation populates cache without word-level timestamps
        if not cached.get("words") and download_url:
            print(f"[transcript] Cache stale (no words), invalidating and re-transcribing {asset_id}")
            await _del_transcript_cache(asset_id)
        else:
            print(f"[transcript] Cache hit for assetId={asset_id}")
            return cached

    # If transcript asset ID is provided, download it from the monolith
    if transcript_asset_id and project_id and access_token:
        print(f"[transcript] Downloading pre-computed transcript from asset {transcript_asset_id}")
        try:
            mono = MonolithClient(access_token)
            content = await mono.get_asset_content(project_id, transcript_asset_id)
            transcript = json.loads(content)
            await _set_transcript_cache(asset_id, transcript)
            return transcript
        except Exception as exc:
            print(f"[transcript] Warning: failed to download transcript asset {transcript_asset_id}: {exc} — falling back to Whisper")

    if not download_url:
        raise RuntimeError(f"No download URL for asset {asset_id} and no cached transcript")

    print(f"[transcript] Transcribing assetId={asset_id}")
    src = tempfile.mktemp(suffix=".webm")
    audio = tempfile.mktemp(suffix=".mp3")
    try:
        async with httpx.AsyncClient(timeout=300.0) as client:
            resp = await client.get(download_url)
            resp.raise_for_status()
        with open(src, "wb") as f:
            f.write(resp.content)

        _run_ffmpeg_extract_audio(src, audio)
        verbose = await _whisper_transcribe(audio)

        raw_segs = verbose.get("segments") or []
        segments = [
            {"start": float(s.get("start", 0)), "end": float(s.get("end", 0)),
             "text": (s.get("text") or "").strip()}
            for s in raw_segs
        ]
        words = [
            {"text": (w.get("word") or w.get("text") or "").strip(),
             "start": float(w.get("start", 0)), "end": float(w.get("end", 0))}
            for w in (verbose.get("words") or [])
        ]
        dur = verbose.get("duration") or _probe_duration(audio)
        transcript = {
            "language": verbose.get("language", "unknown"),
            "durationSeconds": float(dur),
            "segments": segments,
            "words": words,
        }
        await _set_transcript_cache(asset_id, transcript)
        return transcript
    finally:
        for p in [src, audio]:
            try:
                if p and os.path.exists(p):
                    os.remove(p)
            except OSError:
                pass

# ---------------------------------------------------------------------------
# Monolith API client (for patch creation by the worker)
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
                     op_type: str, payload: dict[str, Any]) -> None:
        body = {"operationType": op_type, "operationVersion": 1,
                "pluginKey": None, "payloadJson": json.dumps(payload)}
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
        metadata_json: str = "{}",
    ) -> str:
        """Register a MinIO file as a project asset. Returns the new assetId."""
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
                headers=self._headers())
            r.raise_for_status()
            return r.json()["assetId"]

    async def get_asset_content(self, project_id: str, asset_id: str) -> bytes:
        """Download raw asset content from the monolith."""
        async with httpx.AsyncClient(timeout=120.0) as c:
            r = await c.get(
                f"{MONOLITH_URL}/api/director/projects/{project_id}/assets/{asset_id}",
                headers=self._headers())
            r.raise_for_status()
            return r.content

    async def upload_asset_content(
        self,
        project_id: str,
        name: str,
        filename: str,
        content_type: str,
        data: bytes,
        metadata_json: str = "{}",
    ) -> str:
        """Upload raw bytes as a new project asset (MinIO store + register). Returns assetId.
        Used to persist plugin-produced JSON (e.g. vision-analysis) as a reusable asset so
        downstream plugins can chain by assetId instead of recomputing."""
        files = {"File": (filename, data, content_type)}
        form = {"Name": name, "ContentType": content_type, "MetadataJson": metadata_json}
        # Multipart: only the bearer header — httpx sets the multipart Content-Type/boundary.
        async with httpx.AsyncClient(timeout=120.0) as c:
            r = await c.post(
                f"{MONOLITH_URL}/api/director/projects/{project_id}/assets",
                files=files, data=form,
                headers={"Authorization": f"Bearer {self._token}"})
            r.raise_for_status()
            return r.json()["assetId"]

# ---------------------------------------------------------------------------
# SRT helpers
# ---------------------------------------------------------------------------

def _fmt_ts(s: float) -> str:
    ms = int(round((s % 1) * 1000))
    s = int(s)
    m, s = divmod(s, 60)
    h, m = divmod(m, 60)
    return f"{h:02d}:{m:02d}:{s:02d},{ms:03d}"


def _srt_to_vtt(srt: str) -> str:
    lines = srt.replace("\r\n", "\n").split("\n")
    out = ["WEBVTT", ""]
    for line in lines:
        out.append(line.replace(",", ".") if " --> " in line else line)
    return "\n".join(out)


def _segments_to_srt(segments: list[dict[str, Any]]) -> str:
    lines: list[str] = []
    idx = 1
    for seg in segments:
        text = seg.get("text", "").strip()
        if not text:
            continue
        lines += [str(idx), f"{_fmt_ts(seg.get('start', 0.0))} --> {_fmt_ts(seg.get('end', 0.0))}", text, ""]
        idx += 1
    return "\n".join(lines)

# ---------------------------------------------------------------------------
# Chapter helpers (GPT)
# ---------------------------------------------------------------------------

def _group_segments(segments: list[dict], total_duration: float) -> list[dict]:
    if not segments:
        return [{"startSeconds": 0.0, "endSeconds": total_duration, "text": ""}]
    groups: list[dict] = []
    cur_start = segments[0].get("start", 0.0)
    cur_texts: list[str] = []
    cur_end = cur_start
    for i, seg in enumerate(segments):
        cur_texts.append(seg.get("text", "").strip())
        cur_end = seg.get("end", seg.get("start", cur_end))
        if (cur_end - cur_start) >= MIN_CHAPTER_DURATION and i < len(segments) - 1:
            groups.append({"startSeconds": round(cur_start, 2), "endSeconds": round(cur_end, 2),
                           "text": " ".join(cur_texts).strip()})
            cur_start = segments[i + 1].get("start", cur_end)
            cur_texts = []
            cur_end = cur_start
    if cur_texts:
        groups.append({"startSeconds": round(cur_start, 2), "endSeconds": round(total_duration, 2),
                       "text": " ".join(cur_texts).strip()})
    return groups or [{"startSeconds": 0.0, "endSeconds": total_duration, "text": ""}]


async def _gpt_name_chapters(groups: list[dict]) -> list[str]:
    from openai import AsyncOpenAI
    client = AsyncOpenAI(api_key=OPENAI_API_KEY, base_url=OPENAI_BASE_URL or None, timeout=120.0)
    descriptions = "\n".join(
        f"{i+1}. [{g['startSeconds']:.1f}s–{g['endSeconds']:.1f}s]: {g['text'][:200] or '[no speech]'}"
        for i, g in enumerate(groups))
    system = (
        "You are a video chapter naming assistant. "
        "Return ONLY valid JSON: {\"titles\": [\"title1\", ...]}. "
        "Titles: 2-5 words, specific. Use \"Chapter N\" for empty text. "
        f"Return exactly {len(groups)} titles."
    )
    resp = await client.chat.completions.create(
        model=OPENAI_MODEL, response_format={"type": "json_object"}, temperature=0.4,
        messages=[{"role": "system", "content": system},
                  {"role": "user", "content": f"{len(groups)} chapter(s):\n{descriptions}"}])
    titles: list[str] = json.loads(resp.choices[0].message.content or '{"titles":[]}').get("titles", [])
    while len(titles) < len(groups):
        titles.append(f"Chapter {len(titles) + 1}")
    return titles[:len(groups)]


# ---------------------------------------------------------------------------
# Operation handlers
# ---------------------------------------------------------------------------

async def handle_generate_subtitles(
        conn: aio_pika.RobustConnection,
        task: WorkerExecutionTaskContract,
        instr: dict[str, Any]) -> None:
    project_id          = instr["projectId"]
    asset_id            = instr["assetId"]
    asset_name          = instr.get("assetName", "video")
    access_token        = instr["accessToken"]
    transcript_asset_id = instr.get("transcriptAssetId")

    style_defaults: dict[str, Any] = {
        "fontSize": 22, "fontName": "Arial",
        "primaryColor": "#FFFFFF", "outlineColor": "#000000",
        "outlineWidth": 2, "position": "bottom-center",
        "marginBottom": 30, "bold": False,
    }
    style = {**style_defaults, **instr.get("style", {})}

    await progress(conn, task, 10)
    transcript = await get_transcript(asset_id, task.input_download_url,
                                       transcript_asset_id, project_id, access_token)
    await progress(conn, task, 50)

    segments = transcript.get("segments", [])
    srt = _segments_to_srt(segments)
    if not srt.strip():
        await fail(conn, task, "No speech detected — empty SRT")
        return

    duration      = transcript.get("durationSeconds", 0.0)
    segment_count = len([s for s in segments if s.get("text", "").strip()])

    await progress(conn, task, 60)
    mono = MonolithClient(access_token)
    patch_id = await mono.create_patch(project_id)

    vtt = _srt_to_vtt(srt)

    await mono.add_op(project_id, patch_id, "add-subtitle-track",
                      {"srtContent": srt, "style": style, "mode": "soft"})

    await progress(conn, task, 100)
    await complete(conn, task, [WorkerExecutionArtifactContract(
        name=f"subtitles-plan-{task.execution_node_id[:8]}.json",
        kind="subtitle-plan",
        metadata_json=json.dumps({
            "patchId": patch_id, "srtContent": srt, "vttContent": vtt,
            "segmentCount": segment_count, "durationSeconds": duration,
            "assetName": asset_name, "style": style,
        }, ensure_ascii=False),
    )])


async def handle_detect_pauses(
        conn: aio_pika.RobustConnection,
        task: WorkerExecutionTaskContract,
        instr: dict[str, Any]) -> None:
    project_id          = instr["projectId"]
    asset_id            = instr["assetId"]
    asset_name          = instr.get("assetName", "video")
    access_token        = instr["accessToken"]
    threshold           = float(instr.get("threshold", 0.5))
    transcript_asset_id = instr.get("transcriptAssetId")

    await progress(conn, task, 10)
    transcript = await get_transcript(asset_id, task.input_download_url,
                                       transcript_asset_id, project_id, access_token)
    await progress(conn, task, 50)

    total_duration = transcript.get("durationSeconds", 0.0)
    words = transcript.get("words", [])
    segments = transcript.get("segments", [])

    def _detect_pauses_from_words(ws: list[dict], thr: float) -> list[dict]:
        result: list[dict] = []
        for i in range(len(ws) - 1):
            gap_start = ws[i].get("end", 0.0)
            gap_end   = ws[i + 1].get("start", gap_start)
            gap = gap_end - gap_start
            if gap > thr:
                result.append({"startSeconds": round(gap_start, 3),
                                "endSeconds": round(gap_end, 3),
                                "gapSeconds": round(gap, 3)})
        return result

    def _detect_pauses_from_segments(segs: list[dict], thr: float) -> list[dict]:
        result: list[dict] = []
        for i in range(len(segs) - 1):
            gap_start = segs[i].get("end", 0.0)
            gap_end   = segs[i + 1].get("start", gap_start)
            gap = gap_end - gap_start
            if gap > thr:
                result.append({"startSeconds": round(gap_start, 3),
                                "endSeconds": round(gap_end, 3),
                                "gapSeconds": round(gap, 3)})
        return result

    if words:
        pauses = _detect_pauses_from_words(words, threshold)
        print(f"[detect-pauses] word-level: {len(pauses)} pauses above {threshold}s threshold")
    elif segments:
        pauses = _detect_pauses_from_segments(segments, threshold)
        print(f"[detect-pauses] segment-level fallback: {len(pauses)} pauses above {threshold}s threshold")
    else:
        pauses = []
        print("[detect-pauses] no words or segments found")

    removed = round(sum(p["gapSeconds"] for p in pauses), 3)

    await progress(conn, task, 100)
    await complete(conn, task, [WorkerExecutionArtifactContract(
        name=f"pause-analysis-{task.execution_node_id[:8]}.json",
        kind="pause-analysis",
        metadata_json=json.dumps({
            "assetId": asset_id,
            "assetName": asset_name,
            "totalDuration": total_duration,
            "defaultThreshold": threshold,
            "pauseCount": len(pauses),
            "removedSeconds": removed,
            "pauses": pauses,
            "transcriptWords": words,
            "transcriptSegments": segments,
        }, ensure_ascii=False),
    )])


async def handle_detect_chapters(
        conn: aio_pika.RobustConnection,
        task: WorkerExecutionTaskContract,
        instr: dict[str, Any]) -> None:
    project_id          = instr["projectId"]
    asset_id            = instr["assetId"]
    asset_name          = instr.get("assetName", "video")
    access_token        = instr["accessToken"]
    transcript_asset_id = instr.get("transcriptAssetId")

    await progress(conn, task, 10)
    transcript = await get_transcript(asset_id, task.input_download_url,
                                       transcript_asset_id, project_id, access_token)
    await progress(conn, task, 40)

    segments       = transcript.get("segments", [])
    total_duration = transcript.get("durationSeconds", 0.0)
    groups = _group_segments(segments, total_duration)

    await progress(conn, task, 50)
    titles = await _gpt_name_chapters(groups)
    await progress(conn, task, 70)

    chapters = [{"title": titles[i], "startSeconds": g["startSeconds"],
                 "endSeconds": g["endSeconds"]} for i, g in enumerate(groups)]

    # Produce only — the marker patch is built and submitted by the apply step
    # (frontend ChapterPlanCard), keeping plugins side-effect-free.
    await progress(conn, task, 100)
    await complete(conn, task, [WorkerExecutionArtifactContract(
        name=f"chapters-plan-{task.execution_node_id[:8]}.json",
        kind="chapters-plan",
        metadata_json=json.dumps({
            "chapterCount": len(chapters),
            "totalDuration": total_duration, "assetName": asset_name,
            "chapters": chapters,
        }, ensure_ascii=False),
    )])


# ---------------------------------------------------------------------------
# Vision / scene understanding (analyze-scene)
# ---------------------------------------------------------------------------

_VISION_PROMPT = (
    "You analyse a single video frame for a video editor's smart camera. "
    "Return STRICT JSON only, no prose:\n"
    '{"tags":["screencast"|"talking-head"|"slides"|"has-cursor"|...],'
    '"summary":"one short phrase",'
    '"regions":[{"label":"chat input","kind":"ui.input|ui.panel|ui.button|text|cursor|face|subject|generic",'
    '"bbox":[x,y,w,h],"salience":0.0-1.0,"text":"visible text if any"}]}\n'
    "bbox is normalised 0..1 (x,y = top-left, w,h = size). "
    "List only the few most important regions a video editor would punch-in to. "
    "Order regions by salience descending."
)


def _extract_frames(src_path: str, fps: float, max_frames: int) -> list[tuple[float, str]]:
    """Sample frames at `fps` (frames/sec), downscaled, capped at max_frames.
    Returns [(approxTimeSeconds, jpgPath)]."""
    out_dir = tempfile.mkdtemp(prefix="frames_")
    subprocess.run(
        ["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", src_path,
         "-vf", f"fps={fps},scale=768:-2", "-frames:v", str(max_frames),
         os.path.join(out_dir, "f_%04d.jpg")],
        check=True, capture_output=True,
    )
    files = sorted(globlib.glob(os.path.join(out_dir, "f_*.jpg")))
    return [(round(idx / fps, 3), p) for idx, p in enumerate(files)]


def _parse_vision_json(text: str) -> dict[str, Any]:
    """Tolerant JSON extraction from a model reply."""
    try:
        return json.loads(text)
    except Exception:
        m = re.search(r"\{.*\}", text, re.DOTALL)
        if m:
            try:
                return json.loads(m.group(0))
            except Exception:
                pass
    return {"tags": [], "summary": "", "regions": []}


def _normalize_regions(regions: list[dict[str, Any]]) -> list[dict[str, Any]]:
    """Coerce region bbox to normalised 0..1 floats [x, y, w, h].
    Handles models that return pixels or the 0..1000 convention (e.g. Gemini)."""
    out: list[dict[str, Any]] = []
    for r in regions:
        bb = r.get("bbox")
        if isinstance(bb, (list, tuple)) and len(bb) == 4:
            try:
                vals = [float(v) for v in bb]
                mx = max(abs(v) for v in vals)
                scale = 1.0 if mx <= 1.5 else (1000.0 if mx <= 1100 else mx)
                r = {**r, "bbox": [round(min(1.0, max(0.0, v / scale)), 4) for v in vals]}
            except (TypeError, ValueError):
                pass
        out.append(r)
    return out


def _vision_mock(_img: bytes, _ctx: dict[str, Any]) -> dict[str, Any]:
    # Structurally-valid placeholder so the whole pipeline runs without a VLM key.
    return {
        "tags": ["mock"],
        "summary": "mock analysis (no vision provider configured)",
        "regions": [
            {"label": "frame", "kind": "generic", "bbox": [0.1, 0.1, 0.8, 0.8],
             "salience": 0.5, "text": ""},
        ],
    }


async def _vision_anthropic(img: bytes, _ctx: dict[str, Any]) -> dict[str, Any]:
    b64 = base64.b64encode(img).decode()
    url = (VISION_BASE_URL or "https://api.anthropic.com") + "/v1/messages"
    body = {
        "model": VISION_MODEL or "claude-3-5-sonnet-latest",
        "max_tokens": 1024,
        "messages": [{"role": "user", "content": [
            {"type": "image", "source": {"type": "base64", "media_type": "image/jpeg", "data": b64}},
            {"type": "text", "text": _VISION_PROMPT},
        ]}],
    }
    headers = {"x-api-key": VISION_API_KEY, "anthropic-version": "2023-06-01",
               "content-type": "application/json"}
    async with httpx.AsyncClient(timeout=60.0) as c:
        r = await c.post(url, json=body, headers=headers)
        r.raise_for_status()
        data = r.json()
    text = "".join(blk.get("text", "") for blk in data.get("content", []) if blk.get("type") == "text")
    return _parse_vision_json(text)


async def _vision_openai(img: bytes, _ctx: dict[str, Any]) -> dict[str, Any]:
    b64 = base64.b64encode(img).decode()
    url = (VISION_BASE_URL or "https://api.openai.com/v1") + "/chat/completions"
    body = {
        "model": VISION_MODEL or "gpt-4o-mini",
        "messages": [{"role": "user", "content": [
            {"type": "text", "text": _VISION_PROMPT},
            {"type": "image_url", "image_url": {"url": f"data:image/jpeg;base64,{b64}"}},
        ]}],
        "max_tokens": 1024,
    }
    headers = {"Authorization": f"Bearer {VISION_API_KEY}", "Content-Type": "application/json"}
    async with httpx.AsyncClient(timeout=60.0) as c:
        r = await c.post(url, json=body, headers=headers)
        r.raise_for_status()
        data = r.json()
    text = data["choices"][0]["message"]["content"]
    return _parse_vision_json(text)


async def _vision_analyze_frame(img: bytes, ctx: dict[str, Any]) -> dict[str, Any]:
    try:
        if VISION_PROVIDER == "anthropic" and VISION_API_KEY:
            return await _vision_anthropic(img, ctx)
        if VISION_PROVIDER == "openai" and VISION_API_KEY:
            return await _vision_openai(img, ctx)
    except Exception as exc:  # never fail the whole analysis on one frame
        print(f"[analyze-scene] vision provider error: {exc} — falling back to mock for this frame")
    return _vision_mock(img, ctx)


async def _download_video(task: WorkerExecutionTaskContract, project_id: str,
                          asset_id: str, access_token: str) -> str:
    """Fetch the source video to a temp file (presigned URL if available, else monolith API)."""
    src = tempfile.mktemp(suffix=".mp4")
    if task.input_download_url:
        async with httpx.AsyncClient(timeout=300.0) as c:
            r = await c.get(task.input_download_url)
            r.raise_for_status()
            content = r.content
    else:
        content = await MonolithClient(access_token).get_asset_content(project_id, asset_id)
    with open(src, "wb") as f:
        f.write(content)
    return src


async def _analyze_video_frames(src: str, sample_fps: float, max_frames: int) -> list[dict[str, Any]]:
    """Sample frames and run the VLM on each → list of {t, tags, summary, regions(0..1)}."""
    frames = _extract_frames(src, sample_fps, max_frames)
    print(f"[vision] {len(frames)} frames @ {sample_fps}fps, provider={VISION_PROVIDER}")
    analysed: list[dict[str, Any]] = []
    for t, path in frames:
        with open(path, "rb") as fh:
            res = await _vision_analyze_frame(fh.read(), {"t": t})
        analysed.append({
            "t": t,
            "tags": res.get("tags", []),
            "summary": res.get("summary", ""),
            "regions": _normalize_regions(res.get("regions", [])),
        })
    return analysed


def _build_analysis(asset_id: str, asset_name: str, sample_fps: float,
                    frames: list[dict[str, Any]]) -> dict[str, Any]:
    """The reusable vision-analysis document (also the analyze-scene artifact body)."""
    return {
        "version": 1,
        "assetId": asset_id,
        "assetName": asset_name,
        "sampledFps": sample_fps,
        "frameCount": len(frames),
        "provider": VISION_PROVIDER,
        "frames": frames,
    }


async def _register_analysis_asset(access_token: str, project_id: str, asset_id: str,
                                   asset_name: str, analysis: dict[str, Any]) -> str | None:
    """Persist a vision-analysis document as a reusable project asset. Best-effort:
    returns the new assetId, or None if registration fails (caller still has the data)."""
    try:
        mono = MonolithClient(access_token)
        return await mono.upload_asset_content(
            project_id,
            name=f"Vision analysis — {asset_name}",
            filename=f"vision-analysis-{(asset_id or 'asset')[:8]}.json",
            content_type="application/json",
            data=json.dumps(analysis, ensure_ascii=False).encode(),
            metadata_json=json.dumps({
                "kind": "vision-analysis",
                "sourceAssetId": asset_id,
                "frameCount": analysis.get("frameCount", 0),
            }, ensure_ascii=False),
        )
    except Exception as exc:
        print(f"[vision] register analysis asset failed: {exc}")
        return None


async def _load_analysis_asset(access_token: str, project_id: str,
                               analysis_asset_id: str) -> list[dict[str, Any]] | None:
    """Load a previously-registered vision-analysis asset → its frames, or None on failure."""
    try:
        content = await MonolithClient(access_token).get_asset_content(project_id, analysis_asset_id)
        loaded = json.loads(content)
        frames = loaded.get("frames")
        if isinstance(frames, list):
            print(f"[vision] reused analysis asset {analysis_asset_id}: {len(frames)} frames")
            return frames
    except Exception as exc:
        print(f"[vision] load analysis asset {analysis_asset_id} failed: {exc}")
    return None


async def handle_analyze_scene(
        conn: aio_pika.RobustConnection,
        task: WorkerExecutionTaskContract,
        instr: dict[str, Any]) -> None:
    project_id   = instr["projectId"]
    asset_id     = instr["assetId"]
    asset_name   = instr.get("assetName", "video")
    access_token = instr["accessToken"]
    sample_fps   = float(instr.get("sampleFps", 0.5))
    max_frames   = int(instr.get("maxFrames", 24))

    await progress(conn, task, 10)
    src = await _download_video(task, project_id, asset_id, access_token)
    await progress(conn, task, 30)
    analysed = await _analyze_video_frames(src, sample_fps, max_frames)
    await progress(conn, task, 90)

    analysis = _build_analysis(asset_id, asset_name, sample_fps, analysed)

    # Persist as a reusable asset so the orchestrator (and other consumers) can chain by
    # assetId instead of re-sampling + re-running the VLM.
    analysis_asset_id = await _register_analysis_asset(
        access_token, project_id, asset_id, asset_name, analysis)
    analysis["analysisAssetId"] = analysis_asset_id

    await progress(conn, task, 100)
    await complete(conn, task, [WorkerExecutionArtifactContract(
        name=f"vision-analysis-{task.execution_node_id[:8]}.json",
        kind="vision-analysis",
        metadata_json=json.dumps(analysis, ensure_ascii=False),
    )])


# ---------------------------------------------------------------------------
# synthesize-speech — закадровый голос (TTS) → аудио-ассет
# ---------------------------------------------------------------------------

async def _tts_polza(text: str, voice: str) -> bytes:
    """polza/OpenAI-совместимый TTS. Ответ: JSON {audio: base64-mp3}. Возвращает mp3-байты."""
    if not TTS_API_KEY or not TTS_BASE_URL:
        raise RuntimeError("TTS_API_KEY / TTS_BASE_URL not configured")
    async with httpx.AsyncClient(timeout=120.0) as c:
        r = await c.post(
            f"{TTS_BASE_URL}/audio/speech",
            json={"model": TTS_MODEL, "input": text, "voice": voice},
            headers={"Authorization": f"Bearer {TTS_API_KEY}", "Content-Type": "application/json"})
        if not r.is_success:
            raise RuntimeError(f"TTS {r.status_code}: {r.text[:200]}")
        ct = r.headers.get("content-type", "")
        if "application/json" in ct:
            data = r.json()
            b64 = data.get("audio") or data.get("data")
            if not b64:
                raise RuntimeError(f"TTS: no audio in response: {str(data)[:200]}")
            return base64.b64decode(b64)
        return r.content  # некоторые провайдеры отдают сырой mp3


def _tts_espeak(text: str, voice_lang: str) -> bytes:
    """Бесплатный офлайн TTS через espeak-ng → WAV → mp3 (ffmpeg). voice_lang напр. 'ru'."""
    lang = voice_lang if voice_lang and len(voice_lang) <= 5 else "ru"
    wav = subprocess.run(["espeak-ng", "-v", lang, "--stdout", text],
                         capture_output=True, check=True).stdout
    mp3 = subprocess.run(
        ["ffmpeg", "-hide_banner", "-loglevel", "error", "-i", "pipe:0", "-f", "mp3", "pipe:1"],
        input=wav, capture_output=True, check=True).stdout
    return mp3


def _split_for_tts(text: str, limit: int = 800) -> list[str]:
    """Режет длинный текст на куски ≤ limit символов по границам предложений — у Silero
    есть ограничение на длину входа за один вызов apply_tts."""
    text = " ".join(text.split())
    if len(text) <= limit:
        return [text]
    parts: list[str] = []
    cur = ""
    # дробим по предложениям, сохраняя знаки препинания
    for sent in re.split(r"(?<=[.!?…])\s+", text):
        if not sent:
            continue
        if len(cur) + len(sent) + 1 <= limit:
            cur = f"{cur} {sent}".strip()
        else:
            if cur:
                parts.append(cur)
            # одиночное предложение длиннее лимита — режем по словам
            while len(sent) > limit:
                cut = sent.rfind(" ", 0, limit)
                cut = cut if cut > 0 else limit
                parts.append(sent[:cut].strip())
                sent = sent[cut:].strip()
            cur = sent
    if cur:
        parts.append(cur)
    return parts


_silero_model = None  # ленивая загрузка модели (один раз на процесс)


def _tts_silero(text: str, voice: str) -> bytes:
    """Бесплатный офлайн нейро-TTS (Silero v4_ru). Возвращает mp3-байты.
    Модель грузится один раз и кэшируется в процессе; синтез на CPU, ~реалтайм."""
    import io, wave
    import torch  # noqa: PLC0415 — тяжёлый импорт, только для этого провайдера
    global _silero_model
    if _silero_model is None:
        if not os.path.exists(SILERO_MODEL_PATH):
            raise RuntimeError(f"Silero model not found at {SILERO_MODEL_PATH}")
        torch.set_num_threads(max(1, os.cpu_count() or 1))
        pkg = torch.package.PackageImporter(SILERO_MODEL_PATH)
        _silero_model = pkg.load_pickle("tts_models", "model")
        _silero_model.to(torch.device("cpu"))
    model = _silero_model
    speakers = getattr(model, "speakers", []) or []
    spk = voice if voice in speakers else SILERO_VOICE
    if speakers and spk not in speakers:
        spk = speakers[0]

    pieces = []
    for chunk in _split_for_tts(text):
        audio = model.apply_tts(text=chunk, speaker=spk,
                                sample_rate=SILERO_SAMPLE_RATE,
                                put_accent=True, put_yo=True)
        pieces.append(audio)
    full = torch.cat(pieces) if len(pieces) > 1 else pieces[0]

    pcm = (full.clamp(-1.0, 1.0) * 32767).to(torch.int16).cpu().numpy().tobytes()
    buf = io.BytesIO()
    with wave.open(buf, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SILERO_SAMPLE_RATE)
        w.writeframes(pcm)
    mp3 = subprocess.run(
        ["ffmpeg", "-hide_banner", "-loglevel", "error", "-i", "pipe:0",
         "-codec:a", "libmp3lame", "-q:a", "2", "-f", "mp3", "pipe:1"],
        input=buf.getvalue(), capture_output=True, check=True).stdout
    return mp3


async def handle_synthesize_speech(
        conn: aio_pika.RobustConnection,
        task: WorkerExecutionTaskContract,
        instr: dict[str, Any]) -> None:
    project_id   = instr["projectId"]
    access_token = instr["accessToken"]
    text         = (instr.get("text") or "").strip()
    if not text:
        raise RuntimeError("synthesize-speech: 'text' is required")
    provider = (instr.get("provider") or TTS_PROVIDER).lower()
    voice    = instr.get("voice") or TTS_VOICE
    # Имена ассетов уникальны в проекте — добавляем короткий суффикс, чтобы несколько
    # реплик («Закадровый голос», «VO блок N») не конфликтовали при регистрации.
    name     = f"{instr.get('name') or 'Закадровый голос'} · {task.execution_node_id[:6]}"

    await progress(conn, task, 10)
    if provider in ("silero", "free", "offline", "neural"):
        # Бесплатный нейро-офлайн (лучшее качество русского). Голос Silero — из voice,
        # если он из набора v4_ru (aidar/baya/kseniya/xenia/eugene), иначе SILERO_VOICE.
        audio = await asyncio.to_thread(_tts_silero, text, voice)
        used = "silero"
    elif provider == "espeak":
        audio = await asyncio.to_thread(_tts_espeak, text, instr.get("lang") or "ru")
        used = "espeak"
    else:
        audio = await _tts_polza(text, voice)
        used = provider
    await progress(conn, task, 70)

    # длительность для последующего размещения на таймлайне
    dur = 0.0
    fd, tmp = tempfile.mkstemp(suffix=".mp3")
    try:
        with os.fdopen(fd, "wb") as f:
            f.write(audio)
        dur = _probe_duration(tmp)
    finally:
        try: os.unlink(tmp)
        except OSError: pass

    asset_id = await MonolithClient(access_token).upload_asset_content(
        project_id,
        name=name,
        filename=f"voiceover-{task.execution_node_id[:8]}.mp3",
        content_type="audio/mpeg",
        data=audio,
        metadata_json=json.dumps({
            "kind": "voiceover", "provider": used, "voice": voice,
            "durationSeconds": dur, "text": text[:500],
        }, ensure_ascii=False))

    await progress(conn, task, 100)
    await complete(conn, task, [WorkerExecutionArtifactContract(
        name=f"voiceover-{task.execution_node_id[:8]}.mp3",
        kind="voiceover",
        storage_key=None,
        metadata_json=json.dumps({
            "assetId": asset_id, "provider": used, "voice": voice,
            "durationSeconds": dur, "assetName": name,
        }, ensure_ascii=False))])


# ---------------------------------------------------------------------------
# Dispatcher + main
# ---------------------------------------------------------------------------

HANDLERS = {
    "generate-subtitles": handle_generate_subtitles,
    "detect-pauses":      handle_detect_pauses,
    "detect-chapters":    handle_detect_chapters,
    "analyze-scene":      handle_analyze_scene,
    "synthesize-speech":  handle_synthesize_speech,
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

            # Span continues the monolith's trace (parent from message headers); logs carry trace_id.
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
    TRACER = init_tracing("director-ai")
    LOG = init_logging("director-ai")

    stop = asyncio.Event()
    loop = asyncio.get_event_loop()
    loop.add_signal_handler(signal.SIGINT,  stop.set)
    loop.add_signal_handler(signal.SIGTERM, stop.set)

    await register_with_monolith()
    hb = asyncio.create_task(redis_heartbeat(stop))

    conn = await aio_pika.connect_robust(RABBITMQ_URL)
    semaphore = asyncio.Semaphore(2)  # max 2 concurrent Whisper/LLM jobs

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
