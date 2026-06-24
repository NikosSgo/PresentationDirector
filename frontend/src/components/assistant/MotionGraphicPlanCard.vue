<script setup lang="ts">
import { ref, computed, onMounted } from 'vue'
import AppButton from '@/components/ui/AppButton.vue'
import AppCard from '@/components/ui/AppCard.vue'
import { isMotionGraphicClarification } from '@/services/assistantService'
import type { MotionGraphicResult } from '@/services/assistantService'
import { projectService } from '@/services/projectService'
import { toast } from 'vue-sonner'

const props = defineProps<{
  projectId: string
  result: MotionGraphicResult
}>()

const emit = defineEmits<{
  dismiss: []
}>()

const codeExpanded = ref(false)
const videoUrl = ref<string | null>(null)
const videoLoading = ref(false)

const isClarification = computed(() => isMotionGraphicClarification(props.result))
const plan = computed(() => isClarification.value ? null : props.result as Exclude<MotionGraphicResult, { clarification: string }>)

const codeLines = computed(() => plan.value?.componentCode?.split('\n') ?? [])
const visibleLines = computed(() => codeExpanded.value ? codeLines.value : codeLines.value.slice(0, 8))
const hasMoreLines = computed(() => codeLines.value.length > 8)

// Load video preview blob URL
onMounted(async () => {
  if (!plan.value?.assetId) return
  videoLoading.value = true
  try {
    const url = await projectService.getAssetBlobUrl(props.projectId, plan.value.assetId)
    videoUrl.value = url
  } catch {
    // preview unavailable — not critical
  } finally {
    videoLoading.value = false
  }
})

