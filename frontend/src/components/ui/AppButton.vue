<script setup lang="ts">
withDefaults(defineProps<{
  variant?: 'primary' | 'secondary' | 'ghost' | 'danger'
  size?: 'sm' | 'md' | 'lg'
  disabled?: boolean
  loading?: boolean
}>(), {
  variant: 'primary',
  size: 'md',
  disabled: false,
  loading: false,
})
</script>

<template>
  <button
    :disabled="disabled || loading"
    :class="[
      'inline-flex items-center justify-center gap-2 rounded-lg font-medium transition-all duration-150',
      'focus-visible:outline-2 focus-visible:outline-accent/70 focus-visible:outline-offset-2',
      {
        'disabled:opacity-40 disabled:pointer-events-none': disabled || loading,
      },
      variant === 'primary' && [
        'bg-accent/10 border border-accent/25 text-text-strong',
        'hover:bg-accent/18 hover:border-accent/35',
        'shadow-sm',
      ],
      variant === 'secondary' && [
        'bg-raise border border-surface-border text-text-strong',
        'hover:bg-raise-strong hover:border-accent/30',
      ],
      variant === 'ghost' && [
        'bg-transparent border border-transparent text-text-soft',
        'hover:text-text-strong hover:bg-raise',
      ],
      variant === 'danger' && [
        'bg-danger/10 border border-danger/25 text-text-strong',
        'hover:bg-danger/20 hover:border-danger/40',
      ],
      size === 'sm' && 'min-h-[30px] px-2.5 text-xs',
      size === 'md' && 'min-h-[36px] px-3.5 text-sm',
      size === 'lg' && 'min-h-[42px] px-5 text-base',
    ]"
  >
    <span v-if="loading" class="inline-block w-4 h-4 border-2 border-current border-t-transparent rounded-full animate-spin" />
    <slot />
  </button>
</template>
