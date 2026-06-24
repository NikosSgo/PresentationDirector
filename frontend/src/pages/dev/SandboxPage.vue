<script setup lang="ts">
/**
 * Component sandbox — isolated gallery of UI primitives for designing and
 * verifying components without the backend, in both themes.
 *
 * Dev-only: the route is registered only when import.meta.env.DEV is true
 * (see router/index.ts). Acts as a lightweight Storybook substitute that uses
 * the real token system. Add new primitives here as they are built.
 */
import { ref } from 'vue'
import { useTheme } from '@/composables/useTheme'
import AppButton from '@/components/ui/AppButton.vue'
import AppIconButton from '@/components/ui/AppIconButton.vue'
import AppSegmentedControl from '@/components/ui/AppSegmentedControl.vue'
import AppTooltip from '@/components/ui/AppTooltip.vue'
import AppSwitch from '@/components/ui/AppSwitch.vue'
import AppSlider from '@/components/ui/AppSlider.vue'
import AppBadge from '@/components/ui/AppBadge.vue'
import AppCard from '@/components/ui/AppCard.vue'
import AppInput from '@/components/ui/AppInput.vue'
import AppKbd from '@/components/ui/AppKbd.vue'
import AppSpinner from '@/components/ui/AppSpinner.vue'
import AppResizeHandle from '@/components/ui/AppResizeHandle.vue'
import { SplitterGroup, SplitterPanel } from 'reka-ui'

const { isDark, toggle } = useTheme()

const seg = ref('edit')
const segOptions = [
  { value: 'edit', label: 'Editor', title: 'Editor' },
  { value: 'ai', label: 'Copilot', title: 'Copilot' },
  { value: 'fx', label: 'Color/FX', title: 'Color/FX' },
]
const sw1 = ref(true)
const sw2 = ref(false)
const vol = ref(70)
const opacity = ref(40)
const text = ref('')
</script>

