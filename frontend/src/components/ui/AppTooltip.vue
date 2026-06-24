<script setup lang="ts">
/**
 * Accessible tooltip (reka-ui). Wrap any trigger element in the default slot;
 * `text` is the tooltip body. For icon-only controls prefer the built-in
 * aria-label on AppIconButton and use this only for richer hints.
 */
import {
  TooltipProvider,
  TooltipRoot,
  TooltipTrigger,
  TooltipPortal,
  TooltipContent,
  TooltipArrow,
} from 'reka-ui'

withDefaults(defineProps<{
  text: string
  side?: 'top' | 'right' | 'bottom' | 'left'
  delay?: number
}>(), {
  side: 'top',
  delay: 350,
})
</script>

<template>
  <TooltipProvider :delay-duration="delay">
    <TooltipRoot>
      <TooltipTrigger as-child>
        <slot />
      </TooltipTrigger>
      <TooltipPortal>
        <TooltipContent
          :side="side"
          :side-offset="6"
          class="z-[1100] max-w-xs rounded-md border border-surface-border bg-surface-4 px-2.5 py-1.5 text-xs text-text-strong shadow-[var(--shadow-2)] select-none"
        >
          {{ text }}
          <TooltipArrow class="fill-surface-4" :width="10" :height="5" />
        </TooltipContent>
      </TooltipPortal>
    </TooltipRoot>
  </TooltipProvider>
</template>
