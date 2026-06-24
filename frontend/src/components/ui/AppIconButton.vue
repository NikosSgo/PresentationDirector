<script setup lang="ts">
/**
 * Square icon-only button. Replaces the repeated raw
 * `<button class="w-8 h-8 flex items-center justify-center rounded-lg border …">`
 * found across the topbar and panels. Icon goes in the default slot.
 *
 * `label` sets both the accessible name (aria-label) and the native tooltip.
 */
withDefaults(defineProps<{
  label: string
  variant?: 'ghost' | 'subtle' | 'primary' | 'danger'
  size?: 'sm' | 'md' | 'lg'
  active?: boolean
  disabled?: boolean
  loading?: boolean
}>(), {
  variant: 'ghost',
  size: 'md',
  active: false,
  disabled: false,
  loading: false,
})
</script>

<template>
  <button
    :title="label"
    :aria-label="label"
    :aria-pressed="active"
    :disabled="disabled || loading"
    :class="[
      'inline-flex items-center justify-center rounded-lg border transition-all duration-150 shrink-0',
      'focus-visible:outline-2 focus-visible:outline-accent/70 focus-visible:outline-offset-2',
      (disabled || loading) && 'opacity-40 pointer-events-none',
      // active overrides variant resting style
      active
        ? 'text-text-strong bg-accent/12 border-accent/30'
        : [
            variant === 'ghost' && 'border-surface-border bg-raise text-text-soft hover:text-text-strong hover:border-accent/30 hover:bg-accent/10',
            variant === 'subtle' && 'border-transparent bg-transparent text-text-soft hover:text-text-strong hover:bg-raise',
            variant === 'primary' && 'border-accent/25 bg-accent/10 text-text-strong hover:bg-accent/18 hover:border-accent/35',
            variant === 'danger' && 'border-danger/25 bg-danger/10 text-text-strong hover:bg-danger/20 hover:border-danger/40',
          ],
      size === 'sm' && 'w-7 h-7',
      size === 'md' && 'w-8 h-8',
      size === 'lg' && 'w-9 h-9',
    ]"
  >
    <span
      v-if="loading"
      class="inline-block w-4 h-4 border-2 border-current border-t-transparent rounded-full animate-spin"
    />
    <slot v-else />
  </button>
</template>
