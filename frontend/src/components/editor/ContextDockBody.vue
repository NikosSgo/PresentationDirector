<script setup lang="ts">
/**
 * Right dock body — Copilot (AI) or Inspector (edit), with subtitle inspector/
 * style panels. Rendered identically inline (SplitterPanel on wide screens) and
 * inside an overlay EditorDrawer (narrow screens), so it lives in one component.
 *
 * The inspector's many edit events fall through to InspectorPanel via $attrs;
 * `suggestion-applied` (AssistantPanel) and `applyChanges` (SubtitleStylePanel)
 * are declared so they don't leak onto the inspector. See docs/refactor/02-editor-ia.md.
 */
import DockHeader from '@/components/editor/DockHeader.vue'
import AssistantPanel from '@/components/assistant/AssistantPanel.vue'
import InspectorPanel from '@/components/editor/InspectorPanel.vue'
import SubtitleCueInspector from '@/components/editor/SubtitleCueInspector.vue'
import SubtitleStylePanel from '@/components/editor/SubtitleStylePanel.vue'
import { useSubtitleStore } from '@/stores/subtitle'

defineOptions({ inheritAttrs: false })
defineProps<{ mode: 'edit' | 'ai'; projectId: string }>()
const emit = defineEmits<{
  collapse: []
  'suggestion-applied': [suggestion: {
    operationType: string
    operationVersion: number
    pluginKey: string | null
    payloadJson: string
  }]
  applyChanges: []
}>()

const subtitleStore = useSubtitleStore()
</script>

<template>
  <div class="h-full rounded-xl border border-surface-border bg-surface-2 bg-gradient-to-b from-raise to-transparent overflow-hidden flex flex-col">
    <DockHeader :title="mode === 'ai' ? 'Copilot' : 'Inspector'" side="right" @collapse="emit('collapse')" />
    <div class="flex-1 min-h-0 overflow-y-auto">
      <AssistantPanel
        v-if="mode === 'ai'"
        class="h-full flex flex-col"
        :projectId="projectId"
        @suggestion-applied="emit('suggestion-applied', $event)"
      />
      <template v-else>
        <SubtitleCueInspector v-if="subtitleStore.selectedCueId" />
        <InspectorPanel v-else class="p-3" v-bind="$attrs" />
        <SubtitleStylePanel
          v-if="subtitleStore.hasCues"
          @applyChanges="emit('applyChanges')"
        />
      </template>
    </div>
  </div>
</template>
