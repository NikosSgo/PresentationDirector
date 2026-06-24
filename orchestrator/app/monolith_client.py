import json
import time
from typing import Any

import httpx

from app.config import Settings


class MonolithApiError(Exception):
    pass


class MonolithClient:
    def __init__(self, settings: Settings) -> None:
        self._settings = settings
        self._client = httpx.AsyncClient(
            base_url=settings.monolith_base_url.rstrip("/"),
            timeout=settings.monolith_timeout_seconds,
        )
        # Cached service token (Keycloak client_credentials): value + unix expiry.
        self._svc_token: str | None = None
        self._svc_token_exp: float = 0.0

    async def close(self) -> None:
        await self._client.aclose()

    async def _service_token(self) -> str | None:
        """Fetch/cache a client_credentials token so long multi-step builds never 401 on an expired
        user token. Refreshes ~30s before expiry. Returns None if no service client is configured."""
        cid = self._settings.oidc_client_id
        secret = self._settings.oidc_client_secret
        if not cid or not secret:
            return None
        if self._svc_token and time.time() < self._svc_token_exp - 30:
            return self._svc_token
        try:
            resp = await self._client.post(
                self._settings.oidc_token_url,
                data={"grant_type": "client_credentials", "client_id": cid, "client_secret": secret},
                headers={"Content-Type": "application/x-www-form-urlencoded"},
            )
            resp.raise_for_status()
            data = resp.json()
            self._svc_token = data["access_token"]
            self._svc_token_exp = time.time() + float(data.get("expires_in", 60))
            return self._svc_token
        except Exception as exc:  # noqa: BLE001 — fall back to caller token on any failure
            print(f"[service-token] fetch failed: {exc}", flush=True)
            return None

    async def get_service_token(self) -> str | None:
        """Public accessor for the cached client_credentials token — so plugin payloads can carry a
        fresh service token for the worker's monolith callbacks (asset registration) on long runs."""
        return await self._service_token()

    async def _auth_headers(self, access_token: str | None) -> dict[str, str]:
        # Prefer the self-refreshing service token (orchestrator acts as a service); fall back to the
        # caller's user token, then a static service_bearer_token.
        token = await self._service_token() or access_token or self._settings.service_bearer_token
        return {"Authorization": f"Bearer {token}"} if token else {}

    async def _get(self, path: str, access_token: str | None) -> Any:
        response = await self._client.get(path, headers=await self._auth_headers(access_token))
        return self._decode_response(response)

    async def _post(self, path: str, access_token: str | None, payload: Any | None = None) -> Any:
        response = await self._client.post(path, json=payload, headers=await self._auth_headers(access_token))
        return self._decode_response(response)

    async def _delete(self, path: str, access_token: str | None) -> Any:
        response = await self._client.delete(path, headers=await self._auth_headers(access_token))
        return self._decode_response(response)

    @staticmethod
    def _decode_response(response: httpx.Response) -> Any:
        if response.status_code == 204:
            return {"status": "ok"}

        if response.is_success:
            if not response.content:
                return {"status": "ok"}
            content_type = response.headers.get("content-type", "")
            if "application/json" in content_type:
                return response.json()
            return {"text": response.text}

        message = response.text.strip()
        if not message:
            message = f"Monolith request failed with status {response.status_code}"
        else:
            try:
                payload = response.json()
                message = json.dumps(payload)
            except json.JSONDecodeError:
                pass
        raise MonolithApiError(message)

    async def get_project(self, project_id: str, access_token: str | None) -> Any:
        return await self._get(f"/api/director/projects/{project_id}", access_token)

    async def list_assets(self, project_id: str, access_token: str | None) -> Any:
        return await self._get(f"/api/director/projects/{project_id}/assets", access_token)

    async def list_patches(self, project_id: str, access_token: str | None) -> Any:
        return await self._get(f"/api/director/projects/{project_id}/patches", access_token)

    async def get_patch(self, project_id: str, patch_id: str, access_token: str | None) -> Any:
        return await self._get(f"/api/director/projects/{project_id}/patches/{patch_id}", access_token)

    async def create_patch(self, project_id: str, access_token: str | None) -> Any:
        return await self._post(f"/api/director/projects/{project_id}/patches", access_token, payload={})

    async def add_patch_operation(
        self,
        project_id: str,
        patch_id: str,
        access_token: str | None,
        operation_type: str,
        payload_json: str,
        operation_version: int = 1,
        plugin_key: str | None = None,
        outputs: dict[str, str] | None = None,
    ) -> Any:
        payload = {
            "operationType": operation_type,
            "operationVersion": operation_version,
            "pluginKey": plugin_key,
            "payloadJson": payload_json,
            "outputs": outputs,
        }
        return await self._post(
            f"/api/director/projects/{project_id}/patches/{patch_id}/operations",
            access_token,
            payload=payload,
        )

    async def remove_last_patch_operation(
        self,
        project_id: str,
        patch_id: str,
        access_token: str | None,
    ) -> Any:
        return await self._delete(
            f"/api/director/projects/{project_id}/patches/{patch_id}/operations/last",
            access_token,
        )

    async def remove_patch_operation(
        self,
        project_id: str,
        patch_id: str,
        patch_operation_id: str,
        access_token: str | None,
    ) -> Any:
        return await self._delete(
            f"/api/director/projects/{project_id}/patches/{patch_id}/operations/{patch_operation_id}",
            access_token,
        )

    async def submit_patch(self, project_id: str, patch_id: str, access_token: str | None) -> Any:
        return await self._post(
            f"/api/director/projects/{project_id}/patches/{patch_id}:submit",
            access_token,
        )

    async def list_executions(self, project_id: str, access_token: str | None) -> Any:
        return await self._get(f"/api/director/projects/{project_id}/executions", access_token)

    async def get_execution(
        self,
        project_id: str,
        execution_id: str,
        access_token: str | None,
    ) -> Any:
        return await self._get(
            f"/api/director/projects/{project_id}/executions/{execution_id}",
            access_token,
        )

    async def create_execution(
        self,
        project_id: str,
        patch_id: str,
        access_token: str | None,
    ) -> Any:
        return await self._post(
            f"/api/director/projects/{project_id}/executions",
            access_token,
            payload={"patchId": patch_id},
        )

    async def retry_execution(
        self,
        project_id: str,
        execution_id: str,
        access_token: str | None,
    ) -> Any:
        return await self._post(
            f"/api/director/projects/{project_id}/executions/{execution_id}:retry",
            access_token,
        )

    async def run_ready_execution_nodes(
        self,
        project_id: str,
        execution_id: str,
        access_token: str | None,
    ) -> Any:
        return await self._post(
            f"/api/director/projects/{project_id}/executions/{execution_id}:run-ready",
            access_token,
        )

    async def list_plugin_operations(self, access_token: str | None) -> Any:
        return await self._get("/api/director/registry/operations", access_token)

    async def get_plugin_details(self, plugin_key: str, access_token: str | None) -> Any:
        return await self._get(
            f"/api/director/registry/plugins/{plugin_key}",
            access_token,
        )

    async def download_execution_artifact_bytes(
        self,
        project_id: str,
        execution_id: str,
        artifact_id: str,
        access_token: str | None,
    ) -> bytes:
        response = await self._client.get(
            f"/api/director/projects/{project_id}/executions/{execution_id}/artifacts/{artifact_id}",
            headers=await self._auth_headers(access_token),
        )
        if not response.is_success:
            raise MonolithApiError(
                f"Artifact download failed with status {response.status_code}: {response.text[:200]}"
            )
        return response.content
