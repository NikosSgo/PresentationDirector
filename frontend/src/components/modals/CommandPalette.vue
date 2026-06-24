<script setup lang="ts">
import { onMounted, onUnmounted, watch, nextTick, ref } from 'vue'
import { useCommandPaletteStore } from '@/stores/commandPalette'
import { useHotkey } from '@/composables/useHotkey'
import { useModal } from '@/composables/useModal'

const palette = useCommandPaletteStore()
const modal = useModal()
const hotkey = useHotkey()

const inputEl = ref<HTMLInputElement | null>(null)

function onKeydown(e: KeyboardEvent) {
  if (!palette.isOpen) return

  switch (e.key) {
    case 'ArrowDown':
      e.preventDefault()
      palette.selectNext()
      break
    case 'ArrowUp':
      e.preventDefault()
      palette.selectPrev()
      break
    case 'Enter':
      e.preventDefault()
      const result = palette.executeSelected()
      if (result?.modal) {
        modal.open(result.modal)
      }
      break
    case 'Escape':
      e.preventDefault()
      palette.close()
      break
  }
}

function onClickItem(index: number) {
  palette.selectedIndex = index as unknown as typeof palette.selectedIndex
  const result = palette.executeSelected()
  if (result?.modal) {
    modal.open(result.modal)
  }
}

watch(() => palette.isOpen, (open) => {
  if (open) {
    nextTick(() => {
      inputEl.value?.focus()
    })
  }
})

onMounted(() => {
  document.addEventListener('keydown', onKeydown)
})

onUnmounted(() => {
  document.removeEventListener('keydown', onKeydown)
})
</script>

<template>
  <Teleport to="body">
    <Transition name="palette">
      <div
        v-if="palette.isOpen"
        class="fixed inset-0 z-50 flex items-start justify-center pt-[15vh]"
        @click.self="palette.close()"
      >
        <div class="absolute inset-0 bg-black/50 backdrop-blur-sm" />

        <div
          class="relative z-10 w-full max-w-xl flex flex-col rounded-xl border border-surface-border bg-surface-overlay shadow-[var(--shadow-3)] overflow-hidden"
        >
          <!-- Search input -->
          <div class="flex items-center gap-3 px-4 py-3 border-b border-surface-border">
            <span class="w-4 h-4 text-text-muted shrink-0">
              <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <circle cx="11" cy="11" r="8" />
                <path d="m21 21-4.35-4.35" />
              </svg>
            </span>
            <input
              ref="inputEl"
              v-model="palette.query"
              placeholder="Type a command or search..."
              class="flex-1 bg-transparent border-none outline-none text-sm text-text-strong placeholder:text-text-muted/50"
            />
            <kbd class="hidden sm:inline-flex items-center px-1.5 py-0.5 rounded-md bg-raise text-text-muted text-[0.6rem] font-mono border border-surface-border">
              ESC
            </kbd>
          </div>

          <!-- Results -->
          <div class="max-h-[60vh] overflow-y-auto p-2">
            <div v-if="palette.groupedCommands.length === 0" class="py-8 text-center text-text-muted text-sm">
              No commands found
            </div>

            <template v-for="group in palette.groupedCommands" :key="group.group">
              <div class="px-2 py-1.5 text-[0.6rem] font-bold tracking-[0.18em] uppercase text-accent/70">
                {{ group.group }}
              </div>

              <button
                v-for="cmd in group.commands"
                :key="cmd.id"
                class="w-full flex items-start gap-3 px-3 py-2.5 rounded-lg text-left transition-colors duration-100"
                :class="cmd === palette.filteredCommands[palette.selectedIndex]
                  ? 'bg-accent/10 border border-accent/20'
                  : 'border border-transparent hover:bg-raise'"
                @click="onClickItem(palette.filteredCommands.indexOf(cmd))"
                @mouseenter="palette.selectedIndex = palette.filteredCommands.indexOf(cmd) as unknown as typeof palette.selectedIndex"
              >
                <div class="min-w-0 flex-1">
                  <div class="text-sm text-text-strong font-medium">{{ cmd.title }}</div>
                  <div class="text-xs text-text-muted mt-0.5 line-clamp-1">{{ cmd.description }}</div>
                </div>
                <span v-if="cmd.modal" class="shrink-0 inline-flex items-center px-1.5 py-0.5 rounded text-[0.55rem] font-mono text-text-muted bg-raise border border-surface-border uppercase tracking-wider">
                  Modal
                </span>
              </button>
            </template>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<style scoped>
.palette-enter-active, .palette-leave-active {
  transition: opacity 0.15s ease, transform 0.15s ease;
}
.palette-enter-from, .palette-leave-to {
  opacity: 0;
  transform: translateY(-12px) scale(0.98);
}
</style>
