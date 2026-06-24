<script setup lang="ts">
/**
 * Collapsible section for the context inspector. Header = chevron + title (click
 * toggles); `#actions` slot holds controls that must not toggle (e.g. keyframe
 * buttons); default slot is the body. Open state persists per title.
 * See docs/refactor/02-editor-ia.md.
 */
import { useStorage } from '@vueuse/core'

const props = defineProps<{
  title: string
  storageKey?: string
}>()

const open = useStorage(`director-inspector-section:${props.storageKey ?? props.title}`, true)
</script>

<template>
  <div class="border-t border-surface-border/40 first:border-t-0 pt-2 first:pt-0">
    <div class="flex items-center gap-1.5">
      <button
        type="button"
        class="flex items-center gap-1 flex-1 min-w-0 text-left"
        :aria-expanded="open"
        @click="open = !open"
      >
        <svg
          class="w-2.5 h-2.5 shrink-0 text-text-muted/60 transition-transform"
          :class="open ? 'rotate-90' : ''"
          viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"
        >
          <polyline points="3,2 7,5 3,8" />
        </svg>
        <span class="text-[0.55rem] font-bold tracking-wider uppercase text-text-muted">{{ title }}</span>
      </button>
      <slot name="actions" />
    </div>
    <div v-show="open" class="space-y-2 mt-2">
      <slot />
    </div>
  </div>
</template>
