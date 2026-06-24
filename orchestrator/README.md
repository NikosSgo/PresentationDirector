# LCM AI Orchestrator

Separate Python service for real LLM-backed chat replies and Director tool calling.

## Stack

- Python 3.12
- FastAPI
- OpenAI Responses API
- httpx
- pydantic-settings

## What it does

- `POST /chat/generate-response`
  - target for the monolith `LlmBridge`
  - generates a plain chat reply from a real model
- `POST /director/respond`
  - runs a Director-oriented tool-calling loop against monolith REST APIs

## Environment

- `OPENAI_API_KEY` - required for real model calls
- `OPENAI_MODEL` - defaults to `openai/gpt-4.1-mini`
- `OPENAI_BASE_URL` - optional, for OpenRouter use `https://openrouter.ai/api/v1`
- `MONOLITH_BASE_URL` - defaults to `http://monolith:8080`
- `SERVICE_BEARER_TOKEN` - optional service token for monolith API calls
- `OPENAI_MAX_TOOL_ROUNDS` - defaults to `8`
- `OPENAI_TIMEOUT_SECONDS` - defaults to `60`

## Run locally

```bash
cd lcm-ai-orchestrator
uv sync
uv run uvicorn app.main:app --host 0.0.0.0 --port 8010 --reload
```

## Contracts

### `POST /chat/generate-response`

```json
{
  "chatId": "00000000-0000-0000-0000-000000000000",
  "messageId": "00000000-0000-0000-0000-000000000000",
  "text": "Help me rewrite this clip description",
  "features": 16,
  "sender": {
    "type": "user",
    "id": "00000000-0000-0000-0000-000000000000"
  },
  "occurredAt": "2026-04-23T10:00:00Z"
}
```

Response:

```json
{
  "messageText": "Short assistant answer",
  "model": "gpt-4.1-mini",
  "correlationId": "00000000-0000-0000-0000-000000000000",
  "usedTools": []
}
```

### `POST /director/respond`

```json
{
  "projectId": "00000000-0000-0000-0000-000000000000",
  "prompt": "Create a patch that trims the first clip to 3 seconds and submit it",
  "accessToken": "optional user bearer token"
}
```

## Notes

- The service is wired into the monolith chat bridge, but `LlmBridge` stays disabled by default until you enable it in config and provide a valid `OPENAI_API_KEY`.
- Director tool calls are designed to reuse the monolith API surface instead of bypassing domain rules or touching the database directly.
- For OpenRouter, this service uses the OpenAI Python SDK in OpenAI-compatible mode with `OPENAI_BASE_URL=https://openrouter.ai/api/v1`.
