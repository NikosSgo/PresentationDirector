<script setup lang="ts">
import { ref, watch } from 'vue'
import AppModal from '@/components/ui/AppModal.vue'
import AppButton from '@/components/ui/AppButton.vue'

// Inspector form for a timeline text overlay (lower-third / title / callout).
// Replaces the old window.prompt flow: full control over copy, timing, placement,
// styling and entrance animation before the add-text op is queued.
const props = defineProps<{
  open: boolean
  /** Timeline seconds to seed Start from (the playhead). */
  defaultStart: number
}>()

const emit = defineEmits<{
  close: []
  submit: [payload: {
    text: string
    fontSize: number
    color: string
    x: number
    y: number
    startSeconds: number
    durationSeconds: number
    outlineWidth: number
    outlineColor: string
    backgroundColor?: string
    backgroundOpacity: number
    bold: boolean
    animation: string
  }]
}>()

const ANIMATIONS = [
  { value: 'fade', label: 'Fade in/out' },
  { value: 'slide-up', label: 'Slide up + fade' },
  { value: 'none', label: 'None (cut)' },
]

const text = ref('')
const fontSize = ref(48)
const color = ref('#FFFFFF')
const x = ref(0.5)
const y = ref(0.85)
const startSeconds = ref(0)
const durationSeconds = ref(3)
const bold = ref(true)
const outlineWidth = ref(2)
const outlineColor = ref('#000000')
const useBackground = ref(false)
const backgroundColor = ref('#000000')
const backgroundOpacity = ref(0.5)
const animation = ref('fade')

// Reset to sensible defaults each time the modal opens; seed Start from the playhead.
watch(() => props.open, (open) => {
  if (!open) return
  text.value = ''
  fontSize.value = 48
  color.value = '#FFFFFF'
  x.value = 0.5
  y.value = 0.85
  startSeconds.value = Math.max(0, Math.round(props.defaultStart * 10) / 10)
  durationSeconds.value = 3
  bold.value = true
  outlineWidth.value = 2
  outlineColor.value = '#000000'
  useBackground.value = false
  backgroundColor.value = '#000000'
  backgroundOpacity.value = 0.5
  animation.value = 'fade'
})

function handleSubmit() {
  const value = text.value.trim()
  if (!value) return
  emit('submit', {
    text: value,
    fontSize: fontSize.value,
    color: color.value,
    x: x.value,
    y: y.value,
    startSeconds: Math.max(0, startSeconds.value),
    durationSeconds: Math.max(0.1, durationSeconds.value),
    outlineWidth: outlineWidth.value,
    outlineColor: outlineColor.value,
    backgroundColor: useBackground.value ? backgroundColor.value : undefined,
    backgroundOpacity: backgroundOpacity.value,
    bold: bold.value,
    animation: animation.value,
  })
  emit('close')
}

const inputCls =
  'w-full h-8 px-2 rounded-md bg-sink border border-surface-border text-xs text-text-strong font-mono outline-none focus:border-accent/50 transition-colors'
const labelCls = 'text-[0.6rem] text-text-muted/70 uppercase tracking-wider'
</script>

<template>
  <AppModal :open="open" title="Add text overlay" size="sm" :closable="true" @close="emit('close')">
    <div class="space-y-3">
      <label class="flex flex-col gap-1">
        <span :class="labelCls">Text</span>
        <textarea
          v-model="text"
          rows="2"
          placeholder="Title, lower-third or callout…"
          :class="[inputCls, 'h-auto py-1.5 resize-y']"
          @keydown.enter.exact.prevent="handleSubmit"
        />
      </label>

      <!-- Timing -->
      <div class="grid grid-cols-2 gap-3">
        <label class="flex flex-col gap-1">
          <span :class="labelCls">Start (s)</span>
          <input type="number" min="0" step="0.1" v-model.number="startSeconds" :class="inputCls" />
        </label>
        <label class="flex flex-col gap-1">
          <span :class="labelCls">Duration (s)</span>
          <input type="number" min="0.1" step="0.1" v-model.number="durationSeconds" :class="inputCls" />
        </label>
      </div>

      <!-- Placement -->
      <div class="grid grid-cols-2 gap-3">
        <label class="flex flex-col gap-1">
          <span :class="labelCls">Position X {{ (x * 100).toFixed(0) }}%</span>
          <input type="range" min="0" max="1" step="0.01" v-model.number="x" class="h-1 accent-accent cursor-pointer" />
        </label>
        <label class="flex flex-col gap-1">
          <span :class="labelCls">Position Y {{ (y * 100).toFixed(0) }}%</span>
          <input type="range" min="0" max="1" step="0.01" v-model.number="y" class="h-1 accent-accent cursor-pointer" />
        </label>
      </div>

      <!-- Type styling -->
      <div class="grid grid-cols-2 gap-3">
        <label class="flex flex-col gap-1">
          <span :class="labelCls">Font size</span>
          <input type="number" min="8" max="200" step="1" v-model.number="fontSize" :class="inputCls" />
        </label>
        <label class="flex flex-col gap-1">
          <span :class="labelCls">Color</span>
          <input type="color" v-model="color" class="w-full h-8 rounded-md bg-sink border border-surface-border cursor-pointer" />
        </label>
      </div>

      <div class="grid grid-cols-2 gap-3">
        <label class="flex flex-col gap-1">
          <span :class="labelCls">Outline width</span>
          <input type="number" min="0" max="20" step="0.5" v-model.number="outlineWidth" :class="inputCls" />
        </label>
        <label class="flex flex-col gap-1">
          <span :class="labelCls">Outline color</span>
          <input type="color" v-model="outlineColor" class="w-full h-8 rounded-md bg-sink border border-surface-border cursor-pointer" />
        </label>
      </div>

      <!-- Animation + bold -->
      <div class="grid grid-cols-2 gap-3 items-end">
        <label class="flex flex-col gap-1">
          <span :class="labelCls">Animation</span>
          <select v-model="animation" :class="[inputCls, 'cursor-pointer']">
            <option v-for="a in ANIMATIONS" :key="a.value" :value="a.value">{{ a.label }}</option>
          </select>
        </label>
        <label class="flex items-center gap-2 h-8 text-xs text-text-muted cursor-pointer">
          <input type="checkbox" class="accent-accent" v-model="bold" />
          Bold
        </label>
      </div>

      <!-- Optional background box -->
      <div class="space-y-2 pt-1 border-t border-surface-border/40">
        <label class="flex items-center gap-2 text-xs text-text-muted cursor-pointer">
          <input type="checkbox" class="accent-accent" v-model="useBackground" />
          Background box
        </label>
        <div v-if="useBackground" class="grid grid-cols-2 gap-3">
          <label class="flex flex-col gap-1">
            <span :class="labelCls">Box color</span>
            <input type="color" v-model="backgroundColor" class="w-full h-8 rounded-md bg-sink border border-surface-border cursor-pointer" />
          </label>
          <label class="flex flex-col gap-1">
            <span :class="labelCls">Box opacity {{ (backgroundOpacity * 100).toFixed(0) }}%</span>
            <input type="range" min="0" max="1" step="0.05" v-model.number="backgroundOpacity" class="h-1 accent-accent cursor-pointer" />
          </label>
        </div>
      </div>
    </div>

    <template #footer>
      <AppButton variant="ghost" size="sm" @click="emit('close')">Cancel</AppButton>
      <AppButton variant="primary" size="sm" :disabled="!text.trim()" @click="handleSubmit">
        Add text
      </AppButton>
    </template>
  </AppModal>
</template>
