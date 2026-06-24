<script setup lang="ts">
withDefaults(defineProps<{
  variant?: 'default' | 'accent' | 'danger'
  padding?: 'sm' | 'md' | 'lg'
}>(), {
  variant: 'default',
  padding: 'md',
})
</script>

<template>
  <div
    :class="[
      'rounded-xl border backdrop-blur-sm',
      variant === 'default' && 'border-surface-border bg-surface-2 bg-gradient-to-b from-raise to-transparent shadow-md',
      variant === 'accent' && 'border-accent/25 bg-accent/8',
      variant === 'danger' && 'border-danger/25 bg-danger/10',
      padding === 'sm' && 'p-3',
      padding === 'md' && 'p-[18px]',
      padding === 'lg' && 'p-6',
    ]"
  >
    <slot />
  </div>
</template>
