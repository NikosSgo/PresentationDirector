<script setup lang="ts">
import { ref } from 'vue'
import AppModal from '@/components/ui/AppModal.vue'
import AppButton from '@/components/ui/AppButton.vue'
import { toast } from 'vue-sonner'
import { toError } from '@/utils/toError'
import { projectService } from '@/services/projectService'
import { useProjectAssets } from '@/composables/useProjectData'
import { useUploadQueue, type UploadItem } from '@/composables/useUploadQueue'
import { useQueryCache } from '@pinia/colada'
import type { DirectorAsset } from '@/types/director-project'

const props = defineProps<{
  open: boolean
  projectId: string
}>()

const emit = defineEmits<{
  close: []
}>()

const cache = useQueryCache()
const { data: assets, asyncStatus } = useProjectAssets(props.projectId)
const queue = useUploadQueue(props.projectId)

const importUrl = ref('')
const importing = ref(false)
async function importFromUrl() {
  const url = importUrl.value.trim()
  if (!url) return
  importing.value = true
  try {
    await projectService.importFromUrl(props.projectId, url)
    importUrl.value = ''
    await cache.invalidateQueries({ key: ['projects', props.projectId, 'assets'] })
    toast.success('Importing from URL — re-probing')
  } catch (e: unknown) {
    toast.error(toError(e).message || 'Import failed')
  } finally {
    importing.value = false
  }
}

const activeTab = ref<'upload' | 'assets'>('upload')
const fileInputRef = ref<HTMLInputElement | null>(null)
const dragOver = ref(false)

function onFilesSelected(e: Event) {
  const input = e.target as HTMLInputElement
  if (input.files && input.files.length > 0) {
    queue.enqueue(input.files)
    input.value = ''
  }
}
function onDropZoneClick() { fileInputRef.value?.click() }
function onDrop(e: DragEvent) {
  e.preventDefault()
  dragOver.value = false
  if (e.dataTransfer?.files?.length) queue.enqueue(e.dataTransfer.files)
}

function formatBytes(bytes: number): string {
  if (bytes === 0) return '0 B'
  const units = ['B', 'KB', 'MB', 'GB']
  const i = Math.floor(Math.log(bytes) / Math.log(1024))
  return `${(bytes / Math.pow(1024, i)).toFixed(1)} ${units[i]}`
}
function formatDuration(seconds: number | null): string {
  if (seconds === null || seconds === undefined) return '-'
  const m = Math.floor(seconds / 60)
  const s = Math.floor(seconds % 60)
  return `${m}:${s.toString().padStart(2, '0')}`
}
function statusColor(status: DirectorAsset['status']): string {
  switch (status) {
    case 'ready': return 'text-success border-success/30 bg-success/10'
    case 'probing': return 'text-warning border-warning/30 bg-warning/10'
    case 'uploaded': return 'text-accent border-accent/30 bg-accent/10'
    case 'failed': return 'text-danger border-danger/30 bg-danger/10'
    case 'archived': return 'text-text-muted border-surface-border bg-raise'
  }
}
function itemStatusLabel(item: UploadItem): string {
  switch (item.status) {
    case 'uploading': return `${Math.round(item.progress * 100)}%`
    case 'done': return 'Done'
    case 'error': return item.error || 'Error'
    case 'canceled': return 'Canceled'
    default: return 'Queued'
  }
}
</script>

