<script setup lang="ts">
import { computed } from 'vue'
import { usePluginStore } from '@/stores/plugin'
import AppBadge from '@/components/ui/AppBadge.vue'

const pluginStore = usePluginStore()
const loading = computed(() => pluginStore.isLoading)
</script>

<template>
  <section>
    <p class="m-0 mb-3 text-[0.65rem] font-bold tracking-[0.18em] uppercase text-accent">
      Plugins
      <span class="text-text-muted font-normal normal-case">({{ pluginStore.plugins.length }})</span>
    </p>
    <div v-if="pluginStore.plugins.length === 0" class="text-sm text-text-muted py-4 text-center">
      <p v-if="loading">Loading plugins...</p>
      <p v-else>No plugins registered. Plugin workers register automatically when they start.</p>
    </div>
    <div v-else class="rounded-lg border border-surface-border overflow-hidden divide-y divide-surface-border">
      <div
        v-for="plugin in pluginStore.plugins"
        :key="plugin.pluginKey"
        class="px-4 py-3 hover:bg-raise transition-colors"
      >
        <div class="flex items-center justify-between mb-1">
          <span class="text-sm font-medium text-text-strong">{{ plugin.pluginKey }}</span>
          <AppBadge :variant="plugin.status === 'online' ? 'success' : 'default'" size="sm">
            {{ plugin.status }}
          </AppBadge>
        </div>
        <p v-if="plugin.description" class="text-xs text-text-muted mb-2">
          {{ plugin.description }}
        </p>
        <div class="flex flex-wrap gap-1">
          <span
            v-for="op in plugin.operations"
            :key="op.operationType"
            class="px-1.5 py-0.5 rounded text-[0.55rem] bg-accent/10 text-accent font-mono"
          >
            {{ op.operationType }}
          </span>
        </div>
      </div>
    </div>
  </section>
</template>
