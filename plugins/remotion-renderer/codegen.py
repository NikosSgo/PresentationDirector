"""GPT-powered Remotion component code generation with self-correction support."""
from __future__ import annotations

import os
import re

from openai import AsyncOpenAI

_client = AsyncOpenAI(
    api_key=os.environ.get("OPENAI_API_KEY", ""),
    base_url=os.environ.get("OPENAI_BASE_URL") or None,
)
MODEL = os.environ.get("OPENAI_MODEL", "gpt-4.1-mini")

# How many times generate_component re-prompts the model on a PARSE/VALIDATION failure
# (structurally broken output) before giving up. This is cheap (no render) — separate from
# the worker's render-retry loop, which catches runtime/bundle errors.
_CODEGEN_ATTEMPTS = int(os.environ.get("CODEGEN_ATTEMPTS", "3"))

# Few-shot example showing the exact required format.
# Uses `export default function` so the Root wrapper can do `import Component from '...'`.
_EXAMPLE = """\
// compositionId: CountdownTimer
// durationInFrames: 300
import React from 'react';
import { AbsoluteFill, interpolate, useCurrentFrame, useVideoConfig } from 'remotion';

export default function CountdownTimer() {
  const frame = useCurrentFrame();
  const { durationInFrames, fps } = useVideoConfig();
  const secondsLeft = Math.ceil((durationInFrames - frame) / fps);
  const progress = frame / durationInFrames;
  const color = progress < 0.8 ? '#22c55e' : '#ef4444';
  const scale = interpolate(frame % fps, [0, fps * 0.1, fps * 0.9, fps], [1, 1.08, 1.08, 1], { extrapolateRight: 'clamp' });
  return (
    <AbsoluteFill style={{ justifyContent: 'center', alignItems: 'center', background: 'transparent' }}>
      <span style={{ fontSize: 200, fontWeight: 900, color, fontFamily: 'monospace', transform: `scale(${scale})`, display: 'inline-block' }}>
        {secondsLeft}
      </span>
    </AbsoluteFill>
  );
}
"""

SYSTEM_PROMPT = f"""You are a Remotion (React video framework) expert.
Given a description of a video animation, output ONE self-contained TypeScript/React file.

STRICT RULES — any violation causes a broken build:
- Imports ONLY from: react, remotion. No other packages, no external assets, no SVG imports.
- MUST use `export default function ComponentName()` (no props — uses useVideoConfig/useCurrentFrame internally).
- First two lines MUST be exactly these comments (no other text before them):
    // compositionId: <CamelCaseName>
    // durationInFrames: <integer>
- MANDATORY: The root element (AbsoluteFill or outermost div) MUST have style={{ background: 'transparent' }}.
  NEVER use background: 'black', background: 'white', backgroundColor, or any solid color on the root.
  The output is a WebM with alpha channel — a solid background destroys transparency.
- Use spring(), interpolate() from remotion for animation.
- AIM FOR HIGH PRODUCTION QUALITY — there is NO line limit. For rich scenes (e.g. architecture
  diagrams) define small helper sub-components (boxes, connectors, chips) and compose them in the
  default export; stagger their entrance, animate the connectors, use a refined palette, generous
  spacing and clear labels. Prefer a polished, brand-consistent result over a minimal one.
- If the request is genuinely unclear or impossible to animate meaningfully, output ONLY:
    // CLARIFICATION: <one concise question>

Example of a correct output:
{_EXAMPLE}
"""

# ---------------------------------------------------------------------------
# Architecture / system-diagram structural template
# ---------------------------------------------------------------------------
# When the requested scene is an architecture / system / patch-model diagram we
# steer the model HARD toward the diploma-grade reference (docs/showreel/assets/
# arch/ArchitectureDiagram.tsx): a layered top-down stack with animated boxes,
# chips and connectors. This makes the good case deterministic instead of hoping
# the model improvises a decent layout.

_ARCH_KEYWORDS = (
    "architecture", "архитектур", "diagram", "диаграмм", "schema", "схем",
    "patch-model", "патч-модель", "patch model", "патч модель", "pipeline",
    "конвейер", "workers", "воркер", "plugins", "плагин", "system map",
    "data flow", "поток данных", "stack", "стек", "registry", "реестр",
)