<template>
  <div class="app-canvas min-h-screen p-8 overflow-y-auto">
    <div class="max-w-5xl mx-auto space-y-10">
      <!-- Header -->
      <header class="flex items-center justify-between gap-4 pb-4 border-b border-surface-border">
        <div>
          <p class="m-0 text-[0.65rem] font-bold tracking-[0.2em] uppercase text-accent">Director</p>
          <h1 class="m-0 font-display text-2xl text-text-strong">Component Sandbox</h1>
          <p class="m-0 text-sm text-text-muted mt-1">Изолированная проверка примитивов · текущая тема: {{ isDark ? 'dark' : 'light' }}</p>
        </div>
        <AppButton variant="secondary" @click="toggle">Переключить тему</AppButton>
      </header>

      <!-- Buttons -->
      <section class="space-y-3">
        <h2 class="text-xs font-bold tracking-[0.16em] uppercase text-text-muted">AppButton</h2>
        <div class="flex flex-wrap items-center gap-3">
          <AppButton variant="primary">Primary</AppButton>
          <AppButton variant="secondary">Secondary</AppButton>
          <AppButton variant="ghost">Ghost</AppButton>
          <AppButton variant="danger">Danger</AppButton>
          <AppButton variant="primary" :loading="true">Loading</AppButton>
          <AppButton variant="primary" :disabled="true">Disabled</AppButton>
          <AppButton variant="primary" size="sm">Small</AppButton>
          <AppButton variant="primary" size="lg">Large</AppButton>
        </div>
      </section>

      <!-- Icon buttons -->
      <section class="space-y-3">
        <h2 class="text-xs font-bold tracking-[0.16em] uppercase text-text-muted">AppIconButton</h2>
        <div class="flex flex-wrap items-center gap-3">
          <AppIconButton label="Ghost">
            <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><circle cx="12" cy="12" r="9" /></svg>
          </AppIconButton>
          <AppIconButton label="Subtle" variant="subtle">
            <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M5 12h14" /></svg>
          </AppIconButton>
          <AppIconButton label="Primary" variant="primary">
            <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 5v14M5 12h14" /></svg>
          </AppIconButton>
          <AppIconButton label="Danger" variant="danger">
            <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6" /></svg>
          </AppIconButton>
          <AppIconButton label="Active" :active="true">
            <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M20 6 9 17l-5-5" /></svg>
          </AppIconButton>
          <AppIconButton label="Loading" :loading="true"><span /></AppIconButton>
        </div>
      </section>

      <!-- Segmented -->
      <section class="space-y-3">
        <h2 class="text-xs font-bold tracking-[0.16em] uppercase text-text-muted">AppSegmentedControl</h2>
        <AppSegmentedControl :model-value="seg" :options="segOptions" label="Demo" @update:model-value="(v) => seg = v" />
        <p class="text-sm text-text-muted">Выбрано: <span class="text-text-strong font-mono">{{ seg }}</span></p>
      </section>

      <!-- Switch / Slider / Tooltip -->
      <section class="grid grid-cols-1 sm:grid-cols-2 gap-6">
        <div class="space-y-3">
          <h2 class="text-xs font-bold tracking-[0.16em] uppercase text-text-muted">AppSwitch</h2>
          <label class="flex items-center gap-3 text-sm text-text-soft">
            <AppSwitch :model-value="sw1" label="Ripple mode" @update:model-value="(v) => sw1 = v" /> Ripple mode (on)
          </label>
          <label class="flex items-center gap-3 text-sm text-text-soft">
            <AppSwitch :model-value="sw2" label="Snapping" @update:model-value="(v) => sw2 = v" /> Snapping (off)
          </label>
        </div>
        <div class="space-y-4">
          <h2 class="text-xs font-bold tracking-[0.16em] uppercase text-text-muted">AppSlider</h2>
          <div class="space-y-1">
            <div class="flex justify-between text-xs text-text-muted"><span>Volume</span><span class="font-mono text-text-soft">{{ vol }}</span></div>
            <AppSlider :model-value="vol" :max="100" label="Volume" @update:model-value="(v) => vol = v" />
          </div>
          <div class="space-y-1">
            <div class="flex justify-between text-xs text-text-muted"><span>Opacity</span><span class="font-mono text-text-soft">{{ opacity }}</span></div>
            <AppSlider :model-value="opacity" :max="100" label="Opacity" @update:model-value="(v) => opacity = v" />
          </div>
        </div>
      </section>

      <!-- Tooltip + badges + kbd + spinner -->
      <section class="space-y-3">
        <h2 class="text-xs font-bold tracking-[0.16em] uppercase text-text-muted">Tooltip · Badge · Kbd · Spinner</h2>
        <div class="flex flex-wrap items-center gap-4">
          <AppTooltip text="Это доступный тултип">
            <AppButton variant="secondary">Наведи на меня</AppButton>
          </AppTooltip>
          <AppBadge>Default</AppBadge>
          <div class="flex items-center gap-1"><AppKbd>Ctrl</AppKbd><span class="text-text-muted text-xs">+</span><AppKbd>P</AppKbd></div>
          <AppSpinner size="md" />
        </div>
      </section>

      <!-- Inputs + card -->
      <section class="grid grid-cols-1 sm:grid-cols-2 gap-6">
        <div class="space-y-3">
          <h2 class="text-xs font-bold tracking-[0.16em] uppercase text-text-muted">AppInput</h2>
          <AppInput :model-value="text" placeholder="Введите текст…" @update:model-value="(v) => text = v" />
        </div>
        <div class="space-y-3">
          <h2 class="text-xs font-bold tracking-[0.16em] uppercase text-text-muted">AppCard</h2>
          <AppCard variant="default" padding="md">
            <p class="m-0 text-sm text-text-strong font-medium">Заголовок карточки</p>
            <p class="m-0 text-xs text-text-muted mt-1">Поверхность surface-2 с границей и текстом по токенам.</p>
          </AppCard>
        </div>
      </section>

      <!-- Resizable docks -->
      <section class="space-y-3">
        <h2 class="text-xs font-bold tracking-[0.16em] uppercase text-text-muted">AppResizeHandle · SplitterGroup</h2>
        <div class="h-56 rounded-xl border border-surface-border overflow-hidden">
          <SplitterGroup direction="horizontal" auto-save-id="sandbox-h">
            <SplitterPanel :default-size="22" :min-size="12" class="bg-surface-2">
              <div class="p-3 text-sm text-text-soft h-full">Left dock</div>
            </SplitterPanel>
            <AppResizeHandle />
            <SplitterPanel :default-size="56" :min-size="30">
              <SplitterGroup direction="vertical" auto-save-id="sandbox-v" class="h-full">
                <SplitterPanel :default-size="65" class="bg-sink">
                  <div class="p-3 text-sm text-text-soft h-full flex items-center justify-center">Preview</div>
                </SplitterPanel>
                <AppResizeHandle />
                <SplitterPanel :default-size="35" class="bg-surface-2">
                  <div class="p-3 text-sm text-text-soft h-full">Timeline</div>
                </SplitterPanel>
              </SplitterGroup>
            </SplitterPanel>
            <AppResizeHandle />
            <SplitterPanel :default-size="22" :min-size="12" class="bg-surface-2">
              <div class="p-3 text-sm text-text-soft h-full">Right dock</div>
            </SplitterPanel>
          </SplitterGroup>
        </div>
        <p class="text-xs text-text-muted">Потяни за разделители — размеры сохраняются (autoSaveId).</p>
      </section>

      <div class="h-10" />
    </div>
  </div>
</template>
