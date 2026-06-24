"""
ChatStore — async SQLite-backed chat persistence for the AI orchestrator.

Each project gets one Conversation. Messages have a role (user/assistant),
a kind (text/card), and an optional payload_json for structured card data.
"""

import json

from sqlalchemy.ext.asyncio import AsyncEngine
from sqlmodel import select
from sqlmodel.ext.asyncio.session import AsyncSession

from app.chat.models import ChatMessage, Conversation


class ChatStore:
    def __init__(self, engine: AsyncEngine) -> None:
        self._engine = engine

    async def get_or_create_conversation(self, project_id: str) -> Conversation:
        async with AsyncSession(self._engine) as session:
            result = await session.exec(
                select(Conversation).where(Conversation.project_id == project_id)
            )
            conv = result.first()
            if conv is None:
                conv = Conversation(project_id=project_id)
                session.add(conv)
                await session.commit()
                await session.refresh(conv)
            return conv

    async def add_message(
        self,
        conversation_id: str,
        role: str,
        text: str,
        kind: str = "text",
        payload_json: str | None = None,
    ) -> ChatMessage:
        async with AsyncSession(self._engine) as session:
            msg = ChatMessage(
                conversation_id=conversation_id,
                role=role,
                kind=kind,
                text=text,
                payload_json=payload_json,
            )
            session.add(msg)
            await session.commit()
            await session.refresh(msg)
            return msg

    async def get_messages(
        self, conversation_id: str, limit: int = 200
    ) -> list[ChatMessage]:
        async with AsyncSession(self._engine) as session:
            result = await session.exec(
                select(ChatMessage)
                .where(ChatMessage.conversation_id == conversation_id)
                .order_by(ChatMessage.created_at)
                .limit(limit)
            )
            return list(result.all())

    async def get_llm_context(
        self, conversation_id: str, max_pairs: int = 15
    ) -> list[dict]:
        """Return recent messages formatted for LLM input (role/content pairs)."""
        messages = await self.get_messages(conversation_id, limit=max_pairs * 2)
        context = []
        for msg in messages:
            if msg.role not in ("user", "assistant"):
                continue
            content = msg.text
            if msg.kind == "card" and msg.payload_json:
                try:
                    payload = json.loads(msg.payload_json)
                    card_type = payload.get("cardType", "card")
                    content = f"[{card_type} result: {msg.text}]"
                except Exception:
                    pass
            context.append({"role": msg.role, "content": content})
        return context

    async def clear_conversation(self, project_id: str) -> bool:
        async with AsyncSession(self._engine) as session:
            result = await session.exec(
                select(Conversation).where(Conversation.project_id == project_id)
            )
            conv = result.first()
            if conv is None:
                return False
            msgs = await session.exec(
                select(ChatMessage).where(ChatMessage.conversation_id == conv.id)
            )
            for msg in msgs.all():
                await session.delete(msg)
            await session.delete(conv)
            await session.commit()
            return True
