<script setup lang="ts">
import AppModal from '@/components/ui/AppModal.vue'
import AppKbd from '@/components/ui/AppKbd.vue'
import PluginSettingsPanel from '@/components/plugins/PluginSettingsPanel.vue'
import { useTheme, type ThemeMode } from '@/composables/useTheme'

defineProps<{
  open: boolean
}>()

const emit = defineEmits<{
  close: []
}>()

const { mode: themeMode, setMode: setThemeMode } = useTheme()
const themeOptions: { value: ThemeMode; label: string }[] = [
  { value: 'light', label: 'Light' },
  { value: 'dark', label: 'Dark' },
  { value: 'auto', label: 'Auto' },
]

const editorModes = ['Edit', 'AI Copilot'] as const
const fontSizes = ['Small', 'Medium', 'Large'] as const

const shortcuts = [
  { keys: ['Ctrl', 'P'], desc: 'Command palette' },
  { keys: ['Esc'], desc: 'Close modals' },
  { keys: ['Ctrl', 'Enter'], desc: 'Send to assistant' },
  { keys: ['Ctrl', 'Shift', 'N'], desc: 'New project' },
] as const
</script>

<template>
  <AppModal :open="open" title="Settings" size="md" :closable="true" @close="emit('close')">
    <div class="space-y-6">
      <section>
        <p class="m-0 mb-3 text-[0.65rem] font-bold tracking-[0.18em] uppercase text-accent">
          Keyboard Shortcuts
        </p>
        <div class="rounded-lg border border-surface-border overflow-hidden">
          <div
            v-for="(s, i) in shortcuts"
            :key="i"
            class="flex items-center gap-3 px-4 py-2.5"
            :class="i < shortcuts.length - 1 ? 'border-b border-surface-border' : ''"
          >
            <div class="flex items-center gap-1 min-w-[100px]">
              <template v-for="(key, ki) in s.keys" :key="ki">
                <AppKbd>{{ key }}</AppKbd>
                <span v-if="ki < s.keys.length - 1" class="text-text-muted text-xs">+</span>
              </template>
            </div>
            <span class="text-sm text-text-soft">{{ s.desc }}</span>
          </div>
        </div>
      </section>

      <PluginSettingsPanel />

      <section>
        <p class="m-0 mb-3 text-[0.65rem] font-bold tracking-[0.18em] uppercase text-accent">
          Editor Preferences
        </p>
        <div class="space-y-4">
          <div class="flex items-center justify-between">
            <span class="text-sm text-text-soft">Default editor mode</span>
            <div class="flex gap-1.5">
              <button
                v-for="mode in editorModes"
                :key="mode"
                class="px-3 py-1.5 rounded-md text-xs font-medium transition-all duration-150 border"
                :class="mode === 'Edit'
                  ? 'bg-accent/10 border-accent/25 text-text-strong'
                  : 'bg-raise border-surface-border text-text-muted hover:text-text-soft'"
              >
                {{ mode }}
              </button>
            </div>
          </div>

          <div class="flex items-center justify-between">
            <span class="text-sm text-text-soft">Theme</span>
            <div class="flex gap-1.5">
              <button
                v-for="opt in themeOptions"
                :key="opt.value"
                class="px-3 py-1.5 rounded-md text-xs font-medium transition-all duration-150 border"
                :class="themeMode === opt.value
                  ? 'bg-accent/10 border-accent/25 text-text-strong'
                  : 'bg-surface-3 border-surface-border text-text-muted hover:text-text-soft'"
                @click="setThemeMode(opt.value)"
              >
                {{ opt.label }}
              </button>
            </div>
          </div>

          <div class="flex items-center justify-between">
            <span class="text-sm text-text-soft">Font size</span>
            <div class="flex gap-1.5">
              <button
                v-for="size in fontSizes"
                :key="size"
                class="px-3 py-1.5 rounded-md text-xs font-medium transition-all duration-150 border"
                :class="size === 'Medium'
                  ? 'bg-accent/10 border-accent/25 text-text-strong'
                  : 'bg-raise border-surface-border text-text-muted hover:text-text-soft'"
              >
                {{ size }}
              </button>
            </div>
          </div>
        </div>
      </section>
    </div>
  </AppModal>
</template>
