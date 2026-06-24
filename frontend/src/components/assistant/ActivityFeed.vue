<script setup lang="ts">
import { ref, watch, nextTick } from 'vue'
import AppButton from '@/components/ui/AppButton.vue'
import type { AiActivityDto } from '@/types/director-assistant'

const props = defineProps<{
  activities: AiActivityDto[]
}>()

const emit = defineEmits<{
  review: [activityId: string]
}>()

const feedRef = ref<HTMLElement | null>(null)
const expanded = ref<Set<string>>(new Set())

function toggleExpand(id: string) {
  const next = new Set(expanded.value)
  if (next.has(id)) next.delete(id)
  else next.add(id)
  expanded.value = next
}

watch(
  () => props.activities.length,
  () => {
    nextTick(() => {
      if (feedRef.value) {
        feedRef.value.scrollTop = feedRef.value.scrollHeight
      }
    })
  },
)

const severityConfig: Record<string, { dot: string; bg: string }> = {
  success: { dot: 'bg-success', bg: 'bg-success/5' },
  warning: { dot: 'bg-warning', bg: 'bg-warning/5' },
  error: { dot: 'bg-danger', bg: 'bg-danger/5' },
  info: { dot: 'bg-accent', bg: 'bg-accent/5' },
  review: { dot: 'bg-purple-500', bg: 'bg-purple-500/5' },
}

function getSeverityCfg(severity: string) {
  return severityConfig[severity] ?? { dot: 'bg-text-muted', bg: 'bg-raise' }
}

function activityIcon(activityType: string): string {
  switch (activityType) {
    case 'thinking':
      return '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M12 2l1.5 6.5L20 10l-6.5 1.5L12 18l-1.5-6.5L4 10l6.5-1.5z"/></svg>'
    case 'executing':
      return '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><polygon points="5 3 19 12 5 21 5 3"/></svg>'
    case 'completed':
      return '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><polyline points="20 6 9 17 4 12"/></svg>'
    case 'failed':
      return '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><path d="M15 9l-6 6M9 9l6 6"/></svg>'
    case 'reviewing':
      return '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"><path d="M2 12s3-7 10-7 10 7 10 7-3 7-10 7-10-7-10-7Z"/><circle cx="12" cy="12" r="3"/></svg>'
    default:
      return '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><path d="M12 16v-4M12 8h.01"/></svg>'
  }
}

function relativeTime(iso: string): string {
  const diff = Date.now() - new Date(iso).getTime()
  const seconds = Math.floor(diff / 1000)
  if (seconds < 60) return `${seconds}s ago`
  const minutes = Math.floor(seconds / 60)
  if (minutes < 60) return `${minutes}m ago`
  const hours = Math.floor(minutes / 60)
  if (hours < 24) return `${hours}h ago`
  const days = Math.floor(hours / 24)
  return `${days}d ago`
}

function renderTable(md: string): string {
  const lines = md.split('\n').filter((l) => l.trim())
  let html = '<div class="space-y-0.5">'
  for (const line of lines) {
    if (line.startsWith('|') && line.endsWith('|')) {
      const cells = line
        .split('|')
        .map((c) => c.trim())
        .filter(Boolean)
      if (cells.every((c) => /^-+$/.test(c))) continue
      html += `<div class="flex gap-3 text-[11px] py-0.5 ${cells.every(() => true) ? '' : ''}">`
      for (const cell of cells) {
        const isHeader = /^\*{1,2}/.test(cell)
        html += `<span class="${isHeader ? 'text-text-strong font-medium' : 'text-text-soft'} flex-1">${cell.replace(/^\*{1,2}|\*{1,2}$/g, '')}</span>`
      }
      html += '</div>'
    } else {
      html += `<p class="m-0 text-[11px] text-text-soft">${line}</p>`
    }
  }
  html += '</div>'
  return html
}
</script>

<template>
  <div class="flex flex-col">
    <!-- Empty state -->
    <div
      v-if="activities.length === 0"
      class="flex flex-col items-center justify-center py-6 text-center"
    >
      <span class="w-8 h-8 text-text-muted/40 mb-2">
        <svg width="32" height="32" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1" stroke-linecap="round" stroke-linejoin="round">
          <circle cx="12" cy="12" r="10"/>
          <polyline points="12 6 12 12 16 14"/>
        </svg>
      </span>
      <p class="m-0 text-xs text-text-muted">No AI activity yet</p>
    </div>

    <!-- Activity entries -->
    <div
      v-else
      ref="feedRef"
      class="overflow-y-auto max-h-[180px] scroll-smooth space-y-0.5"
    >
      <div
        v-for="act in activities"
        :key="act.id"
        class="group rounded-md transition-colors duration-150"
        :class="[
          expanded.has(act.id) ? getSeverityCfg(act.severity).bg : 'hover:bg-raise',
        ]"
      >
        <!-- Compact row (~40px) -->
        <div class="flex items-center gap-2 px-2.5 py-2 min-h-[36px]">
          <!-- Severity dot -->
          <span
            class="shrink-0 w-[7px] h-[7px] rounded-full"
            :class="getSeverityCfg(act.severity).dot"
          />

          <!-- Activity icon -->
          <span
            class="shrink-0 w-5 h-5 flex items-center justify-center text-text-muted"
            v-html="activityIcon(act.activityType)"
          />

          <!-- Summary -->
          <span class="flex-1 min-w-0 text-xs text-text-soft truncate leading-relaxed">
            {{ act.summary }}
          </span>

          <!-- Timestamp -->
          <span class="shrink-0 text-[10px] font-mono text-text-muted tabular-nums">
            {{ relativeTime(act.occurredAt) }}
          </span>

          <!-- Review button -->
          <AppButton
            v-if="act.severity === 'review'"
            variant="ghost"
            size="sm"
            class="shrink-0 opacity-0 group-hover:opacity-100 transition-opacity"
            @click="emit('review', act.id)"
          >
            Review
          </AppButton>

          <!-- Expand toggle (only if has details) -->
          <button
            v-if="act.detailsMarkdown"
            class="shrink-0 w-4 h-4 flex items-center justify-center text-text-muted transition-transform duration-200 hover:text-text-strong"
            :class="{ 'rotate-180': expanded.has(act.id) }"
            @click="toggleExpand(act.id)"
          >
            <svg width="10" height="10" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round">
              <polyline points="6 9 12 15 18 9" />
            </svg>
          </button>
        </div>

        <!-- Expanded details -->
        <div
          v-if="expanded.has(act.id) && act.detailsMarkdown"
          class="border-t border-surface-border/40 mx-3 pb-2"
        >
          <div
            class="mt-1.5 rounded bg-sink p-2"
            v-html="renderTable(act.detailsMarkdown)"
          />
        </div>
      </div>
    </div>
  </div>
</template>