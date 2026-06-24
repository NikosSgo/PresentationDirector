"""Pure helpers to shape an OpenAI verbose_json transcription into the
Director `transcript` artifact. No I/O — unit-testable."""
from typing import Any


def _fmt_timecode(seconds: float) -> str:
    s = int(seconds)
    return f"[{s // 60:02d}:{s % 60:02d}]"


def pack_text(segments: list[dict[str, Any]]) -> str:
    """One line per segment: '[mm:ss] text' — compact context for the LLM."""
    return "\n".join(f"{_fmt_timecode(s['start'])} {s['text']}".rstrip() for s in segments)


def build_transcript(verbose: dict[str, Any], fallback_duration: float) -> dict[str, Any]:
    raw_segments = verbose.get("segments") or []
    segments = [
        {"start": float(s.get("start", 0.0)),
         "end": float(s.get("end", 0.0)),
         "text": (s.get("text") or "").strip()}
        for s in raw_segments
    ]
    words = [
        {"text": (w.get("word") or w.get("text") or "").strip(),
         "start": float(w.get("start", 0.0)),
         "end": float(w.get("end", 0.0))}
        for w in (verbose.get("words") or [])
    ]
    duration = verbose.get("duration")
    return {
        "language": verbose.get("language", "unknown"),
        "durationSeconds": float(duration) if duration is not None else float(fallback_duration),
        "words": words,
        "segments": segments,
        "packedText": pack_text(segments),
    }