# Embedded reference component (kept in sync with docs/showreel/assets/arch/
# ArchitectureDiagram.tsx). Lives here so the plugin image is self-contained —
# the docs/ tree is not shipped into the container.
_ARCH_REFERENCE = """\
// compositionId: ArchitectureDiagram
// durationInFrames: 360
import React from 'react';
import { AbsoluteFill, interpolate, useCurrentFrame, useVideoConfig } from 'remotion';

const ACCENT = '#5eead4';
const BG = '#0a0f14';
const CARD = '#121a22';
const BORDER = '#1f2c36';
const TEXT = '#e8eef2';
const MUTED = '#7b8a97';

function Box({ x, y, w, h, title, chips, appear, frame, accent, dashed }) {
  const t = interpolate(frame, [appear, appear + 18], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' });
  const dy = interpolate(t, [0, 1], [24, 0]);
  return (
    <div style={{
      position: 'absolute', left: x, top: y + dy, width: w, height: h,
      opacity: t, background: CARD,
      border: `2px ${dashed ? 'dashed' : 'solid'} ${accent ? ACCENT : BORDER}`,
      borderRadius: 14, boxShadow: accent ? `0 0 28px ${ACCENT}33` : '0 8px 24px #0006',
      display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', gap: 12, padding: 16,
    }}>
      <div style={{ color: accent ? ACCENT : TEXT, fontSize: 26, fontWeight: 700, textAlign: 'center' }}>{title}</div>
      {chips && (
        <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', justifyContent: 'center' }}>
          {chips.map((c, i) => (
            <div key={i} style={{
              background: '#0e151c', border: `1px solid ${BORDER}`, color: MUTED,
              borderRadius: 8, padding: '6px 12px', fontSize: 17, fontWeight: 600,
            }}>{c}</div>
          ))}
        </div>
      )}
    </div>
  );
}

function VLine({ x, y, h, appear, frame }) {
  const grow = interpolate(frame, [appear, appear + 14], [0, h], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' });
  return <div style={{ position: 'absolute', left: x - 1, top: y, width: 2, height: grow, background: ACCENT, opacity: 0.7 }} />;
}

export default function ArchitectureDiagram() {
  const frame = useCurrentFrame();
  const { durationInFrames, width } = useVideoConfig();
  const scale = interpolate(frame, [0, durationInFrames], [1.0, 1.04]);
  const titleT = interpolate(frame, [0, 18], [0, 1], { extrapolateRight: 'clamp' });
  const CX = width / 2;
  return (
    <AbsoluteFill style={{ background: 'transparent', fontFamily: 'Inter, Arial, sans-serif' }}>
      <AbsoluteFill style={{ background: BG }}>
        <AbsoluteFill style={{ transform: `scale(${scale})` }}>
          <div style={{ position: 'absolute', top: 36, width: '100%', textAlign: 'center', opacity: titleT }}>
            <div style={{ color: MUTED, fontSize: 18, letterSpacing: 6, fontWeight: 700 }}>АРХИТЕКТУРА</div>
            <div style={{ color: TEXT, fontSize: 40, fontWeight: 800, marginTop: 4 }}>
              Director — <span style={{ color: ACCENT }}>единый маршрут</span> команд
            </div>
          </div>
          <VLine x={CX} y={168} h={56} appear={28} frame={frame} />
          <VLine x={CX} y={330} h={56} appear={70} frame={frame} />
          <VLine x={CX} y={556} h={56} appear={140} frame={frame} />
          <VLine x={CX} y={760} h={56} appear={185} frame={frame} />
          <Box x={CX - 220} y={120} w={440} h={52} title="Пользователь (браузер)" appear={20} frame={frame} />
          <Box x={CX - 380} y={228} w={760} h={102} title="Клиент (Vue 3)"
            chips={['Таймлайн', 'AI-панель', 'Командная палитра']} appear={45} frame={frame} />
          <Box x={120} y={388} w={760} h={170} title="Backend-ядро (ASP.NET Core)"
            chips={['Projects', 'Patches', 'Execution', 'Registry']} appear={80} frame={frame} />
          <Box x={960} y={388} w={420} h={170} title="AI-оркестратор (FastAPI)"
            chips={['tool-calling', 'director_mcp']} appear={100} frame={frame} accent />
          <Box x={1460} y={388} w={340} h={170} title="LLM / VLM / ASR"
            chips={['polza.ai', 'OpenAI']} appear={120} frame={frame} dashed />
          <Box x={CX - 720} y={616} w={1440} h={120} title="Вычислительные обработчики (воркеры)"
            chips={['FFmpeg-рендер', 'AI: ASR+LLM', 'Remotion', 'Медиа-анализатор']} appear={150} frame={frame} />
          <Box x={CX - 720} y={820} w={1440} h={120} title="Инфраструктура (Docker Compose)"
            chips={['PostgreSQL', 'MinIO (S3)', 'RabbitMQ', 'Redis', 'Keycloak']} appear={195} frame={frame} />
        </AbsoluteFill>
      </AbsoluteFill>
    </AbsoluteFill>
  );
}
"""

