from datetime import datetime
from typing import Any

from pydantic import BaseModel, ConfigDict, Field


class ChatSender(BaseModel):
    model_config = ConfigDict(populate_by_name=True)

    type: str
    id: str


class ChatGenerateRequest(BaseModel):
    model_config = ConfigDict(populate_by_name=True)

    chat_id: str = Field(alias="chatId")
    message_id: str = Field(alias="messageId")
    text: str
    features: int
    sender: ChatSender
    occurred_at: datetime = Field(alias="occurredAt")


class ChatGenerateResponse(BaseModel):
    model_config = ConfigDict(populate_by_name=True)

    message_text: str = Field(alias="messageText")
    model: str | None = None
    correlation_id: str | None = Field(default=None, alias="correlationId")
    used_tools: list[str] = Field(default_factory=list, alias="usedTools")


class DirectorRespondRequest(BaseModel):
    model_config = ConfigDict(populate_by_name=True)

    project_id: str = Field(alias="projectId")
    prompt: str
    access_token: str | None = Field(default=None, alias="accessToken")
    # The editor's currently-active draft patch. When present the agent edits THIS patch (so its
    # operations appear live on the timeline the user is watching) instead of creating a new one.
    patch_id: str | None = Field(default=None, alias="patchId")
    # Composition mode:
    #   "stepwise" (default) — the agent builds the timeline patch automatically (you watch it
    #       fill on the timeline), but the RENDER is gated for review: you inspect the plan on
    #       the timeline, then approve the render.
    #   "oneshot" — build AND render automatically (give task → get result).
    mode: str = Field(default="stepwise", alias="mode")


class DirectorToolResult(BaseModel):
    model_config = ConfigDict(populate_by_name=True)

    tool: str
    output: Any
    duration_ms: float | None = Field(default=None, alias="durationMs")
    summary: str | None = None


class DirectorAiAction(BaseModel):
    model_config = ConfigDict(populate_by_name=True)

    id: str
    type: str  # read | propose | mutate | observe | ui
    tool: str
    status: str  # pending | running | success | failed | approved | rejected
    summary: str | None = None
    payload_json: str | None = Field(default=None, alias="payloadJson")
    result_json: str | None = Field(default=None, alias="resultJson")
    requires_approval: bool = Field(default=False, alias="requiresApproval")
    duration_ms: float | None = Field(default=None, alias="durationMs")
    occurred_at: str | None = Field(default=None, alias="occurredAt")


class ApprovalRequest(BaseModel):
    model_config = ConfigDict(populate_by_name=True)

    action_id: str = Field(alias="actionId")
    decision: str  # "approved" | "rejected"
    comment: str | None = None


class DirectorRespondResponse(BaseModel):
    model_config = ConfigDict(populate_by_name=True)

    summary: str | None = None
    answer: str
    model: str | None = None
    used_tools: list[str] = Field(default_factory=list, alias="usedTools")
    tool_results: list[DirectorToolResult] = Field(default_factory=list, alias="toolResults")
    actions: list[DirectorAiAction] = Field(default_factory=list)
