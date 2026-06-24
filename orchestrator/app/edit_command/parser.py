from __future__ import annotations

import json
from typing import Any

from openai import AsyncOpenAI

SYSTEM_PROMPT = """\
You are a video editing AI. The user gives a natural language editing command.
You have the current timeline state and available assets.
Return ONLY valid JSON matching this schema:
{
  "explanation": "what you will do, in user's language (1-2 sentences)",
  "operations": [
    {
      "operationType": "string",
      "payloadJson": "string (JSON-encoded payload object)"
    }
  ]
}

Available operation types and their payload fields:
- add-track: {trackId, kind ("video"|"audio"), index}
- add-asset-to-timeline: {assetId, trackId, trackIndex, startSeconds, sourceInSeconds, durationSeconds}
- trim-clip: {assetId, sourceInSeconds, durationSeconds}
- render-preview: {format: "mp4", preset: "preview"}
- export-video: {format: "mp4", preset: "h264"}

Rules:
- Track IDs use the pattern "track-0", "track-1", etc.
- trackIndex matches the index in add-track.
- If the command asks to create a highlight/montage, produce add-track + one add-asset-to-timeline per clip + export-video.
- If the user says "first clip" or "второй клип" refer to the clips in the order they appear in currentTimeline.
- If no clips are on the timeline yet, use the first available asset.
- durationSeconds must be > 0 and <= asset total duration.
- Do not invent asset IDs — only use IDs from the provided assets list.
- Do NOT include any text outside the JSON object.
"""


async def parse_edit_command(
    command: str,
    assets: list[dict[str, Any]],
    current_timeline: list[dict[str, Any]],
    openai_client: AsyncOpenAI,
    model: str,
) -> dict[str, Any]:
    assets_text = "\n".join(
        f"- {a['name']} (id={a['assetId']}, duration={a.get('durationSeconds', 0):.1f}s)"
        for a in assets
    )
    timeline_text = json.dumps(current_timeline, ensure_ascii=False, indent=2) if current_timeline else "[]"

    user_message = (
        f"User command: {command}\n\n"
        f"Available assets:\n{assets_text}\n\n"
        f"Current timeline operations:\n{timeline_text}"
    )

    response = await openai_client.chat.completions.create(
        model=model,
        response_format={"type": "json_object"},
        messages=[
            {"role": "system", "content": SYSTEM_PROMPT},
            {"role": "user", "content": user_message},
        ],
        temperature=0.2,
    )

    raw = response.choices[0].message.content or "{}"
    result = json.loads(raw)

    operations = []
    for op in result.get("operations", []):
        op_type = op.get("operationType", "")
        payload = op.get("payloadJson", "{}")
        if isinstance(payload, dict):
            payload = json.dumps(payload)
        if op_type:
            operations.append({"operationType": op_type, "payloadJson": payload})

    return {
        "explanation": result.get("explanation", ""),
        "operations": operations,
    }
