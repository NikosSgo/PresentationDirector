<script setup lang="ts">
/**
 * Header bar for an editor dock: title, optional actions slot, collapse button.
 * `side` controls the collapse chevron direction (left dock → ‹, right dock → ›).
 */
import AppIconButton from '@/components/ui/AppIconButton.vue'

defineProps<{
  title: string
  side: 'left' | 'right'
}>()

defineEmits<{
  collapse: []
}>()
</script>

<template>
  <div class="flex items-center justify-between gap-2 px-2.5 h-9 shrink-0 border-b border-surface-border">
    <span class="text-[0.62rem] font-bold tracking-[0.16em] uppercase text-text-muted truncate">{{ title }}</span>
    <div class="flex items-center gap-1">
      <slot name="actions" />
      <AppIconButton :label="`Collapse ${title}`" variant="subtle" size="sm" @click="$emit('collapse')">
        <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <polyline v-if="side === 'left'" points="15 18 9 12 15 6" />
          <polyline v-else points="9 18 15 12 9 6" />
        </svg>
      </AppIconButton>
    </div>
  </div>
</template>
