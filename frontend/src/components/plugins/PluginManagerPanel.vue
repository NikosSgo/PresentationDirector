<script setup lang="ts">
/**
 * PluginManagerPanel — management panel for inspecting and controlling plugins.
 * Displays all registered plugins with their operations, status, and schema details.
 * Supports reloading and unregistering plugins.
 */
import { onMounted, ref, computed } from 'vue'
import { usePluginStore } from '@/stores/plugin'
import DynamicFormRenderer from './DynamicFormRenderer.vue'
import type { JsonSchema } from './DynamicFormRenderer.vue'
import type { DirectorPluginOperation } from '@/types/director-plugin'

const props = defineProps<{
  open: boolean
}>()

const emit = defineEmits<{
  close: []
}>()

const pluginStore = usePluginStore()
const selectedPlugin = ref<string | null>(null)
const expandedOp = ref<string | null>(null)

onMounted(() => {
  if (!pluginStore.isLoaded) {
    pluginStore.fetchPlugins()
  }
})

const selectedPluginData = computed(() => {
  if (!selectedPlugin.value) return null
  return pluginStore.getPluginByKey(selectedPlugin.value) ?? null
})

function formatSchema(schemaJson: string | null | undefined): JsonSchema | null {
  if (!schemaJson) return null
  try {
    return JSON.parse(schemaJson) as JsonSchema
  } catch {
    return null
  }
}

function statusColor(status: string): string {
  switch (status) {
    case 'active': return 'text-green-400 bg-green-400/10 border-green-400/20'
    case 'error': return 'text-red-400 bg-red-400/10 border-red-400/20'
    case 'loading': return 'text-yellow-400 bg-yellow-400/10 border-yellow-400/20'
    default: return 'text-text-muted bg-surface-3 border-surface-border'
  }
}

async function handleReload(pluginKey: string) {
  expandedOp.value = null
  await pluginStore.reloadPlugin(pluginKey)
}

async function handleUnregister(pluginKey: string) {
  expandedOp.value = null
  if (selectedPlugin.value === pluginKey) selectedPlugin.value = null
  await pluginStore.unregisterPlugin(pluginKey)
}
</script>