<template>
  <AppModal :open="open" title="Import Media" size="lg" :closable="true" @close="emit('close')">
    <div class="flex gap-0 -mt-1 mb-4 border-b border-surface-border">
      <button class="px-4 py-2.5 text-xs font-medium transition-colors relative" :class="activeTab === 'upload' ? 'text-accent' : 'text-text-muted hover:text-text-soft'" @click="activeTab = 'upload'">
        Upload
        <span v-if="activeTab === 'upload'" class="absolute bottom-0 left-0 right-0 h-[2px] bg-accent rounded-full" />
      </button>
      <button class="px-4 py-2.5 text-xs font-medium transition-colors relative" :class="activeTab === 'assets' ? 'text-accent' : 'text-text-muted hover:text-text-soft'" @click="activeTab = 'assets'">
        Assets
        <span v-if="activeTab === 'assets'" class="absolute bottom-0 left-0 right-0 h-[2px] bg-accent rounded-full" />
      </button>
    </div>

    <div v-if="activeTab === 'upload'" class="space-y-4">
      <div
        class="relative flex flex-col items-center justify-center rounded-xl border-2 border-dashed px-6 py-10 transition-colors cursor-pointer"
        :class="dragOver ? 'border-accent/60 bg-accent/[0.06]' : 'border-surface-border-strong bg-raise hover:border-accent/40 hover:bg-accent/[0.03]'"
        @click="onDropZoneClick"
        @drop="onDrop"
        @dragover.prevent="dragOver = true"
        @dragleave.prevent="dragOver = false"
      >
        <span class="w-10 h-10 text-text-muted mb-3">
          <svg width="40" height="40" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M12 16V4M8 8l4-4 4 4"/><path d="M4 17v2a2 2 0 002 2h12a2 2 0 002-2v-2"/></svg>
        </span>
        <p class="m-0 text-sm text-text-muted">Drop files here or click to browse</p>
        <p class="m-0 mt-1 text-xs text-text-muted/60">Multiple files supported · video, audio, images</p>
      </div>

      <input ref="fileInputRef" type="file" multiple accept="video/*,audio/*,image/*" class="hidden" @change="onFilesSelected" />

      <!-- Import from URL -->
      <div class="flex items-center gap-2">
        <input
          v-model="importUrl"
          type="url"
          placeholder="…or paste a media URL"
          class="flex-1 px-3 py-2 rounded-lg border border-surface-border bg-raise text-xs text-text-strong placeholder:text-text-muted focus:border-accent/50 outline-none"
          @keydown.enter="importFromUrl"
        />
        <AppButton variant="secondary" size="sm" :loading="importing" :disabled="!importUrl.trim()" @click="importFromUrl">Import</AppButton>
      </div>

      <!-- Upload queue -->
      <div v-if="queue.items.value.length > 0" class="space-y-2">
        <div class="flex items-center justify-between">
          <p class="m-0 text-[0.6rem] font-bold uppercase tracking-wider text-text-muted">Queue · {{ queue.items.value.length }}</p>
          <button class="text-[0.65rem] text-text-muted hover:text-text-soft" @click="queue.clearFinished()">Clear finished</button>
        </div>
        <div
          v-for="item in queue.items.value" :key="item.id"
          class="flex items-center gap-3 px-3 py-2 rounded-lg border border-surface-border bg-raise"
        >
          <div class="flex-1 min-w-0">
            <p class="m-0 text-xs text-text-strong truncate">{{ item.file.name }}</p>
            <div class="mt-1 h-1 rounded-full bg-sink overflow-hidden">
              <div
                class="h-full rounded-full transition-all"
                :class="item.status === 'error' || item.status === 'canceled' ? 'bg-danger' : item.status === 'done' ? 'bg-success' : 'bg-accent'"
                :style="{ width: `${item.status === 'done' ? 100 : Math.round(item.progress * 100)}%` }"
              />
            </div>
          </div>
          <span class="text-[0.6rem] w-16 text-right" :class="item.status === 'error' ? 'text-danger' : item.status === 'done' ? 'text-success' : 'text-text-muted'">{{ itemStatusLabel(item) }}</span>
          <button v-if="item.status === 'uploading' || item.status === 'pending'" class="text-text-muted hover:text-danger" title="Cancel" @click="queue.cancel(item.id)">
            <svg width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2"><path d="M4 4l8 8M12 4l-8 8"/></svg>
          </button>
          <button v-else-if="item.status === 'error' || item.status === 'canceled'" class="text-text-muted hover:text-accent" title="Retry" @click="queue.retry(item.id)">
            <svg width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2"><path d="M2 8a6 6 0 1 1 1.8 4.3M2 13v-3h3"/></svg>
          </button>
          <button v-else class="text-text-muted hover:text-text-strong" title="Remove" @click="queue.remove(item.id)">
            <svg width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2"><path d="M4 4l8 8M12 4l-8 8"/></svg>
          </button>
        </div>
      </div>
    </div>

    <div v-else class="space-y-2">
      <div v-if="asyncStatus === 'loading'" class="py-12 text-center text-sm text-text-muted">Loading assets...</div>
      <div v-else-if="!assets || assets.length === 0" class="py-12 text-center text-sm text-text-muted">No assets yet. Upload media to get started.</div>

      <div v-for="asset in assets" :key="asset.assetId" class="flex items-center gap-3 px-4 py-3 rounded-lg border border-surface-border bg-raise">
        <svg class="w-5 h-5 shrink-0 text-text-muted" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5"><rect x="1.5" y="2.5" width="13" height="11" rx="1.5"/><path d="M5.5 6v4"/><path d="M8 5v6"/><path d="M10.5 7v3"/></svg>
        <div class="flex-1 min-w-0">
          <p class="m-0 text-sm text-text-strong truncate">{{ asset.name }}</p>
          <p class="m-0 text-xs text-text-muted mt-0.5">
            {{ formatBytes(asset.sizeBytes) }}
            <span v-if="asset.durationSeconds !== null"> &middot; {{ formatDuration(asset.durationSeconds) }}</span>
          </p>
        </div>
        <span class="inline-flex items-center px-2 py-0.5 rounded text-[0.6rem] font-medium uppercase tracking-wider border" :class="statusColor(asset.status)">{{ asset.status }}</span>
      </div>
    </div>
  </AppModal>
</template>
