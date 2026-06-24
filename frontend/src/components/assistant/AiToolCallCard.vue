<script setup lang="ts">
import { ref, computed } from 'vue'
import AppSpinner from '@/components/ui/AppSpinner.vue'
import AppBadge from '@/components/ui/AppBadge.vue'
import type { DirectorAiAction } from '@/types/director-assistant'

const props = defineProps<{
  action: DirectorAiAction
}>()

const expanded = ref(false)

function toggleExpand() {
  if (props.action.payloadJson || props.action.resultJson) {
    expanded.value = !expanded.value
  }
}

const statusIcon = computed(() => {
  switch (props.action.status) {
    case 'running': return 'spinner'
    case 'success':
    case 'approved': return 'check'
    case 'failed':
    case 'rejected': return 'xmark'
    default: return 'clock'
  }
})

const badgeVariant = computed(() => {
  switch (props.action.status) {
    case 'running': return 'info'
    case 'success':
    case 'approved': return 'success'
    case 'failed':
    case 'rejected': return 'danger'
    default: return 'default'
  }
})

const statusLabel = computed(() => {
  switch (props.action.status) {
    case 'pending': return 'Pending'
    case 'running': return 'Running'
    case 'success': return 'Done'
    case 'failed': return 'Failed'
    case 'approved': return 'Approved'
    case 'rejected': return 'Rejected'
  }
})

function toolIcon(type: string): string {
  switch (type) {
    case 'read': return '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M2 12s3-7 10-7 10 7 10 7-3 7-10 7-10-7-10-7Z"/><circle cx="12" cy="12" r="3"/></svg>'
    case 'propose': return '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M9.663 17h4.673M12 3v1m6.364 1.636l-.707.707M21 12h-1M4 12H3m3.343-5.657l-.707-.707m2.828 9.9a5 5 0 117.072 0l-.548.547A3.374 3.374 0 0014 18.469V19a2 2 0 11-4 0v-.531c0-.895-.356-1.754-.988-2.386l-.548-.547z"/></svg>'
    case 'mutate': return '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M16.862 4.487l1.687-1.688a1.875 1.875 0 112.652 2.652L10.582 16.07a4.5 4.5 0 01-1.897 1.13L6 18l.8-2.685a4.5 4.5 0 011.13-1.897l8.932-8.931zm0 0L19.5 7.125M18 14v4.75A2.25 2.25 0 0115.75 21H5.25A2.25 2.25 0 013 18.75V8.25A2.25 2.25 0 015.25 6H10"/></svg>'
    case 'observe': return '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><circle cx="11" cy="11" r="8"/><path d="m21 21-4.35-4.35"/></svg>'
    case 'ui': return '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M15 15l-2 5L9 9l11 4-5 2zm0 0l5 5"/></svg>'
    default: return '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><path d="M12 16v-4M12 8h.01"/></svg>'
  }
}

function formatDuration(ms: number | undefined): string {
  if (ms === undefined || ms === null) return ''
  if (ms < 1000) return `${Math.round(ms)}ms`
  return `${(ms / 1000).toFixed(1)}s`
}

function truncateJson(json: string | undefined, maxLen = 120): string {
  if (!json) return ''
  try {
    const parsed = JSON.parse(json)
    const formatted = JSON.stringify(parsed, null, 1)
    return formatted.length > maxLen ? formatted.slice(0, maxLen) + '…' : formatted
  } catch {
    return json.length > maxLen ? json.slice(0, maxLen) + '…' : json
  }
}
</script>

