<script setup lang="ts">
/**
 * Keyboard-shortcut quick reference (opened with `?` or via the command palette).
 * Curated because timeline tool shortcuts are component-local, not in the global
 * hotkey registry. See docs/refactor/05-editor-ux-upgrade.md.
 */
import AppModal from '@/components/ui/AppModal.vue'

defineProps<{ open: boolean }>()
defineEmits<{ close: [] }>()

const groups: { title: string; items: { keys: string; label: string }[] }[] = [
  {
    title: 'Tools',
    items: [
      { keys: 'V', label: 'Select tool' },
      { keys: 'C', label: 'Blade tool — click a clip to split' },
      { keys: 'S', label: 'Toggle snapping' },
      { keys: 'M', label: 'Add marker at playhead' },
    ],
  },
  {
    title: 'Editing',
    items: [
      { keys: 'Ctrl+S', label: 'Split selected clip at playhead' },
      { keys: 'Del / ⌫', label: 'Delete selected clip(s)' },
      { keys: 'Ctrl+Z', label: 'Undo' },
      { keys: 'Ctrl+Shift+Z / Ctrl+Y', label: 'Redo' },
    ],
  },
  {
    title: 'Timeline',
    items: [
      { keys: '+ / =', label: 'Zoom in' },
      { keys: '−', label: 'Zoom out' },
      { keys: '\\', label: 'Zoom to fit' },
    ],
  },
  {
    title: 'Workspace',
    items: [
      { keys: 'Ctrl+P', label: 'Command palette' },
      { keys: '?', label: 'This cheat sheet' },
    ],
  },
]
</script>

<template>
  <AppModal :open="open" title="Keyboard shortcuts" size="lg" @close="$emit('close')">
    <div class="grid grid-cols-1 sm:grid-cols-2 gap-x-8 gap-y-5 p-1">
      <div v-for="group in groups" :key="group.title">
        <h3 class="text-[0.6rem] font-bold uppercase tracking-wider text-accent mb-2">{{ group.title }}</h3>
        <ul class="space-y-1.5">
          <li v-for="item in group.items" :key="item.label" class="flex items-center justify-between gap-3 text-sm">
            <span class="text-text-soft">{{ item.label }}</span>
            <kbd class="shrink-0 px-1.5 py-0.5 rounded border border-surface-border bg-raise text-[0.7rem] text-text-strong tabular-nums">{{ item.keys }}</kbd>
          </li>
        </ul>
      </div>
    </div>
  </AppModal>
</template>
