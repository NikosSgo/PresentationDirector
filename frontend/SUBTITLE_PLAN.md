# Subtitle System — Implementation Plan

## Architecture

Subtitles are a **track with objects** (like video clips), not a file.
VTT/SRT = storage/export format only.

```
SubtitleTrack
  ├── style (global)            ← font, color, position
  └── cues[]
        ├── id, startMs, endMs, text
        └── style? (per-cue override — advanced)
```

## Layers

### Layer 1 — SubtitleStore (Pinia)
Replaces `activeSubtitleVtt: string` in editorStore.

```typescript
interface SubtitleCue { id, startMs, endMs, text }
interface SubtitleStyle {
  fontName, fontSize, bold,
  primaryColor, outlineColor, outlineWidth,
  bgColor, bgOpacity,
  position,  // 'bottom-center' | 'top-center' | etc.
  marginBottom, marginSide
}
interface SubtitleTrackState {
  assetId: string | null
  cues: SubtitleCue[]
  style: SubtitleStyle
  isDirty: boolean
  selectedCueId: string | null
}
```

VTT/SRT → parse into cues on load.
Edits → local state only.
Save via new `add-subtitle-track` patch ("Apply changes").

### Layer 2 — SubtitleOverlay.vue (replaces `<track>`)
Absolute `<div>` over `<video>`:
- Watches player currentTime (rAF loop)
- Finds active cues
- Renders text via CSS (full style control)
- No native browser CC quirks

Solves "no subtitles in LIVE" + pixel-perfect style preview.

### Layer 3 — Subtitle Track in timeline
New "S" row below all V-tracks:
```
V1  [ ──── video clip ────────────────── ]
 S  [Hello] [how are you?] [today we... ]
```
- Each cue = block proportional to duration
- Click → selects cue, Inspector shows editor
- Drag edge → resize (change endMs/startMs)
- Click empty + "I" → new cue at playhead

### Layer 4 — Inspector (cue selected)
```
[ textarea: subtitle text ]
Start: [00:00:05.400]  End: [00:00:08.200]
[ Split at playhead ]  [ Delete cue ]
```

### Layer 5 — Style Panel (track selected)
```
Font: [Arial]  Size: [22]
Text color: [■]  Outline: [■]  Width: [2]
Background: [■]  Opacity: [slider]
Position: [ ↖ ↑ ↗ ]
           [ ← · → ]
           [ ↙ ↓ ↘ ]
Bold [x]  Italic [ ]
```
9-position picker (CapCut/TikTok style).
Changes → instant preview via overlay.

### Layer 6 — Save ("Apply changes")
```
[ + Add cue ] [ Apply changes ]
                    ↓
       new add-subtitle-track patch
       Worker → new VTT asset in MinIO
       Source Media updates
```
`isDirty = true` → show "Apply changes" button.

### Layer 7 — Hard burn-in (export)
- Generate ASS file (not SRT) — supports font/color/outline/position
- FFmpeg: `-vf ass=subtitles.ass`
- SubtitleStyle → ASS format conversion in worker

## Execution Order

| # | What | Files | Result |
|---|------|-------|--------|
| 1 | SubtitleStore | `stores/subtitleStore.ts` | Data layer, VTT parse |
| 2 | SubtitleOverlay.vue | `components/editor/SubtitleOverlay.vue` | LIVE subtitles work |
| 3 | Wire overlay into PreviewPanel | `PreviewPanel.vue` | Replace `<track>` |
| 4 | SubtitleTrackRow in timeline | `components/editor/SubtitleTrackRow.vue` | Cues visible on track |
| 5 | Wire track into TimelinePanel | `TimelinePanel.vue` / editor page | Shows S track |
| 6 | Cue inspector (text + timing edit) | `Inspector` area | Editing works |
| 7 | Style Panel + Apply button | `SubtitleStylePanel.vue` | Styling + save |
| 8 | ASS burn-in in worker | `StandardWorkerExecutionTaskHandler.cs` | Final export |

Steps 1–6: frontend only.
Step 7: minor backend (existing worker SRT→VTT path gets ASS path).
Step 8: backend only for export.

## Key Decisions
- **No per-edit patches** — edits are local until "Apply". "Apply" creates one new patch.
- **ASS for burn-in** — SRT can't carry styling. ASS can do everything.
- **rAF renderer** — 60fps subtitle position sync without native CC limitations.
- **SubtitleStore is source of truth** — editorStore only holds `hasSubtitleTrack: boolean`.