<template>
  <div
    class="group relative rounded-lg border transition-all duration-200 cursor-pointer select-none"
    :class="[
      action.status === 'running'
        ? 'border-accent/30 bg-accent/5'
        : action.status === 'failed' || action.status === 'rejected'
          ? 'border-danger/20 bg-danger/5'
          : action.status === 'success' || action.status === 'approved'
            ? 'border-success/20 bg-raise'
            : 'border-surface-border bg-raise',
      (action.payloadJson || action.resultJson) ? 'hover:border-surface-border/80' : 'cursor-default',
    ]"
    @click="toggleExpand"
  >
    <!-- Header row: icon + summary + status badge + duration + expand chevron -->
    <div class="flex items-center gap-2.5 px-3 py-2">
      <!-- Tool type icon -->
      <span
        class="shrink-0 w-7 h-7 flex items-center justify-center rounded-md transition-colors duration-200"
        :class="[
          action.status === 'running' ? 'bg-accent/15 text-accent' :
          action.status === 'success' || action.status === 'approved' ? 'bg-success/15 text-success' :
          action.status === 'failed' || action.status === 'rejected' ? 'bg-danger/15 text-danger' :
          'bg-raise text-text-muted'
        ]"
        v-html="toolIcon(action.type)"
      />

      <!-- Summary -->
      <div class="flex-1 min-w-0">
        <p class="m-0 text-xs font-medium text-text-strong truncate leading-relaxed">
          {{ action.summary || action.tool }}
        </p>
      </div>

      <!-- Status indicator -->
      <div class="shrink-0 flex items-center gap-1.5">
        <!-- Animated status icon -->
        <span v-if="statusIcon === 'spinner'" class="flex">
          <AppSpinner size="sm" variant="accent" />
        </span>
        <span
          v-else-if="statusIcon === 'check'"
          class="w-4 h-4 flex items-center justify-center text-success transition-all duration-300"
        >
          <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round">
            <polyline points="20 6 9 17 4 12" />
          </svg>
        </span>
        <span
          v-else-if="statusIcon === 'xmark'"
          class="w-4 h-4 flex items-center justify-center text-danger"
        >
          <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round">
            <path d="M18 6L6 18M6 6l12 12" />
          </svg>
        </span>
        <span
          v-else
          class="w-4 h-4 flex items-center justify-center text-text-muted"
        >
          <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round">
            <circle cx="12" cy="12" r="10"/>
            <polyline points="12 6 12 12 16 14"/>
          </svg>
        </span>

        <AppBadge :variant="badgeVariant" size="sm">{{ statusLabel }}</AppBadge>

        <span v-if="action.durationMs !== undefined && action.durationMs !== null" class="text-[10px] font-mono text-text-muted tabular-nums">
          {{ formatDuration(action.durationMs) }}
        </span>
      </div>

      <!-- Expand chevron (only if details available) -->
      <span
        v-if="action.payloadJson || action.resultJson"
        class="shrink-0 w-4 h-4 flex items-center justify-center text-text-muted transition-transform duration-200"
        :class="{ 'rotate-180': expanded }"
      >
        <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <polyline points="6 9 12 15 18 9" />
        </svg>
      </span>
    </div>

    <!-- Expanded details -->
    <div
      v-if="expanded && (action.payloadJson || action.resultJson)"
      class="border-t border-surface-border/50 mx-3"
    >
      <div class="py-2 space-y-1.5">
        <div v-if="action.payloadJson" class="space-y-0.5">
          <span class="text-[10px] font-medium text-text-muted uppercase tracking-wider">Payload</span>
          <pre class="m-0 text-[11px] leading-relaxed text-text-soft font-mono bg-sink rounded p-2 overflow-x-auto whitespace-pre-wrap">{{ truncateJson(action.payloadJson) }}</pre>
        </div>
        <div v-if="action.resultJson" class="space-y-0.5">
          <span class="text-[10px] font-medium text-text-muted uppercase tracking-wider">Result</span>
          <pre class="m-0 text-[11px] leading-relaxed text-text-soft font-mono bg-sink rounded p-2 overflow-x-auto whitespace-pre-wrap">{{ truncateJson(action.resultJson) }}</pre>
        </div>
      </div>
    </div>
  </div>
</template>
