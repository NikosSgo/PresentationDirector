import uuid
from datetime import datetime, timezone

from sqlmodel import Field, SQLModel


class Conversation(SQLModel, table=True):
    id: str = Field(default_factory=lambda: str(uuid.uuid4()), primary_key=True)
    project_id: str = Field(index=True, unique=True)
    created_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))


class ChatMessage(SQLModel, table=True):
    id: str = Field(default_factory=lambda: str(uuid.uuid4()), primary_key=True)
    conversation_id: str = Field(index=True, foreign_key="conversation.id")
    role: str  # "user" | "assistant"
    kind: str = "text"  # "text" | "card"
    text: str = ""
    payload_json: str | None = None
    created_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))
