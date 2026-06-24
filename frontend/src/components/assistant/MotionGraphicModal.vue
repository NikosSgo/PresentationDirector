<script setup lang="ts">
import { ref, computed } from 'vue'
import AppModal from '@/components/ui/AppModal.vue'
import AppButton from '@/components/ui/AppButton.vue'

const props = defineProps<{
  open: boolean
  defaultStartSeconds?: number
}>()

const emit = defineEmits<{
  close: []
  generate: [{ prompt: string; startSeconds: number; durationSeconds: number; width: number; height: number; fps: number }]
}>()

const prompt = ref('')
const startSeconds = ref(props.defaultStartSeconds ?? 0)
const showAdvanced = ref(false)
const durationSeconds = ref(5)
const width = ref(960)
const height = ref(540)
const fps = ref(24)

const EXAMPLES = [
  'Countdown timer from 10 to 0, green turns red at the end',
  'Lower third: "John Doe — Senior Engineer" slides in from the right',
  'Chapter title card with fade-in: "Part 2: Setup"',
  'Outro card — "Thanks for watching!" with spring bounce',
  'Breaking news ticker scrolling left: "Live: Network Configuration"',
  'Pulsing record button indicator, red dot blinking',
]

const canGenerate = computed(() => prompt.value.trim().length > 3)

function useExample(ex: string) {
  prompt.value = ex
}

function submit() {
  if (!canGenerate.value) return
  emit('generate', {
    prompt: prompt.value.trim(),
    startSeconds: Number(startSeconds.value),
    durationSeconds: Number(durationSeconds.value),
    width: Number(width.value),
    height: Number(height.value),
    fps: Number(fps.value),
  })
  prompt.value = ''
}

function onClose() {
  prompt.value = ''
  emit('close')
}
</script>

