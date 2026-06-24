import json
from mcp.server.fastmcp import FastMCP
from director_mcp.shared import create_monolith_client

monolith = create_monolith_client()
mcp = FastMCP("director-render")


@mcp.tool()
async def list_executions(project_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.list_executions(project_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def get_execution(project_id: str, execution_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.get_execution(project_id, execution_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def create_execution(project_id: str, patch_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.create_execution(project_id, patch_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def retry_execution(project_id: str, execution_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.retry_execution(project_id, execution_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def run_ready_nodes(project_id: str, execution_id: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.run_ready_execution_nodes(project_id, execution_id, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


if __name__ == "__main__":
    mcp.run()
