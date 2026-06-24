from fastapi import APIRouter, Request
from pydantic import BaseModel

router = APIRouter()


class ChatMessageOut(BaseModel):
    id: str
    role: str
    kind: str
    text: str
    payload_json: str | None
    created_at: str


class ChatHistoryResponse(BaseModel):
    project_id: str
    conversation_id: str
    messages: list[ChatMessageOut]


class SaveCardMessageRequest(BaseModel):
    text: str
    payload_json: str


def _to_out(m) -> ChatMessageOut:
    return ChatMessageOut(
        id=m.id,
        role=m.role,
        kind=m.kind,
        text=m.text,
        payload_json=m.payload_json,
        created_at=m.created_at.isoformat(),
    )


@router.get("/director/chat/{project_id}", response_model=ChatHistoryResponse)
async def get_chat_history(project_id: str, request: Request) -> ChatHistoryResponse:
    store = request.app.state.chat_store
    conv = await store.get_or_create_conversation(project_id)
    messages = await store.get_messages(conv.id)
    return ChatHistoryResponse(
        project_id=project_id,
        conversation_id=conv.id,
        messages=[_to_out(m) for m in messages],
    )


@router.post("/director/chat/{project_id}/cards", response_model=ChatMessageOut)
async def save_card_message(
    project_id: str, body: SaveCardMessageRequest, request: Request
) -> ChatMessageOut:
    """Save an AI tool result as a card message in the project's chat history."""
    store = request.app.state.chat_store
    conv = await store.get_or_create_conversation(project_id)
    msg = await store.add_message(
        conv.id,
        role="assistant",
        text=body.text,
        kind="card",
        payload_json=body.payload_json,
    )
    return _to_out(msg)


@router.delete("/director/chat/{project_id}")
async def clear_chat(project_id: str, request: Request) -> dict:
    store = request.app.state.chat_store
    cleared = await store.clear_conversation(project_id)
    return {"cleared": cleared, "projectId": project_id}
