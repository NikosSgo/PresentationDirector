import json
from mcp.server.fastmcp import FastMCP
from director_mcp.shared import create_monolith_client

monolith = create_monolith_client()
mcp = FastMCP("director-media")


@mcp.tool()
async def get_project(project_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.get_project(project_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def get_project_state(project_id: str, access_token: str | None = None) -> str:
    try:
        project = await monolith.get_project(project_id, access_token)
        assets = await monolith.list_assets(project_id, access_token)
        patches = await monolith.list_patches(project_id, access_token)
        executions = await monolith.list_executions(project_id, access_token)
        return json.dumps({
            "project": project,
            "assets": assets,
            "patches": patches,
            "executions": executions,
        }, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def list_assets(project_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.list_assets(project_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def search_assets(
    project_id: str,
    query: str = "",
    status: str | None = None,
    access_token: str | None = None,
) -> str:
    try:
        assets = await monolith.list_assets(project_id, access_token)
        if not isinstance(assets, list):
            assets = assets.get("assets") if isinstance(assets, dict) else []
        filtered = assets
        if query:
            q = query.lower()
            filtered = [
                a for a in filtered
                if q in (a.get("name", "") or "").lower()
                or q in (a.get("fileName", "") or "").lower()
            ]
        if status:
            filtered = [
                a for a in filtered
                if (a.get("status") or "").lower() == status.lower()
            ]
        return json.dumps(filtered, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


if __name__ == "__main__":
    mcp.run()