<template>
  <AppModal :open="open" title="Motion Graphic Generator" size="md" @close="onClose">
    <div class="space-y-4">

      <!-- Prompt area -->
      <div class="space-y-1.5">
        <label class="text-[11px] font-semibold tracking-widest uppercase text-text-muted">Animation prompt</label>
        <div class="relative group">
          <!-- Glow border on focus -->
          <div class="absolute -inset-[1px] rounded-lg opacity-0 group-focus-within:opacity-100 transition-opacity duration-300
                       bg-gradient-to-br from-violet-500/40 via-fuchsia-500/30 to-cyan-500/40 blur-[2px]" />
          <textarea
            v-model="prompt"
            rows="3"
            placeholder="Describe the animation in plain language…"
            class="relative w-full rounded-lg bg-sink border border-surface-border
                   px-3.5 py-2.5 text-sm text-text-strong placeholder:text-text-muted/40
                   focus:outline-none focus:border-violet-500/50 resize-none
                   transition-colors duration-150 font-mono leading-relaxed"
            @keydown.meta.enter="submit"
            @keydown.ctrl.enter="submit"
          />
        </div>
        <p class="text-[10px] text-text-muted/50">GPT writes Remotion TypeScript · Renders VP8/RGBA WebM · Applies as ffmpeg overlay</p>
      </div>

      <!-- Example prompts -->
      <div class="space-y-1.5">
        <p class="text-[10px] font-semibold tracking-widest uppercase text-text-muted/60">Examples</p>
        <div class="flex flex-wrap gap-1.5">
          <button
            v-for="ex in EXAMPLES"
            :key="ex"
            class="text-[11px] text-text-muted bg-raise border border-surface-border/60
                   hover:border-violet-500/40 hover:text-text-strong hover:bg-raise-strong
                   rounded-full px-2.5 py-1 transition-all duration-150 text-left"
            @click="useExample(ex)"
          >
            {{ ex }}
          </button>
        </div>
      </div>

      <!-- Start time -->
      <div class="flex items-center gap-4">
        <div class="flex-1 space-y-1">
          <label class="text-[11px] font-semibold tracking-widest uppercase text-text-muted">Start at (seconds)</label>
          <input
            v-model.number="startSeconds"
            type="number"
            min="0"
            step="0.1"
            class="w-full rounded-lg bg-sink border border-surface-border px-3 py-2
                   text-sm text-text-strong focus:outline-none focus:border-violet-500/50
                   transition-colors duration-150 tabular-nums"
          />
          <p class="text-[10px] text-text-muted/50">Playhead position pre-filled</p>
        </div>
        <div class="flex-1 space-y-1">
          <label class="text-[11px] font-semibold tracking-widest uppercase text-text-muted">Duration (s, hint)</label>
          <input
            v-model.number="durationSeconds"
            type="number"
            min="1"
            max="30"
            step="0.5"
            class="w-full rounded-lg bg-sink border border-surface-border px-3 py-2
                   text-sm text-text-strong focus:outline-none focus:border-violet-500/50
                   transition-colors duration-150 tabular-nums"
          />
          <p class="text-[10px] text-text-muted/50">GPT may override</p>
        </div>
      </div>

      <!-- Advanced toggle -->
      <button
        class="flex items-center gap-1.5 text-[11px] text-text-muted/60 hover:text-text-muted transition-colors"
        @click="showAdvanced = !showAdvanced"
      >
        <svg
          width="10" height="10" viewBox="0 0 24 24" fill="none"
          stroke="currentColor" stroke-width="2.5"
          class="transition-transform duration-200"
          :class="showAdvanced ? 'rotate-90' : ''"
        >
          <polyline points="9 18 15 12 9 6"/>
        </svg>
        Advanced (resolution, fps)
      </button>

      <div v-if="showAdvanced" class="grid grid-cols-3 gap-3">
        <div class="space-y-1">
          <label class="text-[10px] uppercase tracking-widest text-text-muted/60">Width</label>
          <input v-model.number="width" type="number" step="16"
            class="w-full rounded-lg bg-sink border border-surface-border px-2.5 py-1.5
                   text-sm text-text-strong focus:outline-none focus:border-violet-500/50 transition-colors tabular-nums" />
        </div>
        <div class="space-y-1">
          <label class="text-[10px] uppercase tracking-widest text-text-muted/60">Height</label>
          <input v-model.number="height" type="number" step="16"
            class="w-full rounded-lg bg-sink border border-surface-border px-2.5 py-1.5
                   text-sm text-text-strong focus:outline-none focus:border-violet-500/50 transition-colors tabular-nums" />
        </div>
        <div class="space-y-1">
          <label class="text-[10px] uppercase tracking-widest text-text-muted/60">FPS</label>
          <input v-model.number="fps" type="number" min="12" max="60"
            class="w-full rounded-lg bg-sink border border-surface-border px-2.5 py-1.5
                   text-sm text-text-strong focus:outline-none focus:border-violet-500/50 transition-colors tabular-nums" />
        </div>
      </div>
    </div>

    <template #footer>
      <AppButton variant="ghost" size="sm" @click="onClose">Cancel</AppButton>
      <AppButton
        variant="primary"
        size="sm"
        :disabled="!canGenerate"
        class="relative overflow-hidden"
        @click="submit"
      >
        <span class="relative z-10 flex items-center gap-1.5">
          <svg width="13" height="13" viewBox="0 0 24 24" fill="currentColor">
            <path d="M12 2l1.5 6.5L20 10l-6.5 1.5L12 18l-1.5-6.5L4 10l6.5-1.5z"/>
          </svg>
          Generate animation
        </span>
        <!-- shimmer sweep on hover -->
        <span class="absolute inset-0 bg-gradient-to-r from-transparent via-raise-strong to-transparent
                     translate-x-[-200%] group-hover:translate-x-[200%] transition-transform duration-700" />
      </AppButton>
    </template>
  </AppModal>
</template>
