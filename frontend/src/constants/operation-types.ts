// Operation type constants for Director video editor.
// Backend and frontend share the same string identifiers — no enum needed.
// Add new operation types here, then register on backend in Program.cs seed + validation in DirectorPatchHandlers.cs.

export const OP = {
  // ── Track operations ──
  ADD_TRACK: 'add-track',
  UPDATE_TRACK: 'update-track',
  REMOVE_TRACK: 'remove-track',
  REORDER_TRACK: 'reorder-track',

  // ── Clip operations ──
  ADD_ASSET_TO_TIMELINE: 'add-asset-to-timeline',
  TRIM_CLIP: 'trim-clip',
  MOVE_CLIP: 'move-clip',
  REMOVE_CLIP: 'remove-clip',
  SPLIT_CLIP: 'split-clip',
  SET_CLIP_SPEED: 'set-clip-speed',
  SET_CLIP_VOLUME: 'set-clip-volume',
  SET_CLIP_TRANSFORM: 'set-clip-transform',
  SET_CLIP_ENABLED: 'set-clip-enabled',
  SET_CLIP_MOTION_BLUR: 'set-clip-motion-blur',
  SET_CLIP_FADE: 'set-clip-fade',

  // ── Transition operations ──
  ADD_TRANSITION: 'add-transition',
  UPDATE_TRANSITION: 'update-transition',
  REMOVE_TRANSITION: 'remove-transition',

  // ── Marker / Work area operations ──
  ADD_MARKER: 'add-marker',
  REMOVE_MARKER: 'remove-marker',
  SET_WORK_AREA: 'set-work-area',

  // ── Render / Export ──
  RENDER_PREVIEW: 'render-preview',
  EXPORT_VIDEO: 'export-video',

  // ── Keyframe operations ──
  ADD_KEYFRAME: 'add-keyframe',
  REMOVE_KEYFRAME: 'remove-keyframe',

  // ── High-level camera ──
  ADD_KEN_BURNS: 'add-ken-burns',
  ADD_FOCUS_REGION: 'add-focus-region',

  // ── Spotlight (focus-blur) ──
  ADD_SPOTLIGHT: 'add-spotlight',
  REMOVE_SPOTLIGHT: 'remove-spotlight',

  // ── Text overlay ──
  ADD_TEXT: 'add-text',
  REMOVE_TEXT: 'remove-text',

  // ── Merge ──
  MERGE_CLIPS: 'merge-clips',

  // ── Plugin operations ──
  DETECT_SCENES: 'detect-scenes',
  GENERATE_THUMBNAIL: 'generate-thumbnail',
} as const

export type OperationType = (typeof OP)[keyof typeof OP]
