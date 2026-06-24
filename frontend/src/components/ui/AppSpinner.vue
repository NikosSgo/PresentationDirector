<script setup lang="ts">
withDefaults(defineProps<{
  size?: 'sm' | 'md' | 'lg'
  variant?: 'default' | 'accent' | 'muted'
}>(), {
  size: 'md',
  variant: 'accent',
})

const sizeClasses: Record<string, string> = {
  sm: 'w-4 h-4 border-2',
  md: 'w-6 h-6 border-[2.5px]',
  lg: 'w-10 h-10 border-[3px]',
}

const variantClasses: Record<string, string> = {
  default: 'border-surface-border border-t-text-soft',
  accent: 'border-surface-border/40 border-t-accent',
  muted: 'border-surface-border/30 border-t-text-muted',
}
</script>

<template>
  <div
    class="animate-spin rounded-full"
    :class="[sizeClasses[size], variantClasses[variant]]"
    role="status"
    aria-label="Loading"
  />
</template>