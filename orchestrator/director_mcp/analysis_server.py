import json
from mcp.server.fastmcp import FastMCP
from director_mcp.shared import create_monolith_client

monolith = create_monolith_client()
mcp = FastMCP("director-analysis")

_PLUGIN_REQUIRED_TPL = "This feature requires the {plugin_key} plugin. Once installed, it will {description}."


@mcp.tool()
async def list_plugin_operations(access_token: str | None = None) -> str:
    try:
        result = await monolith.list_plugin_operations(access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def get_plugin_details(plugin_key: str, access_token: str | None = None) -> str:
    try:
        result = await monolith.get_plugin_details(plugin_key, access_token)
        return json.dumps(result, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


@mcp.tool()
async def describe_asset(project_id: str, asset_id: str, access_token: str | None = None) -> str:
    try:
        assets = await monolith.list_assets(project_id, access_token)
        asset_list = assets if isinstance(assets, list) else assets.get("assets", [])
        asset = next((a for a in asset_list if str(a.get("assetId", "")) == asset_id or a.get("id") == asset_id), None)
        if asset is None:
            return json.dumps({"error": f"Asset {asset_id} not found in project {project_id}"})
        return json.dumps(asset, default=str)
    except Exception as e:
        return json.dumps({"error": str(e)})


def _plugin_needed(feature: str, plugin_key: str, description: str):
    return json.dumps({
        "status": "plugin_required",
        "feature": feature,
        "plugin_key": plugin_key,
        "message": _PLUGIN_REQUIRED_TPL.format(plugin_key=plugin_key, description=description),
    })


@mcp.tool()
async def transcribe_media(
    project_id: str,
    asset_id: str,
    language: str = "auto",
    access_token: str | None = None,
) -> str:
    return _plugin_needed(
        feature="transcribe_media",
        plugin_key="auto-captions",
        description="transcribe audio to text with timestamps",
    )


@mcp.tool()
async def detect_scenes(
    project_id: str,
    asset_id: str,
    sensitivity: float = 0.5,
    access_token: str | None = None,
) -> str:
    return _plugin_needed(
        feature="detect_scenes",
        plugin_key="scene-detector",
        description="detect scene changes and return split points with thumbnails",
    )


@mcp.tool()
async def analyze_frame(
    project_id: str,
    asset_id: str,
    time_seconds: float,
    analysis_type: str = "color",
    access_token: str | None = None,
) -> str:
    return _plugin_needed(
        feature="analyze_frame",
        plugin_key="media-analyzer",
        description="analyze frames for color histograms, composition, and quality metrics",
    )


@mcp.tool()
async def auto_color(
    project_id: str,
    asset_id: str,
    preset: str = "cinematic",
    access_token: str | None = None,
) -> str:
    return _plugin_needed(
        feature="auto_color",
        plugin_key="color-grader",
        description="apply AI-powered color grading to match the chosen preset",
    )


if __name__ == "__main__":
    mcp.run()