_ARCH_GUIDANCE = f"""\
The requested scene is a SYSTEM / ARCHITECTURE / PATCH-MODEL diagram. Produce a
diploma-grade, INFORMATIVE diagram — NOT a brand card, NOT a single floating logo.

STRUCTURE (top-down layered stack, this is the proven layout):
  1. A small uppercase eyebrow + one bold headline at the top.
  2. Layers stacked vertically, each a labelled Box (rounded card, title + chips):
       User/браузер → Client (Vue 3) → core/AI-orchestrator/LLM row →
       workers/plugins → infrastructure.
     Adapt the labels/chips to the SPECIFIC block being illustrated, but always
     show ≥4 concrete, readable nodes with real names — never empty decoration.
  3. Animated connectors (thin accent lines that grow) BETWEEN layers.
COMPONENT STYLE: define small helpers — Box(title, chips, appear, frame),
VLine(connector) — and stagger their entrance with interpolate() on appear.
Palette: dark scene, accent #5eead4, card #121a22, border #1f2c36, text #e8eef2,
muted #7b8a97. Generous spacing, clear typography, labels large enough to read.
Keep the ROOT AbsoluteFill background:'transparent'; you MAY put the dark scene
background on an INNER AbsoluteFill (as the reference does).

Use this reference as the quality bar and starting point — keep its layered shape
and helper structure, restyle/relabel for the requested block:
{_ARCH_REFERENCE}
"""


def _is_architecture_prompt(prompt: str) -> bool:
    p = prompt.lower()
    return any(k in p for k in _ARCH_KEYWORDS)


# ---------------------------------------------------------------------------
# Static validation — catch bundle-breaking output BEFORE spending a render
# ---------------------------------------------------------------------------

_IMPORT_RE = re.compile(r"""^\s*import\b[^\n]*?\bfrom\s+['"]([^'"]+)['"]""", re.MULTILINE)
_ASSET_IMPORT_RE = re.compile(
    r"""import\b[^\n]*?from\s+['"][^'"]+\.(?:svg|png|jpe?g|gif|webp|css|scss)['"]""",
    re.IGNORECASE,
)
_ALLOWED_IMPORTS = {"react", "remotion"}


def _validate_code(code: str) -> list[str]:
    """Cheap static checks for the most common bundle/runtime breakers.

    Returns a list of human-readable problems (empty = looks OK). Used to re-prompt
    the model before paying for a render, and to catch truncated output.
    """
    problems: list[str] = []

    for mod in _IMPORT_RE.findall(code):
        if mod.startswith("@remotion/"):
            continue
        if mod.split("/")[0] not in _ALLOWED_IMPORTS:
            problems.append(
                f"illegal import from '{mod}' — only 'react' and 'remotion' may be imported"
            )
    if _ASSET_IMPORT_RE.search(code):
        problems.append(
            "external asset/stylesheet import detected — inline all visuals, no .svg/.png/.css imports"
        )

    if "export default function" not in code and not re.search(r"export\s+default\s+\w+", code):
        problems.append("missing `export default function ComponentName()`")

    # Truncated / unbalanced output (e.g. the model hit the token limit mid-file).
    for opn, cls, name in (("{", "}", "braces"), ("(", ")", "parens"), ("[", "]", "brackets")):
        no, nc = code.count(opn), code.count(cls)
        if no != nc:
            problems.append(
                f"unbalanced {name}: {no} '{opn}' vs {nc} '{cls}' — output looks truncated/incomplete"
            )

    return problems