function highlight(line: string): string {
  let s = line.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
  s = s.replace(/(\/\/.*$)/, '<span class="syn-comment">$1</span>')
  if (s.includes('syn-comment')) return s
  s = s.replace(/(`[^`]*`|'[^']*'|"[^"]*")/g, '<span class="syn-string">$1</span>')
  const kw = ['import','from','export','default','function','const','let','var','return','if','else','for','of','in','async','await','type','interface','extends']
  kw.forEach(k => { s = s.replace(new RegExp(`\\b(${k})\\b(?![^<]*>)`, 'g'), '<span class="syn-keyword">$1</span>') })
  s = s.replace(/\b(\d+(?:\.\d+)?)\b(?![^<]*>)/g, '<span class="syn-number">$1</span>')
  s = s.replace(/\b([A-Z][a-zA-Z0-9_]*)(?![^<]*>)/g, '<span class="syn-type">$1</span>')
  return s
}

function copyCode() {
  if (!plan.value?.componentCode) return
  navigator.clipboard.writeText(plan.value.componentCode)
  toast.success('TypeScript code copied')
}

function formatSeconds(s: number) {
  return s % 1 === 0 ? `${s}s` : `${s.toFixed(1)}s`
}
</script>

<template>
  <!-- Clarification card -->
  <AppCard v-if="isClarification" padding="sm" variant="default" class="border-l-2 border-l-amber-500/60">
    <div class="flex items-start gap-2.5">
      <span class="shrink-0 w-6 h-6 rounded-full bg-amber-500/15 flex items-center justify-center text-amber-400 mt-0.5">
        <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5">
          <circle cx="12" cy="12" r="10"/><path d="M12 8v4M12 16h.01"/>
        </svg>
      </span>
      <div class="flex-1 min-w-0">
        <p class="m-0 text-[11px] font-semibold text-amber-400/80 mb-1 uppercase tracking-wider">Clarification needed</p>
        <p class="m-0 text-sm text-text-strong leading-relaxed">{{ (result as any).clarification }}</p>
      </div>
    </div>
    <div class="flex gap-2 mt-3">
      <AppButton variant="ghost" size="sm" @click="emit('dismiss')">Dismiss</AppButton>
    </div>
  </AppCard>

  <!-- Success card -->
  <AppCard v-else-if="plan" padding="sm" variant="default" class="border-l-2 border-l-violet-500/70">
    <!-- Header -->
    <div class="flex items-start gap-2 mb-3">
      <span class="shrink-0 w-7 h-7 rounded-lg bg-violet-500/15 flex items-center justify-center text-violet-400">
        <svg width="14" height="14" viewBox="0 0 24 24" fill="currentColor">
          <path d="M12 2l1.5 6.5L20 10l-6.5 1.5L12 18l-1.5-6.5L4 10l6.5-1.5z"/>
        </svg>
      </span>
      <div class="flex-1 min-w-0">
        <div class="flex items-center gap-2 flex-wrap">
          <p class="m-0 text-xs font-semibold text-text-strong">Motion Graphic</p>
          <span class="font-mono text-[10px] bg-violet-500/10 text-violet-300 px-1.5 py-0.5 rounded">{{ plan.compositionId }}</span>
          <span class="text-[10px] text-text-muted">{{ formatSeconds(plan.durationSeconds) }}</span>
        </div>
        <p class="m-0 text-[11px] text-emerald-400 mt-1 flex items-center gap-1">
          <svg width="10" height="10" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3">
            <polyline points="20 6 9 17 4 12"/>
          </svg>
          Saved as project asset — drag to timeline from Assets panel
        </p>
      </div>
      <div class="flex items-center gap-1.5 shrink-0">
        <button
          class="w-6 h-6 flex items-center justify-center rounded text-text-muted/50 hover:text-text-muted hover:bg-raise transition-colors"
          title="Copy TypeScript source code"
          @click="copyCode"
        >
          <svg width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
            <rect x="9" y="9" width="13" height="13" rx="2"/><path d="M5 15H4a2 2 0 01-2-2V4a2 2 0 012-2h9a2 2 0 012 2v1"/>
          </svg>
        </button>
        <button
          class="text-[10px] text-text-muted/40 hover:text-text-muted/70 transition-colors px-1"
          @click="emit('dismiss')"
        >
          ✕
        </button>
      </div>
    </div>

    <!-- Video preview -->
    <div class="mb-3 rounded-lg overflow-hidden bg-sink border border-surface-border/30" style="aspect-ratio:16/9;max-height:160px;">
      <div v-if="videoLoading" class="w-full h-full flex items-center justify-center text-text-muted/40 text-xs">
        Loading preview…
      </div>
      <video
        v-else-if="videoUrl"
        :src="videoUrl"
        controls
        loop
        muted
        playsinline
        class="w-full h-full object-contain"
        style="background: transparent;"
      />
      <div v-else class="w-full h-full flex items-center justify-center text-text-muted/30 text-xs">
        Preview unavailable
      </div>
    </div>

    <!-- Asset info chip -->
    <div class="mb-2 flex items-center gap-1.5 text-[11px] text-text-muted">
      <svg width="10" height="10" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
        <rect x="2" y="3" width="20" height="14" rx="2"/><line x1="8" y1="21" x2="16" y2="21"/><line x1="12" y1="17" x2="12" y2="21"/>
      </svg>
      <span class="font-mono text-[10px] text-text-muted/60 truncate max-w-[200px]">{{ plan.assetName }}</span>
      <span class="text-text-muted/30">·</span>
      <span>VP8 / RGBA alpha</span>
    </div>

    <!-- Code preview -->
    <div class="relative rounded-lg overflow-hidden border border-surface-border/40" :class="codeExpanded ? 'max-h-[35vh]' : 'max-h-36'">
      <div class="flex items-center gap-1.5 px-3 py-1.5 bg-sink border-b border-surface-border/30">
        <span class="w-2 h-2 rounded-full bg-red-500/40"/>
        <span class="w-2 h-2 rounded-full bg-yellow-500/40"/>
        <span class="w-2 h-2 rounded-full bg-green-500/40"/>
        <span class="ml-2 text-[10px] font-mono text-text-muted/40">{{ plan.compositionId }}.tsx</span>
      </div>
      <div class="overflow-y-auto bg-sink" :style="codeExpanded ? 'max-height:calc(35vh - 28px)' : 'max-height:calc(144px - 28px)'">
        <pre class="m-0 p-3 text-[11px] font-mono leading-relaxed overflow-x-auto"><code><template v-for="(line, i) in visibleLines" :key="i"><span class="inline-flex w-full"><span class="select-none text-text-muted/30 w-6 shrink-0 text-right mr-3 tabular-nums">{{ i + 1 }}</span><span v-html="highlight(line)" /><span class="block" />
</span></template></code></pre>
      </div>
      <div v-if="!codeExpanded && hasMoreLines" class="absolute bottom-0 left-0 right-0 h-8 bg-gradient-to-t from-black/60 to-transparent pointer-events-none"/>
    </div>
    <button
      v-if="hasMoreLines"
      class="mt-1 flex items-center gap-1 text-[10px] text-text-muted/50 hover:text-text-muted transition-colors"
      @click="codeExpanded = !codeExpanded"
    >
      <svg width="9" height="9" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5"
        :class="codeExpanded ? 'rotate-180' : ''" class="transition-transform duration-150">
        <polyline points="6 9 12 15 18 9"/>
      </svg>
      {{ codeExpanded ? 'Collapse' : `Show all ${codeLines.length} lines` }}
    </button>
  </AppCard>
</template>

<style scoped>
:deep(.syn-keyword) { color: #7dd3fc; }
:deep(.syn-string)  { color: #86efac; }
:deep(.syn-comment) { color: #6b7280; font-style: italic; }
:deep(.syn-number)  { color: #fcd34d; }
:deep(.syn-type)    { color: #c4b5fd; }
</style>
