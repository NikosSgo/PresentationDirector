<script setup lang="ts">
withDefaults(defineProps<{
  title?: string
  description?: string
  icon?: 'empty' | 'search' | 'error' | 'media'
}>(), {
  icon: 'empty',
})
</script>

<template>
  <div class="flex flex-col items-center justify-center text-center py-12 px-6">
    <span v-if="icon === 'empty'" class="w-12 h-12 text-surface-border/50 mb-4">
      <svg width="48" height="48" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.2">
        <path stroke-linecap="round" stroke-linejoin="round" d="M20 7l-8-4-8 4m16 0l-8 4m8-4v10l-8 4m0-10L4 7m8 4v10M4 7v10l8 4" />
      </svg>
    </span>
    <span v-else-if="icon === 'search'" class="w-12 h-12 text-surface-border/50 mb-4">
      <svg width="48" height="48" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.2">
        <circle cx="11" cy="11" r="8" />
        <path stroke-linecap="round" d="m21 21-4.35-4.35" />
      </svg>
    </span>
    <span v-else-if="icon === 'error'" class="w-12 h-12 text-danger/50 mb-4">
      <svg width="48" height="48" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.2">
        <circle cx="12" cy="12" r="10" />
        <path stroke-linecap="round" d="M12 8v4m0 4h.01" />
      </svg>
    </span>
    <span v-else-if="icon === 'media'" class="w-12 h-12 text-surface-border/50 mb-4">
      <svg width="48" height="48" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.2">
        <rect x="2" y="4" width="20" height="16" rx="2" />
        <path stroke-linecap="round" d="M9 10a1 1 0 1 1-2 0 1 1 0 0 1 2 0zm7.5 5.5-3.5-3.5-4 4" />
      </svg>
    </span>

    <p v-if="title" class="text-text-strong text-sm font-medium mb-1">{{ title }}</p>
    <p v-if="description" class="text-text-muted text-sm max-w-xs">{{ description }}</p>

    <div v-if="$slots.action" class="mt-4">
      <slot name="action" />
    </div>
  </div>
</template>