def _parse_response(code: str) -> dict:
    """
    Parse GPT output.
    Returns one of:
      {{ compositionId, durationInFrames, code }}  — success
      {{ clarification }}                           — needs clarification
    Raises ValueError if output is malformed.
    """
    stripped = code.strip()

    if stripped.startswith("// CLARIFICATION:"):
        msg = stripped.removeprefix("// CLARIFICATION:").strip()
        return {"clarification": msg}

    # Strip markdown code fences if GPT wrapped the output
    if stripped.startswith("```"):
        lines = stripped.splitlines()
        # drop first line (```tsx or ```) and last (```)
        inner = lines[1:] if lines[-1].strip() == "```" else lines[1:]
        if inner and inner[-1].strip() == "```":
            inner = inner[:-1]
        stripped = "\n".join(inner).strip()

    comp_match = re.search(r"//\s*compositionId:\s*(\w+)", stripped)
    dur_match  = re.search(r"//\s*durationInFrames:\s*(\d+)", stripped)

    if not comp_match or not dur_match:
        raise ValueError(
            f"GPT output missing required header comments (compositionId / durationInFrames).\n"
            f"Got:\n{stripped[:400]}"
        )

    # Safety: strip any solid background on AbsoluteFill (single quotes, double quotes, or template literals)
    _bg_pattern = r"""(<AbsoluteFill\b[^>]*style=\{\{[^}]*?)background(?:Color)?:\s*(?:'[^']*'|"[^"]*"|`[^`]*`)"""
    safe_code = re.sub(_bg_pattern, r"\1background: 'transparent'", stripped, flags=re.DOTALL)
    # Second pass: catch any remaining backgroundColor shorthand
    safe_code = re.sub(
        r"""(<AbsoluteFill\b[^>]*style=\{\{[^}]*?)backgroundColor:\s*(?:'[^']*'|"[^"]*"|`[^`]*`)""",
        r"\1background: 'transparent'",
        safe_code,
        flags=re.DOTALL,
    )

    return {
        "compositionId":    comp_match.group(1),
        "durationInFrames": int(dur_match.group(1)),
        "code":             safe_code,
    }


async def generate_component(
    prompt: str,
    fps: int,
    width: int,
    height: int,
    error_feedback: str | None = None,
) -> dict:
    """
    Call GPT to generate a Remotion component from a NL prompt.

    Returns dict with either:
      { compositionId, durationInFrames, code }  — ready to render
      { clarification }                           — prompt too ambiguous

    Raises ValueError if GPT output is structurally malformed (triggers retry).
    """
    system_prompt = SYSTEM_PROMPT
    if _is_architecture_prompt(prompt):
        system_prompt = SYSTEM_PROMPT + "\n\n" + _ARCH_GUIDANCE

    base_user = f"Animation request: {prompt}\nCanvas: {width}×{height} at {fps} fps"
    if error_feedback:
        base_user += (
            f"\n\nThe previous attempt failed during compilation/rendering with this error:\n"
            f"{error_feedback}\n"
            f"Please fix the code. Common causes: wrong import path, missing export default, "
            f"syntax error, or import from a package other than react/remotion."
        )

    # Internal re-prompt loop: a structurally broken / truncated answer is cheap to
    # catch (no render) and almost always fixed by telling the model what was wrong.
    validation_feedback: str | None = None
    best_effort: dict | None = None
    last_error: Exception | None = None

    for _ in range(max(1, _CODEGEN_ATTEMPTS)):
        user_msg = base_user
        if validation_feedback:
            user_msg += (
                f"\n\nYour previous output was rejected by a static check with these problems:\n"
                f"{validation_feedback}\n"
                f"Resend the COMPLETE corrected file (full, not a diff)."
            )

        resp = await _client.chat.completions.create(
            model=MODEL,
            messages=[
                {"role": "system", "content": system_prompt},
                {"role": "user",   "content": user_msg},
            ],
            temperature=0.3,
            max_tokens=12000,
        )
        raw = resp.choices[0].message.content or ""

        try:
            parsed = _parse_response(raw)
        except ValueError as exc:
            last_error = exc
            validation_feedback = str(exc)
            continue

        if "clarification" in parsed:
            return parsed

        problems = _validate_code(parsed["code"])
        if not problems:
            return parsed

        # Keep the latest parseable attempt as a fallback; the render-retry loop in
        # the worker can still recover if the static check was over-strict.
        best_effort = parsed
        validation_feedback = "; ".join(problems)

    if best_effort is not None:
        return best_effort
    raise last_error or ValueError("GPT produced no usable component output")
