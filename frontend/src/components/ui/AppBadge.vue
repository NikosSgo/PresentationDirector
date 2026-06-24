<script setup lang="ts">
withDefaults(defineProps<{
  variant?: 'default' | 'success' | 'warning' | 'danger' | 'info'
  size?: 'sm' | 'md'
}>(), {
  variant: 'default',
  size: 'md',
})
</script>

<template>
  <span
    :class="[
      'inline-flex items-center rounded-md font-medium tracking-wide',
      size === 'sm' && 'px-1.5 py-0.5 text-[0.65rem]',
      size === 'md' && 'px-2 py-0.5 text-[0.72rem]',
      variant === 'default' && 'bg-raise text-text-soft border border-surface-border',
      variant === 'success' && 'bg-success/10 text-success border border-success/20',
      variant === 'warning' && 'bg-warning/10 text-warning border border-warning/20',
      variant === 'danger' && 'bg-danger/10 text-danger border border-danger/20',
      variant === 'info' && 'bg-accent/10 text-accent border border-accent/20',
    ]"
  >
    <slot />
  </span>
</template>
