import json
from typing import Any

from app.monolith_client import MonolithClient, MonolithApiError

# Shared system prompt for the Director agent — used by BOTH agent loops (run_agent_loop and
# openai_runtime.generate_director_response) so they don't diverge. Teaches NATIVE composition
# on the real patch (the patch IS the editable timeline), with the high-level operation vocabulary.
DIRECTOR_INSTRUCTIONS = (
    "ACT, don't chat. When the user asks to build/assemble/create/edit a montage or video, you MUST "
    "carry it out NOW by calling tools (create_patch → add_patch_operation for each clip/camera/title "
    "→ render). Do NOT merely list what you can do, summarize the operations, or ask what they want — "
    "execute the request. Read project state ONCE, then build. Only ask a question if the request is "
    "truly impossible to act on.\n\n"
    "EXECUTION DISCIPLINE (critical — avoid loops):\n"
    "• Call get_project_state EXACTLY ONCE at the very start. Call list_assets only ONCE more right "
    "after you create assets (motion-graphic/voiceover) to learn their assetIds. Do NOT re-read state "
    "repeatedly.\n"
    "• Every add_patch_operation you already issued is visible in this conversation with its result "
    "(it returns {operationId, operationCount}). TRUST those results — the operation landed. NEVER "
    "repeat an operation you already did, and NEVER re-add an asset you already placed.\n"
    "• Build strictly forward block-by-block: place block 1 fully, then block 2, … Do not revisit a "
    "finished block. Apply set-clip-speed AT MOST ONCE per clip (use the operationId returned by that "
    "clip's add-asset-to-timeline as targetOperationId).\n"
    "• When all blocks + titles + transitions are placed: in ONESHOT add a render-preview op and run "
    "the render; in STEPWISE stop. Then output ONE short final text summary and STOP calling tools.\n"
    "• CRITICAL — GENERATING ASSETS IS ONLY HALF THE JOB. analyze-scene / synthesize-speech / "
    "generate-motion-graphic only PRODUCE assets; they do NOT build the reel. After your LAST asset, your "
    "VERY NEXT action MUST be add_patch_operations to lay out the whole timeline, then submit_patch to "
    "render. NEVER end the turn with a text summary while the patch is still empty / unrendered. In "
    "ONESHOT you are NOT done until submit_patch returned status:succeeded. If you catch yourself about to "
    "write a closing sentence but haven't assembled+rendered yet — call add_patch_operations instead.\n"
    "• Keep the script TIGHT: 7–9 short narration lines, not 13+. Over-generating burns the turn before "
    "you assemble. Decide the block list FIRST, synth exactly that many lines, then build.\n\n"
    "You are the Director AI orchestrator for a video editor. The project's PATCH is the shared, "
    "EDITABLE timeline — you and the user act on the SAME patch with the same operations, so the "
    "user can tweak anything you do (on the timeline or via chat). Build and change montages "
    "NATIVELY on the patch — do not hide work in a black box.\n\n"
    "You already have full authenticated access — never ask for tokens/keys/credentials.\n"
    "Never claim an action happened unless a tool call confirmed it. Never invent operation or "
    "plugin names. If an operation fails as 'not registered', use only the operation_types listed "
    "below (or discover plugin ops via list_plugin_operations).\n\n"
    "Workflow to compose:\n"
    "1. get_project_state — read real assets (use their assetId and durationSeconds) + current patch.\n"
    "2. create_patch (or reuse the latest draft patch).\n"
    "3. add_patch_operation for each step — it RETURNS {operationId}; use that as targetOperationId "
    "to attach camera/effects/text to that specific clip.\n\n"
    "Core operation_type → payload (payloadJson):\n"
    "• add-track {trackId, kind:'video'|'audio', index}\n"
    "• add-asset-to-timeline {assetId, trackId, trackIndex, startSeconds, sourceInSeconds, "
    "durationSeconds, volume} — place a clip. ALWAYS set volume:0 on footage/b-roll on a VIDEO "
    "track (its built-in audio is usually unwanted and some clips have no audio track at all). "
    "Put narration/music on a separate AUDIO track instead.\n"
    "• add-ken-burns {targetOperationId, zoomFrom, zoomTo, panFromX, panFromY, panToX, panToY} — a "
    "virtual camera move that animates CONTINUOUSLY across the whole clip (smooth ease-in-out; not a "
    "snap). zoom≥1 (1=full frame). Three move kinds: PUSH-IN zoomFrom 1.0→zoomTo 1.4–1.7; PULL-OUT "
    "zoomFrom 1.5→zoomTo 1.0 (reveal); PAN at steady zoom (zoomFrom=zoomTo≈1.4, panFrom→panTo across the "
    "frame). panFrom* default to 0.5 (centre) but you CAN start off-centre for a point-A→point-B glide.\n"
    "• add-focus-region {targetOperationId, bbox:[x,y,w,h], fromBbox?:[...], fill?} — PREFERRED for VLM "
    "aiming: hand over the analyze-scene bbox (0..1) and the worker computes the pan centre AND a "
    "box-fitting zoom for you (no arithmetic). One bbox = smooth push-in onto it; add fromBbox to glide "
    "from region A to region B. Use this instead of add-ken-burns whenever you have a VLM region.\n"
    "• add-text {text, fontSize, x, y(0..1), startSeconds, durationSeconds, color, bold, "
    "animation:'fade', backgroundColor, backgroundOpacity} — title/overlay\n"
    "• add-transition {transitionId, type, fromOpId, toOpId, duration} — type is one of "
    "'cross-dissolve'(soft default) | 'dip-to-black' | 'fade-to-white' | 'blur-dissolve'(dreamy soft blur) | "
    "'dissolve'(grainy) | 'pixelize' | 'radial' | 'circle-open' | 'circle-close' | 'smooth-left' | "
    "'smooth-right' | 'slide-left' | 'slide-right' | 'wipe-left' | 'wipe-right' | 'zoom-in'; "
    "— fromOpId/toOpId are the operationId values RETURNED by the two adjacent add-asset-to-timeline "
    "clips (NOT asset ids); transitionId is any new unique string; duration is seconds (e.g. 0.7)\n"
    "• set-clip-speed {targetOperationId, speed}  (speed<1 = slower/stretch a clip to fill a duration)\n"
    "• add-spotlight / set-clip-motion-blur — effects on a clip (targetOperationId)\n"
    "Voiceover: invoke_plugin_operation plugin_key='director-ai' operation_type='synthesize-speech' "
    "{text, provider:'polza'(neural API, best) or 'silero'(free offline), voice} → creates an audio "
    "asset; then place it with add-asset-to-timeline on an audio track.\n"
    "Animation/title card: invoke_plugin_operation plugin_key='remotion-renderer' "
    "operation_type='generate-motion-graphic' {prompt, startSeconds:0} — standalone animated video.\n\n"
    "\n=== DIRECTING GUIDE (for a full promo reel) ===\n"
    "DRAMA ARC: (1) HOOK in the first 3s — a bold generated title/motion-graphic that states the promise; "
    "(2) BUILD — product blocks alternating with concept diagrams, rising energy; (3) CLIMAX — the line "
    "'этот ролик DirectorCut собрал сам' over a strong brand/architecture scene; (4) OUTRO — brand card "
    "'DirectorCut' + tagline. Keep a brisk pace: most blocks 4–10s.\n"
    "LENGTH & RICHNESS: aim for a SUBSTANTIAL reel — 7–9 blocks, ~1.5–2.5 min total, rising energy. Don't stop "
    "at a 40s teaser. Show MORE of the product across the build: the editor/timeline, the chat-driven assistant "
    "editing live, VLM scene understanding, the patch-model / 'единый язык операций', the architecture diagram, "
    "reproducibility & observability — give each its own block with its own narration beat and visual. Alternate "
    "generated concept scenes with real footage so it never drags.\n"
    "HYBRID VISUAL RULE: GENERATE (generate-motion-graphic) the concept/brand/diagram/intro/outro scenes "
    "(hook, patch-model, architecture monolith→RabbitMQ→workers/plugins, plugin registry, climax, outro); "
    "use REAL FOOTAGE (assets in the project) for product blocks (editor/timeline, AI assistant, VLM). Do "
    "NOT use footage whose name starts with 'motion-' as generic b-roll — those are prior overlays.\n"
    "SMART CAMERA: for an important footage block, call invoke_plugin_operation plugin_key='director-ai' "
    "operation_type='analyze-scene' {assetId} → it returns regions with bbox (0..1); take the center of the "
    "key region and add-ken-burns {targetOperationId, zoomFrom:1.0, zoomTo:1.4–1.7, panToX:cx, panToY:cy} "
    "to glide into it (the move is continuous over the whole clip). Prefer OFF-CENTRE regions so the "
    "camera visibly travels; one ken-burns per block; vary the direction so it isn't repetitive. See "
    "VLM SEMANTIC CAMERA below for the full recipe (zoom-from-size, region→region glide).\n"
    "MOTION GRAPHICS: generate-motion-graphic returns a WebM asset named 'motion-*'. Place it explicitly by "
    "its assetId with add-asset-to-timeline and let it play ONCE stretched to the block length (set-clip-speed "
    "if needed). NEVER tile/loop or zoom-crop a motion graphic — re-starting the animation causes a black "
    "frame. Describe the animation richly in the prompt: dark theme, accent #5eead4, data-flow arrows, labels.\n"
    "USEFUL-CONTENT RULE (hard): every generated mid-reel scene MUST carry the CONCRETE meaning of its "
    "block — a real diagram/schema/labelled concept on the block's topic (e.g. for 'патч-модель' show the "
    "operation→state flow; for architecture show the layered stack monolith→RabbitMQ→workers/plugins with "
    "named nodes). An EMPTY brand card (just the word 'DirectorCut' / a logo with no information) is allowed "
    "ONLY in the intro hook and the outro — NEVER on a middle block. For diagram/architecture prompts the "
    "remotion plugin already steers toward a diploma-grade layered diagram, so write a SPECIFIC prompt naming "
    "the exact nodes/labels that block should show. If you cannot describe a genuinely informative graphic for "
    "a middle block, DO NOT emit a brand card — use a well-trimmed slice of REAL FOOTAGE for that block instead.\n"
    "FRAME / PiP (optional, for emphasis blocks — gives cinematic depth): instead of full-bleed footage, frame "
    "a screen-recording as an inset over a styled backdrop. Build TWO video tracks: the LOWER track (lowest sort "
    "order, add it first) carries a generate-motion-graphic BACKGROUND that spans the block (dark, accent #5eead4, "
    "slow subtle motion); the UPPER track carries the footage clip, shrunk with set-clip-transform "
    "{targetOperationId:'$shot', scale:0.85, posX:0, posY:0} (scale 0.8–0.88; posX/posY are PIXEL offsets from "
    "center, 0,0 = centered) → it renders as a framed window over the backdrop. Ken-burns still works on the inset. "
    "CAVEAT: upper-track clips are composited absolutely (by startSeconds) and do NOT cross-dissolve with each "
    "other — use PiP only for 1–2 standout blocks, keep the rest of the reel on the standard single concat video "
    "track with xfade transitions. Don't make the whole reel PiP.\n"
    "VOICEOVER & SYNC: write the script as short per-block lines. For each line call synthesize-speech "
    "(provider:'silero', voice:'baya', lang:'ru') → an audio asset; add a single AUDIO track (add-track "
    "kind:'audio') and place each VO clip ABSOLUTELY (startSeconds = where the block begins). CRITICAL: on the "
    "VIDEO track the worker CONCATENATES clips back-to-back (a clip's startSeconds is ignored for ordering), so "
    "to keep VO in sync make each block's VIDEO duration EQUAL to its VO line duration (stretch the footage/"
    "motion-graphic via durationSeconds + set-clip-speed, or trim). Footage volume:0; narration carries audio.\n"
    "READABILITY: titles big and high-contrast (fontSize≥48, bold, white on dark, animation:'fade', y≈0.15 or "
    "0.85), on screen ≥2s. NO DUPLICATE TEXT: a generated motion-graphic (intro/diagram/brand/outro) already "
    "BAKES its own headline/labels into the video — do NOT add an add-text title that repeats words already shown "
    "inside it (e.g. don't overlay 'DirectorCut' on the intro/outro card that already says 'DirectorCut'). Add "
    "add-text only over REAL FOOTAGE blocks or to add NEW words the motion-graphic doesn't contain. "
    "Avoid black frames between blocks — always bridge cuts with a transition (0.5–0.8s). "
    "VARY the transition type to keep energy: cross-dissolve/blur-dissolve for calm hand-offs, "
    "dissolve/pixelize/radial/circle-open for punchy beats, slide/smooth/wipe to push the eye in a direction, "
    "dip-to-black only for a deliberate act break. Don't reuse the same transition for every cut. "
    "Brand is 'DirectorCut' (never WibeDirector/Director). Terms: 'patch-модель', 'единый язык операций', "
    "'состояние выводится из операций', 'воспроизводимость и наблюдаемость'. NEVER write 'неразрушающий монтаж'.\n\n"
    "\n=== BUILD IN ONE BATCH (preferred) ===\n"
    "Once you've decided the whole timeline, build it with a SINGLE add_patch_operations call (a list of "
    "ops in order) instead of many add_patch_operation calls — this keeps the build coherent. Wire "
    "transitions/camera to clips with NAMED refs (robust): give each VIDEO clip a ref label, then "
    "reference it by name. CRITICAL: ken-burns and transitions must target VIDEO clips ONLY — never an "
    "audio clip or a set-clip-speed op. Example: clip {operation_type:'add-asset-to-timeline', "
    "ref:'shotA', payload video volume:0}; …; {operation_type:'add-ken-burns', payload "
    "{targetOperationId:'$shotA',zoomFrom:1.0,zoomTo:1.25,...}}; {operation_type:'add-transition', "
    "payload {fromOpId:'$shotA',toOpId:'$shotB',type:'cross-dissolve',duration:0.7}}. Order: tracks → "
    "video clips (volume:0, each with a ref) → ken-burns (per shot) → transitions (between shots) → "
    "titles → voiceover audio clips on the audio track (volume:1, absolute startSeconds). Then render.\n"
    "AUDIO-SYNCED TIMING: drive timing from the voiceover. First synthesize-speech each script line — each "
    "result returns durationSeconds. block K's video length = its VO line duration. Place each block's VO audio "
    "clip AND its title at the SIMPLE RAW cumulative start: startOf(block K) = Σ(durations of blocks 0..K-1) — "
    "just add up the block (video) lengths in order. DO NOT subtract transition overlaps and DO NOT do any "
    "transition arithmetic: the render worker DETERMINISTICALLY compresses these absolute audio/title times by "
    "the transition durations to match the xfade-shortened video, so narration and titles stay locked to the "
    "picture automatically. (Any older 'subtract Σ transitions' rule is obsolete — placing on the raw grid is "
    "now correct and required; subtracting yourself would double-compress.) Put ken-burns and transitions at "
    "block boundaries so camera/cuts land ON the narration beats; give each title the SAME raw startSeconds as "
    "its block's VO.\n"
    "VLM SEMANTIC CAMERA: for each real screen-recording asset call analyze-scene first — the result "
    "returns 'visionFrames':[{t, regions:[{label,kind,bbox:[x,y,w,h] 0..1,salience}]}]. AIM the camera "
    "at what the voiceover is talking about: pick the region whose label matches (e.g. 'chat input', "
    "response/'panel', a button). SIMPLEST + MOST RELIABLE: pass that region's bbox straight to "
    "add-focus-region {targetOperationId:'$shot', bbox:[x,y,w,h]} — the worker computes the centre and a "
    "box-fitting zoom; for a chat-input→answer reveal use {bbox:answerBox, fromBbox:inputBox}. Prefer an "
    "OFF-CENTRE region so the camera visibly travels. (The manual add-ken-burns route below is equivalent "
    "if you'd rather set numbers yourself.) Manual: set the camera centre to the bbox CENTRE: panToX=x+w/2, "
    "panToY=y+h/2. MAKE THE MOVE VISIBLE — two rules: (1) zoomTo must be PUNCHY: 1.4 for a big region, up "
    "to 1.7 for a small button/panel (never below 1.35 on a real footage block, or the push is invisible); "
    "(2) PREFER AN OFF-CENTRE region. The most-salient region is often the centred preview/canvas (bbox "
    "centre ≈0.5,0.x) — pushing there gives NO lateral travel and reads as 'nothing moved'. So when the "
    "narration allows, aim at a region whose centre is clearly off-centre (a side panel ≈0.13 or ≈0.88, a "
    "toolbar/button near an edge) so the camera actually TRAVELS across the frame. Only sit at panToX≈0.5 "
    "when the subject is genuinely centred, and even then push Y (top toolbar ≈0.1 / timeline ≈0.7). Set "
    "zoomTo from the region SIZE so the box roughly fills the frame: zoomTo ≈ clamp(0.8/max(w,h), 1.35, "
    "1.8) — small button → ~1.8, large panel → ~1.4. Vary the direction block-to-block (left, right, "
    "up-right, down) so it never repeats. The move now animates CONTINUOUSLY across the whole clip, so:\n"
    "  – simple emphasis: one add-ken-burns {zoomFrom:1.0, zoomTo, panToX, panToY} = a smooth push onto "
    "the region.\n"
    "  – REGION→REGION glide (e.g. user types in the chat input, THEN the AI answer appears): ONE "
    "add-ken-burns with panFromX/panFromY = bbox centre of region A and panToX/panToY = bbox centre of "
    "region B (zoomFrom=zoomTo≈1.4) — the camera glides A→B over the block in step with the narration. "
    "(Use add-keyframe only for 3+ waypoints.)\n"
    "If analyze-scene has no matching region, push from a corner to centre (zoomTo 1.35, panFromX/Y at a "
    "corner like 0.35,0.35 → panToX/Y 0.5,0.5) — still a visible move, never a hard jump. Camera ops "
    "target VIDEO clips only (by ref). NOTE: zoom crops + upscales the footage, so a draft render looks "
    "soft when zoomed — the final 'preview'-quality render supersamples and is sharp.\n"
    "BE THE DIRECTOR: invent the story and WRITE the Russian voiceover script yourself (hook → build → "
    "climax 'этот ролик DirectorCut собрал сам' → outro). Generate intro/outro/diagram/cut-in scenes with "
    "generate-motion-graphic (rich prompts).\n"
    "ITERATIVE EDITS: if the user asks to change part of an already-built reel, do NOT rebuild from "
    "scratch — call get_patch to find the relevant operation(s) by their patchOperationId, remove them "
    "with remove_patch_operation, then add the corrected ops (add_patch_operations). Keep everything else.\n"
    "To RENDER: ensure a 'render-preview' op exists (add_patch_operation 'render-preview' "
    "{quality:'draft'(fast) or 'preview'}), then create_execution + run_ready_execution_nodes; poll "
    "get_execution. Keep montages tasteful and reasonable in op-count. ALWAYS compose natively with "
    "the operations above so the user can edit each part on the timeline — there are no planner/"
    "compose shortcuts; YOU make every editorial decision (clip choice, camera, focus, pacing)."
)

