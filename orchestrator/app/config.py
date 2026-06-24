from functools import lru_cache

from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_file=".env", env_file_encoding="utf-8", extra="ignore")

    app_name: str = "lcm-ai-orchestrator"
    app_env: str = "development"
    openai_api_key: str | None = None
    openai_model: str = "openai/gpt-4.1-mini"
    openai_smart_model: str = "openai/gpt-4.1"
    openai_vision_model: str | None = None
    openai_base_url: str | None = None
    openai_timeout_seconds: float = 120.0
    # Native composition emits many small ops (clips, camera, titles) ~one per round, then the
    # render trigger — 8 was too few to finish a montage. A full multi-act reel (motion graphics +
    # VLM camera + voiceover per block + clips + transitions + titles + render) needs 40+ ops, so 60.
    openai_max_tool_rounds: int = 60
    monolith_base_url: str = "http://monolith:8080"
    monolith_timeout_seconds: float = 30.0
    service_bearer_token: str | None = None
    # Service identity (Keycloak client_credentials) so the orchestrator's own multi-step builds use a
    # self-refreshing token for monolith calls instead of the user's short-lived access token (which
    # expires mid-run on long reels → 401). When client id+secret are set, this token is preferred.
    oidc_token_url: str = "http://keycloak:8080/realms/loosely-coupled-monolith/protocol/openid-connect/token"
    oidc_client_id: str | None = None
    oidc_client_secret: str | None = None
    chat_db_path: str = "chat.db"


@lru_cache(maxsize=1)
def get_settings() -> Settings:
    return Settings()
