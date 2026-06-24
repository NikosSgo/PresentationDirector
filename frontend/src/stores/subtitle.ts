import { defineStore } from 'pinia'
import { ref, computed } from 'vue'

export interface SubtitleCue {
  id: string
  startMs: number
  endMs: number
  text: string
}

export interface SubtitleStyle {
  fontName: string
  fontSize: number
  bold: boolean
  primaryColor: string   // hex e.g. '#FFFFFF'
  outlineColor: string   // hex e.g. '#000000'
  outlineWidth: number
  bgColor: string        // hex
  bgOpacity: number      // 0–1
  position: 'bottom-center' | 'bottom-left' | 'bottom-right' | 'top-center' | 'top-left' | 'top-right' | 'center' | 'center-left' | 'center-right'
  marginBottom: number   // px from bottom (or top)
  marginSide: number     // px from side
}

export const DEFAULT_SUBTITLE_STYLE: SubtitleStyle = {
  fontName: 'Arial',
  fontSize: 22,
  bold: false,
  primaryColor: '#FFFFFF',
  outlineColor: '#000000',
  outlineWidth: 2,
  bgColor: '#000000',
  bgOpacity: 0,
  position: 'bottom-center',
  marginBottom: 60,
  marginSide: 40,
}

/** Parse VTT timestamp "HH:MM:SS.mmm" → milliseconds */
function parseVttTimestamp(ts: string): number {
  const parts = ts.trim().split(':')
  if (parts.length === 3) {
    const hh = parseInt(parts[0], 10)
    const mm = parseInt(parts[1], 10)
    const [ss, ms] = parts[2].split('.')
    return hh * 3_600_000 + mm * 60_000 + parseInt(ss, 10) * 1000 + parseInt((ms ?? '0').padEnd(3, '0').slice(0, 3), 10)
  }
  if (parts.length === 2) {
    const mm = parseInt(parts[0], 10)
    const [ss, ms] = parts[1].split('.')
    return mm * 60_000 + parseInt(ss, 10) * 1000 + parseInt((ms ?? '0').padEnd(3, '0').slice(0, 3), 10)
  }
  return 0
}

/** Format milliseconds → SRT timestamp "HH:MM:SS,mmm" */
function formatSrtTimestamp(ms: number): string {
  const totalMs = Math.max(0, Math.round(ms))
  const hh = Math.floor(totalMs / 3_600_000)
  const mm = Math.floor((totalMs % 3_600_000) / 60_000)
  const ss = Math.floor((totalMs % 60_000) / 1000)
  const millis = totalMs % 1000
  return `${String(hh).padStart(2, '0')}:${String(mm).padStart(2, '0')}:${String(ss).padStart(2, '0')},${String(millis).padStart(3, '0')}`
}

export const useSubtitleStore = defineStore('subtitle', () => {
  const cues = ref<SubtitleCue[]>([])
  const style = ref<SubtitleStyle>({ ...DEFAULT_SUBTITLE_STYLE })
  const assetId = ref<string | null>(null)
  const isDirty = ref(false)
  const selectedCueId = ref<string | null>(null)
  const visible = ref(true)

  /** Parse VTT string → cues[] */
  function loadFromVtt(vtt: string, srcAssetId?: string) {
    const newCues: SubtitleCue[] = []
    const lines = vtt.replace(/\r\n/g, '\n').split('\n')

    let i = 0
    // Skip WEBVTT header
    while (i < lines.length && !lines[i].includes('-->')) i++

    while (i < lines.length) {
      const line = lines[i].trim()
      // Look for a cue timing line
      if (line.includes('-->')) {
        const arrowIdx = line.indexOf('-->')
        const startStr = line.slice(0, arrowIdx).trim()
        // End may have position cue settings after the timestamp — take only the time part
        const endPart = line.slice(arrowIdx + 3).trim().split(/\s+/)[0]
        const startMs = parseVttTimestamp(startStr)
        const endMs = parseVttTimestamp(endPart)

        // Collect text lines until blank line or EOF
        const textLines: string[] = []
        i++
        while (i < lines.length && lines[i].trim() !== '') {
          textLines.push(lines[i])
          i++
        }

        if (textLines.length > 0) {
          newCues.push({
            id: crypto.randomUUID(),
            startMs,
            endMs,
            text: textLines.join('\n'),
          })
        }
      } else {
        i++
      }
    }

    cues.value = newCues
    assetId.value = srcAssetId ?? null
    isDirty.value = false
    selectedCueId.value = null
  }

  /** Serialize cues[] → SRT string */
  function toSrt(): string {
    return cues.value
      .slice()
      .sort((a, b) => a.startMs - b.startMs)
      .map((cue, idx) => {
        return `${idx + 1}\n${formatSrtTimestamp(cue.startMs)} --> ${formatSrtTimestamp(cue.endMs)}\n${cue.text}`
      })
      .join('\n\n')
  }

  function updateCueText(id: string, text: string) {
    const cue = cues.value.find(c => c.id === id)
    if (cue) {
      cue.text = text
      isDirty.value = true
    }
  }

  function updateCueTiming(id: string, startMs: number, endMs: number) {
    const cue = cues.value.find(c => c.id === id)
    if (cue) {
      cue.startMs = startMs
      cue.endMs = endMs
      isDirty.value = true
    }
  }

  function deleteCue(id: string) {
    const idx = cues.value.findIndex(c => c.id === id)
    if (idx >= 0) {
      cues.value.splice(idx, 1)
      if (selectedCueId.value === id) selectedCueId.value = null
      isDirty.value = true
    }
  }

  function addCue(startMs: number, endMs: number, text = '') {
    const newCue: SubtitleCue = {
      id: crypto.randomUUID(),
      startMs,
      endMs,
      text,
    }
    cues.value.push(newCue)
    cues.value.sort((a, b) => a.startMs - b.startMs)
    isDirty.value = true
    return newCue
  }

  /** Get cues active at a given time in ms */
  function activeCuesAt(timeMs: number): SubtitleCue[] {
    return cues.value.filter(c => timeMs >= c.startMs && timeMs < c.endMs)
  }

  function updateStyle(partial: Partial<SubtitleStyle>) {
    style.value = { ...style.value, ...partial }
    isDirty.value = true
  }

  function clear() {
    cues.value = []
    assetId.value = null
    isDirty.value = false
    selectedCueId.value = null
  }

  function markClean() {
    isDirty.value = false
  }

  const selectedCue = computed(() => cues.value.find(c => c.id === selectedCueId.value) ?? null)
  const hasCues = computed(() => cues.value.length > 0)

  return {
    cues,
    style,
    assetId,
    isDirty,
    selectedCueId,
    visible,
    selectedCue,
    hasCues,
    loadFromVtt,
    toSrt,
    updateCueText,
    updateCueTiming,
    deleteCue,
    addCue,
    activeCuesAt,
    updateStyle,
    clear,
    markClean,
  }
})
