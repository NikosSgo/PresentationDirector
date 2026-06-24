import json
from typing import Any

from mcp.server.fastmcp import FastMCP
from director_mcp.shared import create_monolith_client

monolith = create_monolith_client()
mcp = FastMCP("director-plugin-bridge")


def _to_tool_name(operation_type: str) -> str:
    return "plugin_" + operation_type.replace("-", "_")


def _from_tool_name(tool_name: str) -> str:
    return tool_name[len("plugin_"):].replace("_", "-")


@mcp.tool()
async def list_plugin_tools(access_token: str | None = None) -> str:
    """Discover all available plugin tools registered in the Director plugin registry."""
    try:
        operations = await monolith.list_plugin_operations(access_token)
        if isinstance(operations, dict) and "operations" in operations:
            operations = operations["operations"]
        return json.dumps(list(operations) if isinstance(operations, (list, tuple)) else [], default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def call_plugin_operation(
    project_id: str,
    patch_id: str,
    operation_type: str,
    payload_json: str,
    operation_version: int = 1,
    plugin_key: str | None = None,
    access_token: str | None = None,
) -> str:
    """Call a plugin operation by adding it as a patch operation.

    Use `list_plugin_tools` first to discover available operation types and their schemas.
    The `operation_type` should be the plugin's operation type (e.g., 'transcribe-media', 'detect-scenes').
    The `payload_json` should match the operation's input schema.
    """
    try:
        result = await monolith.add_patch_operation(
            project_id=project_id,
            patch_id=patch_id,
            access_token=access_token,
            operation_type=operation_type,
            operation_version=operation_version,
            plugin_key=plugin_key,
            payload_json=payload_json,
        )
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


def _build_tool_def(operation: dict[str, Any]) -> dict[str, Any]:
    op_type = operation.get("operationType", "")
    input_schema = operation.get("inputSchemaJson", "{}")
    try:
        schema = json.loads(input_schema) if isinstance(input_schema, str) else input_schema
    except (json.JSONDecodeError, TypeError):
        schema = {}

    properties: dict[str, Any] = {
        "project_id": {"type": "string", "description": "Director project ID"},
        "patch_id": {"type": "string", "description": "Target patch ID"},
    }
    required = ["project_id", "patch_id"]

    if isinstance(schema, dict) and "properties" in schema:
        for prop_name, prop_schema in schema["properties"].items():
            param_name = prop_name[0].lower() + prop_name[1:] if prop_name else prop_name
            js_type = prop_schema.get("type", "string")
            properties[param_name] = {
                "type": js_type if js_type != "integer" else "number",
                "description": prop_schema.get("description", f"Parameter {param_name}"),
            }
        req = schema.get("required", [])
        for r in req:
            r_key = r[0].lower() + r[1:] if r else r
            if r_key in properties:
                required.append(r_key)

    return {
        "type": "function",
        "name": _to_tool_name(op_type),
        "description": operation.get("description", f"Plugin operation: {op_type}"),
        "parameters": {
            "type": "object",
            "properties": properties,
            "required": required,
            "additionalProperties": False,
        },
    }


@mcp.tool()
async def get_dynamic_tool_definitions(access_token: str | None = None) -> str:
    """Get dynamic MCP tool definitions for all registered plugin operations.

    Returns a JSON array of function definitions compatible with OpenAI/Anthropic function calling.
    Use this to dynamically extend the AI agent's available tools with plugin capabilities.
    """
    try:
        operations = await monolith.list_plugin_operations(access_token)
        if isinstance(operations, dict) and "operations" in operations:
            operations = operations["operations"]
        if not isinstance(operations, (list, tuple)):
            return json.dumps([])
        definitions = [_build_tool_def(op) for op in operations]
        return json.dumps(definitions, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


if __name__ == "__main__":
    mcp.run()
