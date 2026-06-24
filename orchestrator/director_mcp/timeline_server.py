import json
from mcp.server.fastmcp import FastMCP
from director_mcp.shared import create_monolith_client

monolith = create_monolith_client()
mcp = FastMCP("director-timeline")


@mcp.tool()
async def list_patches(project_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.list_patches(project_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def get_patch(project_id: str, patch_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.get_patch(project_id, patch_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def create_patch(project_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.create_patch(project_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def add_patch_operation(
    project_id: str,
    patch_id: str,
    operation_type: str,
    payload_json: str,
    operation_version: int = 1,
    plugin_key: str | None = None,
    outputs: dict | None = None,
    access_token: str | None = None,
) -> str:
    try:
        result = await monolith.add_patch_operation(
            project_id=project_id,
            patch_id=patch_id,
            access_token=access_token,
            operation_type=operation_type,
            operation_version=operation_version,
            plugin_key=plugin_key,
            payload_json=payload_json,
            outputs=outputs,
        )
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def remove_last_patch_operation(project_id: str, patch_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.remove_last_patch_operation(project_id, patch_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def submit_patch(project_id: str, patch_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.submit_patch(project_id, patch_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def add_clip_to_timeline(
    project_id: str,
    patch_id: str,
    asset_id: str,
    track_index: int = 0,
    source_in_seconds: float = 0,
    duration_seconds: float | None = None,
    access_token: str | None = None,
) -> str:
    try:
        payload = {
            "assetId": asset_id,
            "trackIndex": track_index,
            "sourceInSeconds": source_in_seconds,
        }
        if duration_seconds is not None:
            payload["durationSeconds"] = duration_seconds
        result = await monolith.add_patch_operation(
            project_id=project_id,
            patch_id=patch_id,
            access_token=access_token,
            operation_type="add-asset-to-timeline",
            payload_json=json.dumps(payload),
        )
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def trim_clip(
    project_id: str,
    patch_id: str,
    asset_id: str,
    source_in_seconds: float,
    duration_seconds: float,
    access_token: str | None = None,
) -> str:
    try:
        payload = {
            "assetId": asset_id,
            "sourceInSeconds": source_in_seconds,
            "durationSeconds": duration_seconds,
        }
        result = await monolith.add_patch_operation(
            project_id=project_id,
            patch_id=patch_id,
            access_token=access_token,
            operation_type="trim-clip",
            payload_json=json.dumps(payload),
        )
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def add_transition(
    project_id: str,
    patch_id: str,
    transition_type: str,
    duration_seconds: float,
    access_token: str | None = None,
) -> str:
    try:
        payload = {
            "transitionType": transition_type,
            "durationSeconds": duration_seconds,
        }
        result = await monolith.add_patch_operation(
            project_id=project_id,
            patch_id=patch_id,
            access_token=access_token,
            operation_type="add-transition",
            payload_json=json.dumps(payload),
        )
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def add_keyframe(
    project_id: str,
    patch_id: str,
    clip_id: str,
    time_seconds: float,
    property_name: str,
    value_json: str,
    access_token: str | None = None,
) -> str:
    try:
        payload = {
            "clipId": clip_id,
            "timeSeconds": time_seconds,
            "property": property_name,
            "value": json.loads(value_json),
        }
        result = await monolith.add_patch_operation(
            project_id=project_id,
            patch_id=patch_id,
            access_token=access_token,
            operation_type="add-keyframe",
            payload_json=json.dumps(payload),
        )
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


if __name__ == "__main__":
    mcp.run()
