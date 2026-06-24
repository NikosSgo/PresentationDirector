<script setup lang="ts">
import { computed } from 'vue'
import { useSubtitleStore } from '@/stores/subtitle'
import type { SubtitleStyle } from '@/stores/subtitle'

const emit = defineEmits<{
  applyChanges: []
}>()

const subtitleStore = useSubtitleStore()

// Expose the style ref directly for v-model bindings
const style = computed(() => subtitleStore.style)

function markDirty() {
  subtitleStore.isDirty = true
}

function setPosition(pos: SubtitleStyle['position']) {
  subtitleStore.updateStyle({ position: pos })
}

const positions: { value: SubtitleStyle['position']; label: string }[] = [
  { value: 'top-left', label: '↖' },
  { value: 'top-center', label: '↑' },
  { value: 'top-right', label: '↗' },
  { value: 'center-left', label: '←' },
  { value: 'center', label: '·' },
  { value: 'center-right', label: '→' },
  { value: 'bottom-left', label: '↙' },
  { value: 'bottom-center', label: '↓' },
  { value: 'bottom-right', label: '↘' },
]
</script>

<template>
  <div class="p-3 space-y-3 border-t border-surface-border">
    <div class="flex items-center justify-between">
      <p class="text-[0.6rem] font-bold tracking-wider uppercase text-teal-400">Subtitle Style</p>
      <button
        v-if="subtitleStore.isDirty"
        class="text-[0.55rem] px-2 py-0.5 rounded bg-teal-500/20 border border-teal-500/40 text-teal-300 hover:bg-teal-500/30 transition-colors"
        @click="emit('applyChanges')"
      >
        Apply ↑
      </button>
    </div>

    <!-- Font -->
    <div class="grid grid-cols-2 gap-2">
      <div>
        <label class="text-[0.55rem] text-text-muted block mb-0.5">Font</label>
        <select
          v-model="style.fontName"
          class="w-full bg-surface-border/30 rounded px-2 py-1 text-xs text-text-strong border border-surface-border/50 focus:outline-none"
          @change="markDirty"
        >
          <option>Arial</option>
          <option>Helvetica</option>
          <option>Georgia</option>
          <option>Impact</option>
          <option>Courier New</option>
          <option>Verdana</option>
        </select>
      </div>
      <div>
        <label class="text-[0.55rem] text-text-muted block mb-0.5">Size</label>
        <input
          v-model.number="style.fontSize"
          type="number"
          min="10"
          max="72"
          class="w-full bg-surface-border/30 rounded px-2 py-1 text-xs text-text-strong border border-surface-border/50 focus:outline-none"
          @input="markDirty"
        />
      </div>
    </div>

    <!-- Colors row -->
    <div class="flex items-center gap-3 flex-wrap">
      <div class="flex items-center gap-1.5">
        <label class="text-[0.55rem] text-text-muted">Text</label>
        <input
          type="color"
          v-model="style.primaryColor"
          class="w-6 h-6 rounded cursor-pointer border-0 bg-transparent"
          @input="markDirty"
        />
      </div>
      <div class="flex items-center gap-1.5">
        <label class="text-[0.55rem] text-text-muted">Outline</label>
        <input
          type="color"
          v-model="style.outlineColor"
          class="w-6 h-6 rounded cursor-pointer border-0 bg-transparent"
          @input="markDirty"
        />
        <input
          v-model.number="style.outlineWidth"
          type="number"
          min="0"
          max="8"
          class="w-8 bg-surface-border/30 rounded px-1 py-0.5 text-xs text-text-strong text-center border border-surface-border/50 focus:outline-none"
          @input="markDirty"
        />
      </div>
      <div class="flex items-center gap-1.5">
        <label class="text-[0.55rem] text-text-muted">Bold</label>
        <input
          type="checkbox"
          v-model="style.bold"
          class="accent-teal-500"
          @change="markDirty"
        />
      </div>
    </div>

    <!-- Background -->
    <div class="flex items-center gap-3">
      <div class="flex items-center gap-1.5">
        <label class="text-[0.55rem] text-text-muted">BG</label>
        <input
          type="color"
          v-model="style.bgColor"
          class="w-6 h-6 rounded cursor-pointer border-0 bg-transparent"
          @input="markDirty"
        />
      </div>
      <div class="flex items-center gap-1.5 flex-1">
        <label class="text-[0.55rem] text-text-muted">Opacity</label>
        <input
          v-model.number="style.bgOpacity"
          type="range"
          min="0"
          max="1"
          step="0.05"
          class="flex-1 accent-teal-500"
          @input="markDirty"
        />
        <span class="text-[0.55rem] text-text-muted w-6">{{ Math.round(style.bgOpacity * 100) }}%</span>
      </div>
    </div>

    <!-- Position picker 3x3 grid -->
    <div>
      <label class="text-[0.55rem] text-text-muted block mb-1">Position</label>
      <div class="grid grid-cols-3 gap-1 w-24">
        <button
          v-for="pos in positions"
          :key="pos.value"
          class="h-6 rounded text-[0.5rem] flex items-center justify-center transition-colors"
          :class="style.position === pos.value
            ? 'bg-teal-500 text-white'
            : 'bg-surface-border/40 text-text-muted hover:bg-surface-border/70'"
          @click="setPosition(pos.value)"
        >{{ pos.label }}</button>
      </div>
    </div>

    <!-- Margin -->
    <div class="grid grid-cols-2 gap-2">
      <div>
        <label class="text-[0.55rem] text-text-muted block mb-0.5">Margin V</label>
        <input
          v-model.number="style.marginBottom"
          type="number"
          min="0"
          max="200"
          class="w-full bg-surface-border/30 rounded px-2 py-1 text-xs text-text-strong border border-surface-border/50 focus:outline-none"
          @input="markDirty"
        />
      </div>
      <div>
        <label class="text-[0.55rem] text-text-muted block mb-0.5">Margin H</label>
        <input
          v-model.number="style.marginSide"
          type="number"
          min="0"
          max="200"
          class="w-full bg-surface-border/30 rounded px-2 py-1 text-xs text-text-strong border border-surface-border/50 focus:outline-none"
          @input="markDirty"
        />
      </div>
    </div>
  </div>
</template>