<template>
  <div
    v-if="open"
    class="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-sm"
    @click.self="emit('close')"
  >
    <div class="w-[800px] max-h-[85vh] flex flex-col rounded-xl border border-surface-border bg-surface-overlay shadow-2xl overflow-hidden">
      <!-- Header -->
      <div class="flex items-center justify-between px-5 py-3 border-b border-surface-border">
        <h2 class="text-sm font-semibold text-text-strong">Plugin Manager</h2>
        <div class="flex items-center gap-2">
          <button
            @click="pluginStore.fetchPlugins()"
            class="px-2.5 py-1 text-[0.65rem] font-medium rounded-lg border border-surface-border text-text-soft hover:text-text-strong hover:border-accent/30 transition-all"
            :disabled="pluginStore.isLoading"
          >
            {{ pluginStore.isLoading ? 'Refreshing...' : 'Refresh' }}
          </button>
          <button
            @click="emit('close')"
            class="w-7 h-7 flex items-center justify-center rounded-lg text-text-soft hover:text-text-strong hover:bg-surface-3 transition-all"
          >
            <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M18 6 6 18" /><path d="m6 6 12 12" />
            </svg>
          </button>
        </div>
      </div>

      <!-- Loading state -->
      <div v-if="pluginStore.isLoading && pluginStore.plugins.length === 0" class="flex-1 flex items-center justify-center p-8">
        <div class="flex flex-col items-center gap-2">
          <svg class="w-6 h-6 animate-spin text-accent" viewBox="0 0 24 24" fill="none">
            <circle class="opacity-25" cx="12" cy="12" r="10" stroke="currentColor" stroke-width="4" />
            <path class="opacity-75" fill="currentColor" d="M4 12a8 8 0 018-8V0C5.373 0 0 5.373 0 12h4z" />
          </svg>
          <span class="text-xs text-text-muted">Loading plugins...</span>
        </div>
      </div>

      <!-- Error state -->
      <div v-else-if="pluginStore.error && pluginStore.plugins.length === 0" class="flex-1 flex items-center justify-center p-8">
        <div class="text-center">
          <p class="text-sm text-red-400">Failed to load plugins</p>
          <p class="text-xs text-text-muted mt-1">{{ pluginStore.error }}</p>
          <button
            @click="pluginStore.fetchPlugins()"
            class="mt-3 px-3 py-1.5 text-xs font-medium rounded-lg bg-accent text-white hover:bg-accent/90 transition-all"
          >
            Retry
          </button>
        </div>
      </div>

      <!-- Empty state -->
      <div v-else-if="pluginStore.plugins.length === 0" class="flex-1 flex items-center justify-center p-8">
        <div class="text-center">
          <svg class="w-10 h-10 mx-auto text-text-muted mb-3" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5">
            <path d="M20 7V5a2 2 0 0 0-2-2H6a2 2 0 0 0-2 2v2" />
            <path d="M20 7H4" />
            <path d="M4 7v12a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7" />
            <path d="M12 12v6" /><path d="M15 15H9" />
          </svg>
          <p class="text-sm text-text-muted">No plugins registered</p>
          <p class="text-xs text-text-muted mt-1">Place a plugin.json in the plugins/ directory to get started.</p>
        </div>
      </div>

      <!-- Content -->
      <div v-else class="flex-1 min-h-0 flex overflow-hidden">
        <!-- Plugin list (left sidebar) -->
        <div class="w-56 shrink-0 border-r border-surface-border overflow-y-auto p-2 space-y-1">
          <button
            v-for="plugin in pluginStore.plugins"
            :key="plugin.pluginKey"
            @click="selectedPlugin = plugin.pluginKey"
            class="w-full text-left px-3 py-2 rounded-lg text-xs transition-all"
            :class="selectedPlugin === plugin.pluginKey
              ? 'bg-accent/10 border border-accent/20 text-text-strong'
              : 'text-text-soft hover:text-text-strong hover:bg-surface-3 border border-transparent'"
          >
            <div class="font-medium truncate">{{ plugin.pluginKey }}</div>
            <div class="flex items-center gap-1.5 mt-1">
              <span
                class="inline-block w-1.5 h-1.5 rounded-full"
                :class="plugin.status === 'active' ? 'bg-green-400' : plugin.status === 'error' ? 'bg-red-400' : 'bg-yellow-400'"
              />
              <span class="text-[0.6rem] text-text-muted">{{ plugin.status }}</span>
              <span class="text-[0.6rem] text-text-muted">· {{ plugin.operations.length }} ops</span>
            </div>
          </button>
        </div>

        <!-- Plugin detail (right content) -->
        <div class="flex-1 overflow-y-auto p-4">
          <template v-if="selectedPluginData">
            <div class="flex items-start justify-between mb-4">
              <div>
                <h3 class="text-sm font-semibold text-text-strong">{{ selectedPluginData.pluginKey }}</h3>
                <p v-if="selectedPluginData.description" class="text-xs text-text-muted mt-0.5">{{ selectedPluginData.description }}</p>
                <p v-if="selectedPluginData.endpointUrl" class="text-[0.6rem] text-text-muted mt-1 font-mono">{{ selectedPluginData.endpointUrl }}</p>
              </div>
              <div class="flex items-center gap-1.5">
                <span
                  class="px-2 py-0.5 text-[0.6rem] font-medium rounded-full border"
                  :class="statusColor(selectedPluginData.status)"
                >
                  {{ selectedPluginData.status }}
                </span>
              </div>
            </div>

            <!-- Action buttons -->
            <div class="flex items-center gap-2 mb-4">
              <button
                @click="handleReload(selectedPluginData.pluginKey)"
                class="px-2.5 py-1 text-[0.65rem] font-medium rounded-lg border border-surface-border text-text-soft hover:text-text-strong hover:border-accent/30 transition-all"
              >
                Reload
              </button>
              <button
                @click="handleUnregister(selectedPluginData.pluginKey)"
                class="px-2.5 py-1 text-[0.65rem] font-medium rounded-lg border border-red-400/20 text-red-400 hover:bg-red-400/10 transition-all"
              >
                Unregister
              </button>
            </div>

            <!-- Operations list -->
            <h4 class="text-xs font-medium text-text-strong mb-2">
              Operations ({{ selectedPluginData.operations.length }})
            </h4>

            <div v-if="selectedPluginData.operations.length === 0" class="text-xs text-text-muted italic">
              No operations registered.
            </div>

            <div class="space-y-2">
              <div
                v-for="op in selectedPluginData.operations"
                :key="op.operationType"
                class="rounded-lg border border-surface-border overflow-hidden"
              >
                <!-- Operation header (always visible) -->
                <button
                  @click="expandedOp = expandedOp === op.operationType ? null : op.operationType"
                  class="w-full flex items-center justify-between px-3 py-2 text-xs hover:bg-surface-3/50 transition-all"
                >
                  <div class="flex items-center gap-2 min-w-0">
                    <svg
                      class="w-3 h-3 shrink-0 text-text-muted transition-transform"
                      :class="expandedOp === op.operationType ? 'rotate-90' : ''"
                      viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"
                    >
                      <path d="m9 18 6-6-6-6" />
                    </svg>
                    <span class="font-medium text-text-strong truncate">{{ op.operationType }}</span>
                  </div>
                  <div class="flex items-center gap-2 shrink-0">
                    <span class="text-[0.6rem] text-text-muted bg-surface-3 px-1.5 py-0.5 rounded">{{ op.workerCapability }}</span>
                    <span class="text-[0.6rem] text-text-muted">v{{ op.version }}</span>
                  </div>
                </button>

                <!-- Expanded details -->
                <div v-if="expandedOp === op.operationType" class="px-3 pb-3 space-y-3 border-t border-surface-border pt-2">
                  <p v-if="op.description" class="text-[0.65rem] text-text-muted">{{ op.description }}</p>

                  <!-- Input schema preview -->
                  <div v-if="op.inputSchemaJson">
                    <h5 class="text-[0.6rem] font-medium text-text-strong uppercase tracking-wider mb-1">Input Schema</h5>
                    <DynamicFormRenderer
                      v-if="formatSchema(op.inputSchemaJson)"
                      :schema="formatSchema(op.inputSchemaJson)!"
                      :modelValue="{}"
                      @update:modelValue="() => {}"
                    />
                    <pre v-else class="text-[0.55rem] text-text-muted bg-surface-3 p-2 rounded overflow-x-auto">{{ op.inputSchemaJson }}</pre>
                  </div>

                  <!-- Output schema preview -->
                  <div v-if="op.outputSchemaJson">
                    <h5 class="text-[0.6rem] font-medium text-text-strong uppercase tracking-wider mb-1">Output Schema</h5>
                    <pre class="text-[0.55rem] text-text-muted bg-surface-3 p-2 rounded overflow-x-auto max-h-24">{{ op.outputSchemaJson }}</pre>
                  </div>
                </div>
              </div>
            </div>
          </template>

          <!-- No plugin selected -->
          <div v-else class="flex items-center justify-center h-full">
            <p class="text-xs text-text-muted">Select a plugin from the list.</p>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>
