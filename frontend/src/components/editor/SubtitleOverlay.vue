<script setup lang="ts">
import { computed } from 'vue'
import { useSubtitleStore } from '@/stores/subtitle'
import type { SubtitleStyle } from '@/stores/subtitle'

const props = defineProps<{
  currentTimeMs: number
  containerWidth: number
  containerHeight: number
}>()

const subtitleStore = useSubtitleStore()

const activeCues = computed(() =>
  subtitleStore.visible ? subtitleStore.activeCuesAt(props.currentTimeMs) : [],
)

/** Convert hex color "#RRGGBB" to "r,g,b" string for rgba() */
function hexToRgb(hex: string): string {
  const h = hex.replace('#', '')
  const r = parseInt(h.slice(0, 2), 16)
  const g = parseInt(h.slice(2, 4), 16)
  const b = parseInt(h.slice(4, 6), 16)
  return `${r},${g},${b}`
}

const scaleFactor = computed(() => {
  if (props.containerHeight <= 0) return 1
  return props.containerHeight / 540
})

const cuePositionStyle = computed((): Record<string, string> => {
  const s: SubtitleStyle = subtitleStore.style
  const mb = s.marginBottom
  const ms = s.marginSide

  switch (s.position) {
    case 'bottom-center':
      return {
        bottom: mb + 'px',
        left: '50%',
        transform: 'translateX(-50%)',
        textAlign: 'center',
      }
    case 'bottom-left':
      return {
        bottom: mb + 'px',
        left: ms + 'px',
        textAlign: 'left',
      }
    case 'bottom-right':
      return {
        bottom: mb + 'px',
        right: ms + 'px',
        textAlign: 'right',
      }
    case 'top-center':
      return {
        top: mb + 'px',
        left: '50%',
        transform: 'translateX(-50%)',
        textAlign: 'center',
      }
    case 'top-left':
      return {
        top: mb + 'px',
        left: ms + 'px',
        textAlign: 'left',
      }
    case 'top-right':
      return {
        top: mb + 'px',
        right: ms + 'px',
        textAlign: 'right',
      }
    case 'center':
      return {
        top: '50%',
        left: '50%',
        transform: 'translate(-50%, -50%)',
        textAlign: 'center',
      }
    case 'center-left':
      return {
        top: '50%',
        left: ms + 'px',
        transform: 'translateY(-50%)',
        textAlign: 'left',
      }
    case 'center-right':
      return {
        top: '50%',
        right: ms + 'px',
        transform: 'translateY(-50%)',
        textAlign: 'right',
      }
    default:
      return {
        bottom: mb + 'px',
        left: '50%',
        transform: 'translateX(-50%)',
        textAlign: 'center',
      }
  }
})

const textStyle = computed((): Record<string, string> => {
  const s: SubtitleStyle = subtitleStore.style
  const scale = scaleFactor.value
  const fontSize = Math.round(s.fontSize * scale)

  // Build text-shadow for outline
  const ow = s.outlineWidth
  const oc = s.outlineColor
  let textShadow = 'none'
  if (ow > 0) {
    const shadows: string[] = []
    for (let dx = -ow; dx <= ow; dx++) {
      for (let dy = -ow; dy <= ow; dy++) {
        if (dx === 0 && dy === 0) continue
        shadows.push(`${dx}px ${dy}px 0 ${oc}`)
      }
    }
    textShadow = shadows.join(', ')
  }

  const styles: Record<string, string> = {
    fontFamily: s.fontName,
    fontSize: fontSize + 'px',
    fontWeight: s.bold ? 'bold' : 'normal',
    color: s.primaryColor,
    textShadow,
    lineHeight: '1.3',
    display: 'inline-block',
    maxWidth: (props.containerWidth > 0 ? props.containerWidth * 0.9 : 800) + 'px',
  }

  if (s.bgOpacity > 0) {
    styles.backgroundColor = `rgba(${hexToRgb(s.bgColor)},${s.bgOpacity})`
    styles.padding = '2px 6px'
    styles.borderRadius = '2px'
  }

  return styles
})
</script>

<template>
  <div class="absolute inset-0 pointer-events-none overflow-hidden">
    <div
      v-for="cue in activeCues"
      :key="cue.id"
      class="absolute"
      :style="cuePositionStyle"
    >
      <span :style="textStyle">
        <template v-for="(line, idx) in cue.text.split('\n')" :key="idx">
          <br v-if="idx > 0" />{{ line }}
        </template>
      </span>
    </div>
  </div>
</template>
