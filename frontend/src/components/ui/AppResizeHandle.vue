<script setup lang="ts">
/**
 * Styled drag handle for reka-ui SplitterGroup. Self-orients from the group
 * direction (data-orientation), so no props needed. Place between SplitterPanel
 * siblings. See docs/refactor/02-editor-ia.md.
 */
import { SplitterResizeHandle } from 'reka-ui'
</script>

<template>
  <SplitterResizeHandle
    class="group relative flex shrink-0 items-center justify-center bg-transparent transition-colors
           hover:bg-accent/15 data-[state=drag]:bg-accent/25
           data-[orientation=horizontal]:w-1.5 data-[orientation=horizontal]:cursor-col-resize
           data-[orientation=vertical]:h-1.5 data-[orientation=vertical]:cursor-row-resize"
  >
    <span
      class="rounded-full bg-surface-border-strong transition-colors group-hover:bg-accent/60 group-data-[state=drag]:bg-accent
             group-data-[orientation=horizontal]:h-8 group-data-[orientation=horizontal]:w-[2px]
             group-data-[orientation=vertical]:w-8 group-data-[orientation=vertical]:h-[2px]"
    />
  </SplitterResizeHandle>
</template>