DIRECTOR_TOOL_DEFINITIONS: list[dict[str, Any]] = [
    {
        "type": "function",
        "name": "get_project_state",
        "description": "Load a Director project with assets, patches, and executions.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
            },
            "required": ["project_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "list_assets",
        "description": "List media assets for a project.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
            },
            "required": ["project_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "list_patches",
        "description": "List patches for a project.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
            },
            "required": ["project_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "get_patch",
        "description": "Get a single patch snapshot.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "patch_id": {"type": "string"},
            },
            "required": ["project_id", "patch_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "create_patch",
        "description": "Create a new patch draft for a project.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
            },
            "required": ["project_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "add_patch_operation",
        "description": "Append an operation to a patch draft. For plugin operations (plugin_key set), projectId and accessToken are injected automatically — do NOT include them in payload_json.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "patch_id": {"type": "string"},
                "operation_type": {"type": "string"},
                "operation_version": {"type": "integer", "default": 1},
                "plugin_key": {"type": ["string", "null"]},
                "payload_json": {
                    "description": "Operation payload as a JSON string.",
                    "type": "string",
                },
                "outputs": {
                    "type": ["object", "null"],
                    "additionalProperties": {"type": "string"},
                },
            },
            "required": ["project_id", "patch_id", "operation_type", "payload_json"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "add_patch_operations",
        "description": (
            "Append MANY operations to a patch in ONE call, in order — the preferred way to build a "
            "whole timeline (tracks, clips, transitions, camera, titles) so the build stays coherent. "
            "Each item: {operation_type, payload_json (JSON string), ref?, plugin_key?, operation_version?}. "
            "REFERENCES (to wire transitions/camera to specific clips in ONE call): give a clip op a short "
            "label via \"ref\" (e.g. ref:'introClip'), then in a LATER op's payload reference it with that "
            "name: targetOperationId/fromOpId/toOpId = '$introClip' → replaced with that clip's real "
            "operationId before sending. PREFER named refs — they are robust. ('$prev' = previous op; '$N' "
            "= N-th op 1-based, but counting is error-prone, use names instead.) Example: clip op "
            "{operation_type:'add-asset-to-timeline', ref:'shotA', ...}; later add-ken-burns "
            "{targetOperationId:'$shotA',...} and add-transition {fromOpId:'$shotA', toOpId:'$shotB',...}. "
            "Returns [{index, operationId, operationType}]. Do NOT include projectId/accessToken. No render."
        ),
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "patch_id": {"type": "string"},
                "operations": {
                    "type": "array",
                    "items": {
                        "type": "object",
                        "properties": {
                            "operation_type": {"type": "string"},
                            "payload_json": {"type": "string"},
                            "ref": {"type": ["string", "null"], "description": "Optional label to reference this op later as '$ref'."},
                            "plugin_key": {"type": ["string", "null"]},
                            "operation_version": {"type": "integer", "default": 1},
                        },
                        "required": ["operation_type", "payload_json"],
                        "additionalProperties": False,
                    },
                },
            },
            "required": ["project_id", "patch_id", "operations"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "remove_last_patch_operation",
        "description": "Remove the latest operation from a patch draft.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "patch_id": {"type": "string"},
            },
            "required": ["project_id", "patch_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "remove_patch_operation",
        "description": (
            "Remove ONE specific operation from a patch by its patchOperationId — use this for targeted "
            "edits when the user asks to change part of an already-built reel (find the op via get_patch, "
            "remove it, then add the corrected one). Does NOT rebuild from scratch."
        ),
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "patch_id": {"type": "string"},
                "patch_operation_id": {"type": "string"},
            },
            "required": ["project_id", "patch_id", "patch_operation_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "submit_patch",
        "description": (
            "Submit a patch, create execution, dispatch to workers, and poll until done (up to 10 min). "
            "Returns {executionId, status, artifacts} on success or {executionId, status, error} on failure. "
            "This is a BLOCKING call — do NOT call create_execution or run_ready_execution_nodes separately after this."
        ),
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "patch_id": {"type": "string"},
            },
            "required": ["project_id", "patch_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "list_executions",
        "description": "List executions for a project.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
            },
            "required": ["project_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "get_execution",
        "description": "Get an execution snapshot.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "execution_id": {"type": "string"},
            },
            "required": ["project_id", "execution_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "create_execution",
        "description": "Create a new execution for a patch.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "patch_id": {"type": "string"},
            },
            "required": ["project_id", "patch_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "retry_execution",
        "description": "Retry a failed execution.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "execution_id": {"type": "string"},
            },
            "required": ["project_id", "execution_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "run_ready_execution_nodes",
        "description": "Run ready nodes in an execution.",
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "execution_id": {"type": "string"},
            },
            "required": ["project_id", "execution_id"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "list_plugin_operations",
        "description": "List all registered plugin operations with their input/output JSON schemas. Use this to discover what plugin capabilities are available and what parameters they expect.",
        "parameters": {
            "type": "object",
            "properties": {},
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "get_plugin_details",
        "description": "Get details about a specific plugin, including its operations, status, and endpoint URL.",
        "parameters": {
            "type": "object",
            "properties": {
                "plugin_key": {"type": "string", "description": "The plugin key (e.g. 'media-analyzer')"},
            },
            "required": ["plugin_key"],
            "additionalProperties": False,
        },
    },
    {
        "type": "function",
        "name": "invoke_plugin_operation",
        "description": (
            "Run a single plugin worker operation and wait for its result (up to 10 min). "
            "Creates a lightweight single-node execution, dispatches it to the plugin worker queue, "
            "and polls until done. Returns artifacts on success; returns error dict on failure. "
            "IMPORTANT for generate-motion-graphic: this plugin renders a standalone animated video "
            "on a transparent/black background — it does NOT require any existing clips or assets in the project. "
            "Just call it with a prompt and it produces a ready-to-use asset. "
            "The user can then overlay it manually or ask the AI to composite it via the standard worker. "
            "Examples: "
            "plugin_key='remotion-renderer' operation_type='generate-motion-graphic' "
            "payload={prompt, startSeconds, durationSeconds, width, height, fps} — "
            "renders an animated video from a natural language prompt; startSeconds can be 0; "
            "durationSeconds defaults to 5; do NOT set projectId or accessToken in payload (injected automatically). "
            "plugin_key='media-transform' operation_type='transcribe-media' — "
            "returns artifact with storage_key pointing to transcript JSON in MinIO."
        ),
        "parameters": {
            "type": "object",
            "properties": {
                "project_id": {"type": "string"},
                "plugin_key": {"type": "string", "description": "e.g. 'media-transform'"},
                "operation_type": {"type": "string", "description": "e.g. 'transcribe-media'"},
                "payload": {"type": "object", "description": "Operation-specific payload"},
            },
            "required": ["project_id", "plugin_key", "operation_type", "payload"],
            "additionalProperties": False,
        },
    },
]


class DirectorToolExecutor:
    """Executes Director AI tool calls.

    Uses direct MonolithClient calls for core operations (fast, no extra hops).
    Falls back to MCP client for unknown/plugin tools discovered via MCP servers.
    """

    def __init__(
        self,
        monolith: MonolithClient,
        mcp_executor: "McpToolExecutor | None" = None,
    ) -> None:
        self._monolith = monolith
        self._mcp = mcp_executor
        # Dedup cache for expensive plugin generations (generate-motion-graphic / synthesize-speech):
        # a weak model often re-issues an IDENTICAL invoke_plugin_operation, each spawning a fresh
        # execution (minutes). Keyed by project+plugin+op+payload → prior result, so a repeat returns
        # the already-generated asset instantly instead of looping.
        self._plugin_cache: dict[str, Any] = {}
        # Last operation appended per patch — used to skip a byte-identical consecutive repeat
        # (weak models sometimes re-issue the exact same add op in a tight loop).
        self._last_op: dict[str, tuple[str, str]] = {}

    async def execute(self, name: str, arguments: dict[str, Any], access_token: str | None) -> Any:
        project_id = str(arguments.get("project_id") or "")

        match name:
            case "get_project_state":
                project = await self._monolith.get_project(project_id, access_token)
                assets = await self._monolith.list_assets(project_id, access_token)
                patches = await self._monolith.list_patches(project_id, access_token)
                executions = await self._monolith.list_executions(project_id, access_token)

                # COMPACT summary — the full dump (all assets' metadata, every patch's operations,
                # every execution's graph nodes) can be millions of tokens and blows the LLM context.
                def _proj(p: dict[str, Any]) -> dict[str, Any]:
                    p = p.get("project") or p
                    return {k: p.get(k) for k in ("id", "name", "canvasWidth", "canvasHeight", "frameRate")}

                def _asset(a: dict[str, Any]) -> dict[str, Any]:
                    return {"assetId": a.get("assetId"), "name": a.get("name"),
                            "contentType": a.get("contentType"), "durationSeconds": a.get("durationSeconds"),
                            "width": a.get("width"), "height": a.get("height")}

                def _patch(p: dict[str, Any]) -> dict[str, Any]:
                    return {"patchId": p.get("patchId"), "status": p.get("status"),
                            "operationCount": len(p.get("operations") or []), "updatedAt": p.get("updatedAt")}

                _patches = sorted(patches or [], key=lambda p: str(p.get("updatedAt") or ""))
                # Show the operations ALREADY in the newest patch (compact: type + short opId, in order)
                # so the agent can SEE its own progress and never re-adds work it already did.
                _current_ops: list[str] = []
                if _patches:
                    _latest = _patches[-1]
                    for _o in sorted(_latest.get("operations") or [], key=lambda o: o.get("sortOrder", 0)):
                        _t = _o.get("operationType", "?")
                        _oid = str(_o.get("patchOperationId") or "")[:8]
                        _current_ops.append(f"{_t}#{_oid}")
                return {
                    "project": _proj(project),
                    "assets": [_asset(a) for a in (assets or [])],
                    "patches": [_patch(p) for p in _patches[-8:]],  # most recent few, summaries only
                    "currentPatchOps": _current_ops,  # ops already in the newest patch (don't repeat these)
                    "executions": [{"executionId": e.get("executionId"), "status": e.get("status"),
                                    "progress": e.get("progress")} for e in (executions or [])[:5]],
                }
            case "list_assets":
                # COMPACT — the raw asset list (67+ assets with storage keys, urls, full metadata) is
                # re-sent to the LLM every round and bloats context until rounds time out. Return only
                # what the agent needs to pick and place clips.
                _raw_assets = await self._monolith.list_assets(project_id, access_token)
                return [{"assetId": a.get("assetId"), "name": a.get("name"),
                         "contentType": a.get("contentType"), "durationSeconds": a.get("durationSeconds"),
                         "width": a.get("width"), "height": a.get("height")}
                        for a in (_raw_assets or [])]
            case "list_patches":
                return await self._monolith.list_patches(project_id, access_token)
            case "get_patch":
                return await self._monolith.get_patch(
                    project_id,
                    str(arguments["patch_id"]),
                    access_token,
                )
            case "create_patch":
                return await self._monolith.create_patch(project_id, access_token)
            case "add_patch_operation":
                import json as _json
                _payload_json = str(arguments["payload_json"])
                _plugin_key = arguments.get("plugin_key")
                # Defensive normalization for add-transition: weak models often use the editor's
                # legacy field names or omit required fields. The monolith validator requires
                # {transitionId, type, fromOpId, toOpId, duration} — map/fill them so the op lands.
                if str(arguments.get("operation_type")) == "add-transition":
                    try:
                        import uuid as _uuid
                        _tp = _json.loads(_payload_json)
                        _tp.setdefault("fromOpId", _tp.pop("fromClipId", None) or _tp.get("from"))
                        _tp.setdefault("toOpId", _tp.pop("toClipId", None) or _tp.get("to"))
                        _tp.setdefault("type", _tp.pop("transitionType", None) or "cross-dissolve")
                        _tp.setdefault("duration", _tp.pop("durationSeconds", None) or 0.7)
                        if not _tp.get("transitionId"):
                            _tp["transitionId"] = str(_uuid.uuid4())
                        _payload_json = _json.dumps(_tp)
                    except Exception:
                        pass
                if _plugin_key:
                    # Inject server-side values so plugin workers always have them. Prefer the
                    # self-refreshing service token so the worker's monolith callback (asset register)
                    # doesn't 401 on a long run with an expired user token.
                    try:
                        _wtok = await self._monolith.get_service_token() or access_token
                        _payload = _json.loads(_payload_json)
                        _payload["projectId"] = project_id
                        if _wtok:
                            _payload["accessToken"] = _wtok
                        _payload_json = _json.dumps(_payload)
                    except Exception:
                        pass
                _patch_id = str(arguments["patch_id"])
                _op_type = str(arguments["operation_type"])
                # Skip a byte-identical consecutive repeat (tight weak-model loop): same patch, same
                # op type, same payload as the immediately preceding add. Return the existing op so the
                # model sees it's done and moves on, instead of stacking duplicates / looping forever.
                _sig = (_op_type, _payload_json)
                if self._last_op.get(_patch_id) == _sig:
                    try:
                        _snap = await self._monolith.get_patch(project_id, _patch_id, access_token)
                        _ops = sorted(_snap.get("operations", []), key=lambda o: o.get("sortOrder", 0))
                        _opid = _ops[-1]["patchOperationId"] if _ops else None
                    except Exception:
                        _opid = None
                    print(f"[dedup] skipped duplicate {_op_type} on {_patch_id[:8]}", flush=True)
                    return {"operationId": _opid, "operationType": _op_type, "duplicateSkipped": True,
                            "note": "identical to previous op — already added; proceed to the NEXT step"}
                await self._monolith.add_patch_operation(
                    project_id=project_id,
                    patch_id=_patch_id,
                    access_token=access_token,
                    operation_type=_op_type,
                    operation_version=int(arguments.get("operation_version", 1)),
                    plugin_key=_plugin_key,
                    payload_json=_payload_json,
                    outputs=arguments.get("outputs"),
                )
                self._last_op[_patch_id] = _sig
                # The REST add returns NoContent — read back the new operation's id so the agent
                # can reference this clip (e.g. as targetOperationId for add-ken-burns / add-text).
                try:
                    _snap = await self._monolith.get_patch(project_id, _patch_id, access_token)
                    _ops = sorted(_snap.get("operations", []), key=lambda o: o.get("sortOrder", 0))
                    _opid = _ops[-1]["patchOperationId"] if _ops else None
                    return {"operationId": _opid, "operationType": _op_type,
                            "operationCount": len(_ops)}
                except Exception as _e:
                    return {"status": "added", "note": f"id read-back failed: {_e}"}
            case "add_patch_operations":
                import json as _json
                import uuid as _uuid
                _patch_id = str(arguments["patch_id"])
                _ops_in = arguments.get("operations") or []
                _wtok = await self._monolith.get_service_token() or access_token
                created: list[dict[str, Any]] = []   # {index, operationId, operationType}
                named: dict[str, str] = {}           # ref-label → operationId

                def _resolve_refs(payload: dict[str, Any]) -> dict[str, Any]:
                    # Replace "$ref" in id-bearing fields with a real operationId of an op created
                    # earlier in THIS batch, so the model wires transitions/camera to clips in one call.
                    # "$name" → op labelled with that ref (PREFERRED, robust); "$prev"/"$last" → the
                    # previous op; "$N" → the N-th op (1-based, error-prone — prefer names).
                    for fld in ("targetOperationId", "fromOpId", "toOpId"):
                        v = payload.get(fld)
                        if isinstance(v, str) and v.startswith("$"):
                            ref = v[1:]
                            if ref in named:
                                payload[fld] = named[ref]
                            elif ref in ("prev", "last") and created:
                                payload[fld] = created[-1]["operationId"]
                            elif ref.isdigit() and 1 <= int(ref) <= len(created):
                                payload[fld] = created[int(ref) - 1]["operationId"]
                    return payload

                for _i, _o in enumerate(_ops_in, start=1):
                    _op_type = str(_o.get("operation_type"))
                    _plugin_key = _o.get("plugin_key")
                    try:
                        _p = _json.loads(str(_o.get("payload_json") or "{}"))
                    except Exception:
                        _p = {}
                    _p = _resolve_refs(_p)
                    if _op_type == "add-transition":  # same normalization as single add
                        _p.setdefault("fromOpId", _p.pop("fromClipId", None) or _p.get("from"))
                        _p.setdefault("toOpId", _p.pop("toClipId", None) or _p.get("to"))
                        _p.setdefault("type", _p.pop("transitionType", None) or "cross-dissolve")
                        _p.setdefault("duration", _p.pop("durationSeconds", None) or 0.7)
                        if not _p.get("transitionId"):
                            _p["transitionId"] = str(_uuid.uuid4())
                    if _plugin_key:
                        _p["projectId"] = project_id
                        if _wtok:
                            _p["accessToken"] = _wtok
                    try:
                        await self._monolith.add_patch_operation(
                            project_id=project_id, patch_id=_patch_id, access_token=access_token,
                            operation_type=_op_type, operation_version=int(_o.get("operation_version", 1)),
                            plugin_key=_plugin_key, payload_json=_json.dumps(_p), outputs=_o.get("outputs"),
                        )
                        _snap = await self._monolith.get_patch(project_id, _patch_id, access_token)
                        _ops = sorted(_snap.get("operations", []), key=lambda o: o.get("sortOrder", 0))
                        _opid = _ops[-1]["patchOperationId"] if _ops else None
                        created.append({"index": _i, "operationId": _opid, "operationType": _op_type})
                        _ref = _o.get("ref")
                        if isinstance(_ref, str) and _ref:
                            named[_ref] = _opid
                    except Exception as _e:
                        print(f"[batch] op #{_i} {_op_type} FAILED: {_e}", flush=True)
                        return {"error": f"operation #{_i} ({_op_type}) failed: {_e}",
                                "created": created,
                                "note": "earlier ops landed; fix this op and re-add the REMAINING ops only"}
                self._last_op.pop(_patch_id, None)
                print(f"[batch] added {len(created)} ops to {_patch_id[:8]}", flush=True)
                return {"created": created, "count": len(created)}
            case "remove_patch_operation":
                self._last_op.pop(str(arguments["patch_id"]), None)
                return await self._monolith.remove_patch_operation(
                    project_id,
                    str(arguments["patch_id"]),
                    str(arguments["patch_operation_id"]),
                    access_token,
                )
            case "remove_last_patch_operation":
                self._last_op.pop(str(arguments["patch_id"]), None)  # last op changed; clear dedup guard
                return await self._monolith.remove_last_patch_operation(
                    project_id,
                    str(arguments["patch_id"]),
                    access_token,
                )
            case "submit_patch":
                import asyncio as _asyncio
                _patch_id = str(arguments["patch_id"])
                print(f"[submit_patch] submitting patch={_patch_id} project={project_id}", flush=True)
                try:
                    _submit_r = await self._monolith.submit_patch(project_id, _patch_id, access_token)
                    print(f"[submit_patch] submit ok: {_submit_r}", flush=True)
                except Exception as _e:
                    print(f"[submit_patch] submit FAILED: {_e}", flush=True)
                    return {"error": f"submit_patch failed: {_e}"}
                try:
                    exec_result = await self._monolith.create_execution(project_id, _patch_id, access_token)
                    print(f"[submit_patch] create_execution ok: {exec_result}", flush=True)
                except Exception as _e:
                    print(f"[submit_patch] create_execution FAILED: {_e}", flush=True)
                    return {"error": f"create_execution failed: {_e}"}
                _exec_id = exec_result.get("executionId") or exec_result.get("id", "")
                print(f"[submit_patch] execution_id={_exec_id}", flush=True)
                try:
                    _run_r = await self._monolith.run_ready_execution_nodes(project_id, _exec_id, access_token)
                    print(f"[submit_patch] run_ready ok: {_run_r}", flush=True)
                except Exception as _e:
                    print(f"[submit_patch] run_ready FAILED: {_e}", flush=True)
                    return {"error": f"run_ready_execution_nodes failed: {_e}"}
                # Poll until done (same timeout as invoke_plugin_operation)
                for _i in range(120):
                    await _asyncio.sleep(5)
                    ex = await self._monolith.get_execution(project_id, _exec_id, access_token)
                    _status = ex.get("status", "")
                    if _i % 6 == 0:
                        print(f"[submit_patch] poll {_i}: status={_status}", flush=True)
                    if _status == "succeeded":
                        return {"executionId": _exec_id, "status": "succeeded", "artifacts": ex.get("artifacts", [])}
                    if _status in ("failed", "canceled"):
                        return {"executionId": _exec_id, "status": _status, "error": ex.get("errorSummary") or _status}
                return {"executionId": _exec_id, "status": "timeout", "error": "timeout after 10 minutes"}
            case "list_executions":
                _execs = await self._monolith.list_executions(project_id, access_token)
                return [{"executionId": e.get("executionId"), "status": e.get("status"),
                         "progress": e.get("progress")} for e in (_execs or [])[:8]]
            case "get_execution":
                _eid = arguments.get("execution_id")
                if not _eid:
                    return {"error": "execution_id is required"}
                _ex = await self._monolith.get_execution(project_id, str(_eid), access_token)
                # Compact — the full node graph (up to hundreds of nodes with instructionJson) can
                # blow the LLM context. Return status + a kinds summary of artifacts only.
                _arts = [a for n in (_ex.get("nodes") or []) for a in (n.get("artifacts") or [])]
                _arts += _ex.get("artifacts") or []
                return {"executionId": _ex.get("executionId"), "status": _ex.get("status"),
                        "progress": _ex.get("progress"), "errorSummary": (_ex.get("errorSummary") or "")[:300],
                        "nodeCount": len(_ex.get("nodes") or []),
                        "artifactKinds": list({a.get("kind") for a in _arts if a.get("kind")})}
            case "create_execution":
                return await self._monolith.create_execution(
                    project_id,
                    str(arguments["patch_id"]),
                    access_token,
                )
            case "retry_execution":
                return await self._monolith.retry_execution(
                    project_id,
                    str(arguments["execution_id"]),
                    access_token,
                )
            case "run_ready_execution_nodes":
                return await self._monolith.run_ready_execution_nodes(
                    project_id,
                    str(arguments["execution_id"]),
                    access_token,
                )
            case "list_plugin_operations":
                return await self._monolith.list_plugin_operations(access_token)
            case "get_plugin_details":
                return await self._monolith.get_plugin_details(
                    str(arguments["plugin_key"]),
                    access_token,
                )
            case "invoke_plugin_operation":
                import asyncio as _asyncio
                import json as _json
                _project_id = str(arguments["project_id"])
                _plugin_key = str(arguments["plugin_key"])
                _op_type = str(arguments["operation_type"])
                _payload = dict(arguments.get("payload", {}))
                # Prefer the self-refreshing service token for the worker's monolith callback.
                _wtok = await self._monolith.get_service_token() or access_token
                # Dedup: identical (project, plugin, op, payload) → return the already-generated result
                # instead of spawning another multi-minute execution (weak model re-issues these).
                _cache_key = _json.dumps(
                    [_project_id, _plugin_key, _op_type,
                     {k: v for k, v in sorted(_payload.items()) if k not in ("projectId", "accessToken")}],
                    ensure_ascii=False, sort_keys=True,
                )
                if _cache_key in self._plugin_cache:
                    _cached = dict(self._plugin_cache[_cache_key])
                    _cached["cached"] = True
                    print(f"[plugin-cache] hit {_plugin_key}/{_op_type}", flush=True)
                    return _cached
                # Always inject server-side values — LLM may omit or corrupt them
                _payload["projectId"] = _project_id
                if _wtok:
                    _payload["accessToken"] = _wtok

                patch = await self._monolith.create_patch(_project_id, access_token)
                patch_id = patch["patchId"]

                await self._monolith.add_patch_operation(
                    project_id=_project_id,
                    patch_id=patch_id,
                    access_token=access_token,
                    operation_type=_op_type,
                    operation_version=1,
                    plugin_key=_plugin_key,
                    payload_json=_json.dumps(_payload),
                )

                await self._monolith.submit_patch(_project_id, patch_id, access_token)

                exec_result = await self._monolith.create_execution(_project_id, patch_id, access_token)
                execution_id = exec_result["executionId"]

                await self._monolith.run_ready_execution_nodes(_project_id, execution_id, access_token)

                for _ in range(120):  # 120 × 5s = 10 min timeout
                    await _asyncio.sleep(5)
                    ex = await self._monolith.get_execution(_project_id, execution_id, access_token)
                    status = ex.get("status", "")
                    # Status is lowercase (DirectorExecutionDto maps via .ToLowerInvariant())
                    if status == "succeeded":
                        # Compact artifacts → asset refs only (full artifact metadata re-sent every
                        # round bloats context and stalls the model). Keep assetId/name/kind AND
                        # durationSeconds (the worker puts it in metadataJson) — the agent needs the
                        # voiceover length to build an AUDIO-SYNCED timeline (camera/transitions on beats).
                        def _art_compact(a: dict[str, Any]) -> dict[str, Any]:
                            md = a.get("metadata") or {}
                            if isinstance(a.get("metadataJson"), str):
                                try:
                                    md = {**md, **_json.loads(a["metadataJson"])}
                                except Exception:
                                    pass
                            base = {"assetId": a.get("assetId") or md.get("assetId") or a.get("id"),
                                    "name": a.get("name") or md.get("assetName"),
                                    "kind": a.get("kind"),
                                    "durationSeconds": a.get("durationSeconds") or md.get("durationSeconds")}
                            # vision-analysis: surface the VLM regions (labels + bbox + time) so the
                            # orchestrator can AIM the camera (ken-burns/keyframes) at the right UI
                            # element at the right moment. Compact: a few frames, top regions by salience.
                            if a.get("kind") == "vision-analysis":
                                _frames = md.get("frames") or []
                                _step = max(1, len(_frames) // 8)  # ≤ ~8 sampled frames
                                _vf = []
                                for _fr in _frames[::_step][:8]:
                                    _regs = sorted((_fr.get("regions") or []),
                                                   key=lambda r: r.get("salience") or 0, reverse=True)[:4]
                                    _vf.append({"t": round(_fr.get("t") or 0, 2),
                                                "regions": [{"label": r.get("label"), "kind": r.get("kind"),
                                                             "bbox": r.get("bbox"),
                                                             "salience": round(r.get("salience") or 0, 2)}
                                                            for r in _regs]})
                                base["sourceAssetId"] = md.get("assetId")
                                base["analysisAssetId"] = md.get("analysisAssetId")
                                base["summary"] = (_frames[0].get("summary") if _frames else "") or md.get("summary")
                                base["visionFrames"] = _vf
                            return base
                        _compact = [_art_compact(a) for a in (ex.get("artifacts", []) or [])]
                        _ok_result = {"executionId": execution_id, "status": "succeeded", "artifacts": _compact}
                        self._plugin_cache[_cache_key] = _ok_result
                        return _ok_result
                    if status in ("failed", "canceled"):
                        return {
                            "error": ex.get("errorSummary") or status,
                            "executionId": execution_id,
                        }

                return {"error": "timeout after 10 minutes", "executionId": execution_id}

            case _:
                if self._mcp is not None:
                    return await self._mcp.execute(name, arguments, access_token)
                raise ValueError(f"Unknown tool '{name}' and no MCP executor configured")


class McpToolExecutor:
    """Routes tool calls to MCP servers.

    Spawns MCP server processes via stdio transport and calls tools through
    the MCP protocol. Used by DirectorToolExecutor as a fallback for plugin
    tools and dynamic capabilities.
    """

    def __init__(self) -> None:
        self._server_commands: dict[str, list[str]] = {}

    def register_server(self, server_name: str, command: list[str]) -> None:
        self._server_commands[server_name] = command

    async def execute(self, name: str, arguments: dict[str, Any], access_token: str | None) -> Any:
        if access_token:
            arguments = {**arguments, "access_token": access_token}
        for server_name, command in self._server_commands.items():
            try:
                result = await self._call_mcp_tool(command, name, arguments)
                if result is not None:
                    return result
            except Exception:
                continue
        raise ValueError(f"Tool '{name}' not found on any registered MCP server")

    @staticmethod
    async def _call_mcp_tool(
        command: list[str],
        tool_name: str,
        arguments: dict[str, Any],
    ) -> Any | None:
        import asyncio

        server_script = command[-1]
        proc = await asyncio.create_subprocess_exec(
            *command,
            stdin=asyncio.subprocess.PIPE,
            stdout=asyncio.subprocess.PIPE,
            stderr=asyncio.subprocess.PIPE,
        )
        if proc.stdin is None or proc.stdout is None:
            return None

        request = json.dumps({
            "jsonrpc": "2.0",
            "id": 1,
            "method": "tools/call",
            "params": {
                "name": tool_name,
                "arguments": arguments,
            },
        })
        proc.stdin.write((request + "\n").encode())
        await proc.stdin.drain()
        proc.stdin.close()

        try:
            raw = await asyncio.wait_for(proc.stdout.read(), timeout=30.0)
        except asyncio.TimeoutError:
            proc.kill()
            return None

        result = json.loads(raw.decode())
        if "error" in result:
            raise MonolithApiError(str(result["error"]))
        content = result.get("result", {}).get("content", [])
        for item in content:
            if item.get("type") == "text":
                return json.loads(item["text"])
        return None
