<script setup lang="ts">
/**
 * Left dock body (Media). Rendered identically inline (SplitterPanel on wide
 * screens) and inside an overlay EditorDrawer (narrow screens), so it lives in
 * one component. SourcePanel's events fall through via $attrs.
 * See docs/refactor/02-editor-ia.md.
 */
import DockHeader from '@/components/editor/DockHeader.vue'
import SourcePanel from '@/components/editor/SourcePanel.vue'
import type { DirectorAsset } from '@/types/director-project'

defineOptions({ inheritAttrs: false })
defineProps<{ assets: DirectorAsset[] }>()
const emit = defineEmits<{ collapse: [] }>()
</script>

<template>
  <div class="h-full rounded-xl border border-surface-border bg-surface-2 bg-gradient-to-b from-raise to-transparent overflow-hidden flex flex-col">
    <DockHeader title="Media" side="left" @collapse="emit('collapse')" />
    <div class="flex-1 min-h-0 overflow-hidden">
      <SourcePanel :assets="assets" :loading="false" v-bind="$attrs" />
    </div>
  </div>
</template>
