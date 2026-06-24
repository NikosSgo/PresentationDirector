from __future__ import annotations

from typing import Any

from fastapi import APIRouter
from openai import AsyncOpenAI
from pydantic import BaseModel

from app.config import get_settings
from app.edit_command.parser import parse_edit_command

router = APIRouter(prefix="/director/edit-command", tags=["edit-command"])


class AssetContext(BaseModel):
    assetId: str
    name: str
    durationSeconds: float = 0.0


class EditCommandRequest(BaseModel):
    command: str
    assets: list[AssetContext] = []
    currentTimeline: list[dict[str, Any]] = []


class ParsedOperation(BaseModel):
    operationType: str
    payloadJson: str


class EditCommandResponse(BaseModel):
    explanation: str
    operations: list[ParsedOperation]


@router.post("/parse", response_model=EditCommandResponse)
async def parse(req: EditCommandRequest) -> EditCommandResponse:
    settings = get_settings()
    client = AsyncOpenAI(api_key=settings.openai_api_key, base_url=settings.openai_base_url)
    result = await parse_edit_command(
        command=req.command,
        assets=[a.model_dump() for a in req.assets],
        current_timeline=req.currentTimeline,
        openai_client=client,
        model=settings.openai_model,
    )
    return EditCommandResponse(
        explanation=result["explanation"],
        operations=[ParsedOperation(**op) for op in result["operations"]],
    )
