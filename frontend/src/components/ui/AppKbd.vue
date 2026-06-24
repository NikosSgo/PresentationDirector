<script setup lang="ts">
withDefaults(defineProps<{
  size?: 'sm' | 'md'
}>(), {
  size: 'sm',
})
</script>

<template>
  <kbd
    :class="[
      'inline-flex items-center justify-center rounded-md font-mono tracking-wide',
      'bg-raise border border-surface-border text-text-muted shadow-sm',
      size === 'sm' && 'min-w-[20px] h-5 px-1 text-[0.62rem]',
      size === 'md' && 'min-w-[26px] h-6 px-1.5 text-[0.7rem]',
    ]"
  >
    <slot />
  </kbd>
</template>
