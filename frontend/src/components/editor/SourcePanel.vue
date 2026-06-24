<script setup lang="ts">
import { computed, ref, nextTick, toRef } from 'vue'
import { useStorage } from '@vueuse/core'
import { toast } from 'vue-sonner'
import { toError } from '@/utils/toError'
import { parseAssetMetadata, type DirectorAsset } from '@/types/director-project'
import AssetTile from '@/components/editor/AssetTile.vue'
import MediaCaptureModal from '@/components/modals/MediaCaptureModal.vue'
import { useAssetUsage } from '@/composables/useAssetUsage'
import { useAssetMutations } from '@/composables/useProjectData'
import { useUploadQueue } from '@/composables/useUploadQueue'
import { useAssetProbePolling } from '@/composables/useAssetProbePolling'
import { useProjectStore } from '@/stores/project'
import { useEditorStore } from '@/stores/editor'
import { projectService } from '@/services/projectService'
import { saveBlob } from '@/utils/saveBlob'
import { downloadFileName } from '@/utils/assetFileName'

const props = defineProps<{
  assets: DirectorAsset[]
  loading: boolean
}>()

const emit = defineEmits<{
  addAsset: [asset: DirectorAsset]
  loadSubtitleVtt: [asset: DirectorAsset]
  openUpload: []
}>()

const projectStore = useProjectStore()
const editorStore = useEditorStore()
const { usageCount, firstClipId } = useAssetUsage()
const projectId = computed(() => projectStore.currentProjectId ?? '')
const mutations = useAssetMutations(projectId.value)
const uploadQueue = useUploadQueue(projectId.value)
useAssetProbePolling(projectId.value, toRef(props, 'assets'))

// ── Drag-and-drop upload onto the panel ──
const panelDragOver = ref(false)
function onPanelDragOver(e: DragEvent) {
  // Only react to OS file drags, not internal asset/transition drags.
  if (e.dataTransfer?.types?.includes('Files')) {
    e.preventDefault()
    panelDragOver.value = true
  }
}
function onPanelDrop(e: DragEvent) {
  panelDragOver.value = false
  if (e.dataTransfer?.files?.length) {
    e.preventDefault()
    uploadQueue.enqueue(e.dataTransfer.files)
    toast.info(`Uploading ${e.dataTransfer.files.length} file(s)…`)
  }
}

// ── View prefs (persisted) ──
const viewMode = useStorage<'list' | 'grid'>('director-media-view', 'list')
const sortBy = useStorage<'name' | 'date' | 'duration' | 'size'>('director-media-sort', 'date')
const groupByType = useStorage('director-media-group', true)

// ── Filters ──
const search = ref('')
const typeFilter = ref<'all' | 'video' | 'audio' | 'image' | 'text'>('all')
const usageFilter = ref<'all' | 'used' | 'unused'>('all')
const showArchived = ref(false)
const tagFilter = ref<string | null>(null)

function assetTags(a: DirectorAsset): string[] {
  return parseAssetMetadata(a.metadataJson).tags ?? []
}
const allTags = computed(() => {
  const set = new Set<string>()
  for (const a of props.assets) for (const t of assetTags(a)) set.add(t)
  return [...set].sort()
})

type AssetKind = 'video' | 'audio' | 'image' | 'text' | 'other'
function kindOf(a: DirectorAsset): AssetKind {
  if (a.contentType === 'text/vtt') return 'text'
  if (a.contentType?.startsWith('video/')) return 'video'
  if (a.contentType?.startsWith('audio/')) return 'audio'
  if (a.contentType?.startsWith('image/')) return 'image'
  return 'other'
}

const filtered = computed(() => {
  const q = search.value.trim().toLowerCase()
  let list = props.assets.filter((a) => {
    if (!showArchived.value && a.status === 'archived') return false
    if (typeFilter.value !== 'all' && kindOf(a) !== typeFilter.value) return false
    if (usageFilter.value === 'used' && usageCount(a.assetId) === 0) return false
    if (usageFilter.value === 'unused' && usageCount(a.assetId) > 0) return false
    if (tagFilter.value && !assetTags(a).includes(tagFilter.value)) return false
    if (q && !a.name.toLowerCase().includes(q)) return false
    return true
  })
  list = [...list].sort((a, b) => {
    switch (sortBy.value) {
      case 'name': return a.name.localeCompare(b.name)
      case 'duration': return (b.durationSeconds ?? 0) - (a.durationSeconds ?? 0)
      case 'size': return b.sizeBytes - a.sizeBytes
      case 'date':
      default: return new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime()
    }
  })
  return list
})

const GROUP_ORDER: AssetKind[] = ['video', 'audio', 'image', 'text', 'other']
const GROUP_LABELS: Record<AssetKind, string> = {
  video: 'Video', audio: 'Audio', image: 'Images', text: 'Subtitles', other: 'Other',
}
const groups = computed(() => {
  if (!groupByType.value || typeFilter.value !== 'all') {
    return [{ kind: 'all' as const, label: '', items: filtered.value }]
  }
  return GROUP_ORDER
    .map((kind) => ({ kind, label: GROUP_LABELS[kind], items: filtered.value.filter((a) => kindOf(a) === kind) }))
    .filter((g) => g.items.length > 0)
})

// ── Context menu ──
const ctxMenu = ref<{ open: boolean; x: number; y: number; asset: DirectorAsset | null }>({
  open: false, x: 0, y: 0, asset: null,
})
function openContextMenu(event: MouseEvent, asset: DirectorAsset) {
  ctxMenu.value = {
    open: true,
    x: Math.min(event.clientX, window.innerWidth - 180),
    y: Math.min(event.clientY, window.innerHeight - 240),
    asset,
  }
}
function closeContextMenu() { ctxMenu.value.open = false }

// ── Operations ──
const renamingId = ref<string | null>(null)
const renameValue = ref('')
const renameInput = ref<HTMLInputElement | null>(null)

async function startRename(asset: DirectorAsset) {
  closeContextMenu()
  renamingId.value = asset.assetId
  renameValue.value = asset.name
  await nextTick()
  renameInput.value?.focus()
  renameInput.value?.select()
}
async function commitRename(asset: DirectorAsset) {
  const name = renameValue.value.trim()
  renamingId.value = null
  if (!name || name === asset.name) return
  try {
    await mutations.rename.mutateAsync({ assetId: asset.assetId, name })
    toast.success('Renamed')
  } catch (e: unknown) { toast.error(toError(e).message || 'Rename failed') }
}

function reveal(asset: DirectorAsset) {
  closeContextMenu()
  const clipId = firstClipId(asset.assetId)
  if (clipId) editorStore.selectClip(clipId)
  else toast.info('Not used on the timeline')
}

const downloadingId = ref<string | null>(null)
async function download(asset: DirectorAsset) {
  closeContextMenu()
  if (downloadingId.value) return
  downloadingId.value = asset.assetId
  try {
    const blob = await projectService.downloadAsset(projectId.value, asset.assetId)
    saveBlob(blob, downloadFileName(asset))
  } catch (e: unknown) {
    toast.error(toError(e).message || 'Download failed')
  } finally {
    downloadingId.value = null
  }
}

async function retryProbe(asset: DirectorAsset) {
  closeContextMenu()
  try {
    await mutations.retryProbe.mutateAsync(asset.assetId)
    toast.success('Re-probing…')
  } catch (e: unknown) { toast.error(toError(e).message || 'Retry failed') }
}

async function archive(asset: DirectorAsset) {
  closeContextMenu()
  try {
    await mutations.archive.mutateAsync(asset.assetId)
    toast.success('Archived')
  } catch (e: unknown) { toast.error(toError(e).message || 'Archive failed') }
}

async function remove(asset: DirectorAsset) {
  closeContextMenu()
  const used = usageCount(asset.assetId)
  if (used > 0 && !window.confirm(`"${asset.name}" is used by ${used} clip(s) on the timeline. Delete anyway?`)) return
  try {
    await mutations.remove.mutateAsync(asset.assetId)
    toast.success('Deleted')
  } catch (e: unknown) { toast.error(toError(e).message || 'Delete failed') }
}

// ── Replace (relink) ──
const replaceInput = ref<HTMLInputElement | null>(null)
const replaceTargetId = ref<string | null>(null)
function startReplace(asset: DirectorAsset) {
  closeContextMenu()
  replaceTargetId.value = asset.assetId
  replaceInput.value?.click()
}
async function onReplaceFile(e: Event) {
  const input = e.target as HTMLInputElement
  const file = input.files?.[0]
  const assetId = replaceTargetId.value
  input.value = ''
  if (!file || !assetId) return
  try {
    await mutations.replace.mutateAsync({ assetId, file })
    toast.success('Asset replaced — re-probing')
  } catch (err: unknown) { toast.error(toError(err).message || 'Replace failed') }
}

// ── Tags ──
async function editTags(asset: DirectorAsset) {
  closeContextMenu()
  const current = assetTags(asset).join(', ')
  const next = window.prompt('Tags (comma-separated):', current)
  if (next === null) return
  const tags = next.split(',').map((t) => t.trim()).filter(Boolean)
  try {
    await mutations.setTags.mutateAsync({ assetId: asset.assetId, tags })
    toast.success('Tags updated')
  } catch (e: unknown) { toast.error(toError(e).message || 'Tag update failed') }
}

// ── Device capture (#13) ──
const captureOpen = ref(false)

// ── Transitions palette ──
const TRANSITION_TYPES = [
  { value: 'cross-dissolve', label: 'Cross Dissolve', icon: 'XF' },
  { value: 'dip-to-black', label: 'Dip to Black', icon: 'DB' },
  { value: 'fade-to-white', label: 'Fade to White', icon: 'FW' },
  { value: 'slide-left', label: 'Slide Left', icon: 'SL' },
  { value: 'slide-right', label: 'Slide Right', icon: 'SR' },
  { value: 'wipe-left', label: 'Wipe Left', icon: 'WL' },
  { value: 'wipe-right', label: 'Wipe Right', icon: 'WR' },
  { value: 'smooth-left', label: 'Smooth Left', icon: 'ML' },
  { value: 'smooth-right', label: 'Smooth Right', icon: 'MR' },
  { value: 'circle-open', label: 'Circle Open', icon: 'CO' },
  { value: 'circle-close', label: 'Circle Close', icon: 'CC' },
  { value: 'radial', label: 'Radial', icon: 'RD' },
  { value: 'dissolve', label: 'Grain Dissolve', icon: 'GD' },
  { value: 'pixelize', label: 'Pixelize', icon: 'PX' },
  { value: 'blur-dissolve', label: 'Blur Dissolve', icon: 'BL' },
  { value: 'zoom-in', label: 'Zoom In', icon: 'ZM' },
]
const transitionsOpen = ref(false)
function onTransitionDragStart(event: DragEvent, type: string) {
  event.dataTransfer?.setData('application/director-transition', type)
  event.dataTransfer!.effectAllowed = 'copy'
}

const TYPE_TABS: { value: typeof typeFilter.value; label: string }[] = [
  { value: 'all', label: 'All' },
  { value: 'video', label: 'Video' },
  { value: 'audio', label: 'Audio' },
  { value: 'image', label: 'Image' },
  { value: 'text', label: 'CC' },
]
</script>

<template>
  <div
    class="relative flex flex-col h-full overflow-hidden"
    @click="closeContextMenu"
    @dragover="onPanelDragOver"
    @dragleave="panelDragOver = false"
    @drop="onPanelDrop"
  >
    <div v-if="panelDragOver" class="absolute inset-0 z-[150] flex items-center justify-center bg-accent/10 border-2 border-dashed border-accent/60 rounded-xl pointer-events-none">
      <span class="text-xs font-semibold text-accent">Drop to upload</span>
    </div>
    <div v-if="uploadQueue.anyActive.value" class="px-3 py-1.5 bg-accent/10 border-b border-accent/20 text-[0.65rem] text-accent">
      Uploading {{ uploadQueue.activeCount.value }} file(s)…
    </div>
    <!-- Header -->
    <div class="flex items-center justify-between px-3 py-2 border-b border-surface-border">
      <div>
        <p class="text-[0.65rem] font-bold tracking-[0.18em] uppercase text-accent">Source Media</p>
        <p class="text-xs text-text-muted mt-0.5">{{ filtered.length }} / {{ assets.length }} assets</p>
      </div>
      <div class="flex items-center gap-1">
        <button
          class="shrink-0 w-7 h-7 rounded-lg border border-surface-border hover:border-accent/40 hover:bg-accent/10 flex items-center justify-center text-text-soft hover:text-accent transition-all"
          :title="viewMode === 'list' ? 'Grid view' : 'List view'"
          @click="viewMode = viewMode === 'list' ? 'grid' : 'list'"
        >
          <svg v-if="viewMode === 'list'" width="14" height="14" viewBox="0 0 16 16" fill="currentColor"><rect x="1" y="1" width="6" height="6" rx="1"/><rect x="9" y="1" width="6" height="6" rx="1"/><rect x="1" y="9" width="6" height="6" rx="1"/><rect x="9" y="9" width="6" height="6" rx="1"/></svg>
          <svg v-else width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2"><path d="M2 4h12M2 8h12M2 12h12"/></svg>
        </button>
        <button
          class="shrink-0 w-7 h-7 rounded-lg border border-surface-border hover:border-accent/40 hover:bg-accent/10 flex items-center justify-center text-text-soft hover:text-accent transition-all"
          title="Record from camera or screen"
          @click="captureOpen = true"
        >
          <svg width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6"><circle cx="8" cy="8" r="3.2"/><circle cx="8" cy="8" r="6.2"/></svg>
        </button>
        <button
          class="shrink-0 w-7 h-7 rounded-lg border border-surface-border hover:border-accent/40 hover:bg-accent/10 flex items-center justify-center text-text-soft hover:text-accent transition-all"
          title="Import media"
          @click="emit('openUpload')"
        >
          <svg width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 5l-4-4-4 4"/><path d="M8 1v10"/><path d="M2 13v1a1 1 0 001 1h10a1 1 0 001-1v-1"/></svg>
        </button>
      </div>
    </div>

    <!-- Toolbar: search + filters + sort -->
    <div class="px-3 py-2 border-b border-surface-border space-y-2">
      <div class="relative">
        <svg class="absolute left-2 top-1/2 -translate-y-1/2 w-3 h-3 text-text-muted" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6"><circle cx="7" cy="7" r="5"/><path d="M11 11l3 3"/></svg>
        <input
          v-model="search"
          type="text"
          placeholder="Search media…"
          class="w-full pl-7 pr-2 py-1.5 rounded-lg border border-surface-border bg-sink text-xs text-text-strong placeholder:text-text-muted focus:border-accent/50 outline-none"
        />
      </div>
      <div class="flex items-center gap-1 flex-wrap">
        <button
          v-for="tab in TYPE_TABS" :key="tab.value"
          class="px-2 py-0.5 rounded-md text-[0.6rem] font-semibold border transition-colors"
          :class="typeFilter === tab.value ? 'border-accent/50 bg-accent/10 text-accent' : 'border-surface-border text-text-muted hover:text-text-soft'"
          @click="typeFilter = tab.value"
        >{{ tab.label }}</button>
        <span class="flex-1" />
        <select v-model="sortBy" class="px-1.5 py-0.5 rounded-md border border-surface-border bg-sink text-[0.6rem] text-text-soft outline-none focus:border-accent/50" title="Sort by">
          <option value="date">Newest</option>
          <option value="name">Name</option>
          <option value="duration">Duration</option>
          <option value="size">Size</option>
        </select>
      </div>
      <div class="flex items-center gap-2 text-[0.6rem] text-text-muted">
        <button class="hover:text-text-soft" :class="{ 'text-accent': usageFilter === 'used' }" @click="usageFilter = usageFilter === 'used' ? 'all' : 'used'">Used</button>
        <button class="hover:text-text-soft" :class="{ 'text-accent': usageFilter === 'unused' }" @click="usageFilter = usageFilter === 'unused' ? 'all' : 'unused'">Unused</button>
        <span class="w-px h-3 bg-surface-border" />
        <button class="hover:text-text-soft" :class="{ 'text-accent': groupByType }" @click="groupByType = !groupByType">Group</button>
        <button class="hover:text-text-soft" :class="{ 'text-accent': showArchived }" @click="showArchived = !showArchived">Archived</button>
      </div>
      <div v-if="allTags.length" class="flex items-center gap-1 flex-wrap">
        <button
          v-for="tag in allTags" :key="tag"
          class="px-1.5 py-0.5 rounded-full text-[0.55rem] border transition-colors"
          :class="tagFilter === tag ? 'border-accent/50 bg-accent/10 text-accent' : 'border-surface-border text-text-muted hover:text-text-soft'"
          @click="tagFilter = tagFilter === tag ? null : tag"
        >#{{ tag }}</button>
      </div>
    </div>

    <input ref="replaceInput" type="file" accept="video/*,audio/*,image/*" class="hidden" @change="onReplaceFile" />

    <!-- Body -->
    <div v-if="loading" class="flex-1 flex items-center justify-center">
      <span class="text-xs text-text-muted">Loading assets...</span>
    </div>

    <div v-else-if="assets.length === 0" class="flex-1 flex items-center justify-center">
      <div class="text-center px-6">
        <span class="inline-block w-10 h-10 mb-3 text-text-muted">
          <svg width="40" height="40" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M12 16V4M8 8l4-4 4 4"/><path d="M4 17v2a2 2 0 002 2h12a2 2 0 002-2v-2"/></svg>
        </span>
        <p class="text-sm text-text-muted">No media yet</p>
        <p class="text-xs text-text-muted/60 mt-1">Import video, audio or images to get started.</p>
        <button class="mt-4 inline-flex items-center gap-1.5 px-4 py-2 rounded-lg border border-surface-border hover:border-accent/40 hover:bg-accent/10 text-xs text-text-soft hover:text-accent transition-all" @click="emit('openUpload')">
          <svg width="12" height="12" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 5l-4-4-4 4"/><path d="M8 1v10"/><path d="M2 13v1a1 1 0 001 1h10a1 1 0 001-1v-1"/></svg>
          Import Media
        </button>
      </div>
    </div>

    <div v-else-if="filtered.length === 0" class="flex-1 flex items-center justify-center">
      <p class="text-xs text-text-muted">No assets match your filters.</p>
    </div>

    <div v-else class="flex-1 overflow-y-auto">
      <div v-for="group in groups" :key="group.kind">
        <p v-if="group.label" class="sticky top-0 z-[1] px-3 py-1 bg-surface-2 text-[0.55rem] font-bold uppercase tracking-wider text-text-muted border-b border-surface-border">{{ group.label }} · {{ group.items.length }}</p>
        <div :class="viewMode === 'grid' ? 'grid grid-cols-2 gap-2 p-2' : 'divide-y divide-surface-border'">
          <template v-for="asset in group.items" :key="asset.assetId">
            <!-- inline rename -->
            <div v-if="renamingId === asset.assetId" class="px-3 py-2">
              <input
                ref="renameInput"
                v-model="renameValue"
                class="w-full px-2 py-1 rounded-md border border-accent/50 bg-sink text-xs text-text-strong outline-none"
                @keydown.enter="commitRename(asset)"
                @keydown.esc="renamingId = null"
                @blur="commitRename(asset)"
              />
            </div>
            <AssetTile
              v-else
              :asset="asset"
              :view-mode="viewMode"
              :usage-count="usageCount(asset.assetId)"
              @add="emit('addAsset', $event)"
              @load-subtitle="emit('loadSubtitleVtt', $event)"
              @download="download"
              @contextmenu="openContextMenu"
            />
          </template>
        </div>
      </div>
    </div>

    <!-- Transitions palette -->
    <div class="border-t border-surface-border">
      <button class="w-full flex items-center justify-between px-3 py-2 text-[0.6rem] font-bold tracking-wider uppercase text-text-muted hover:text-text-soft transition-colors" @click="transitionsOpen = !transitionsOpen">
        <span>Transitions</span>
        <span class="text-[0.5rem]" :class="transitionsOpen ? 'rotate-90' : ''">▸</span>
      </button>
      <div v-if="transitionsOpen" class="px-3 pb-3 grid grid-cols-2 gap-1.5">
        <div
          v-for="t in TRANSITION_TYPES" :key="t.value"
          draggable="true"
          class="flex items-center gap-1.5 px-2 py-1.5 rounded-md border border-surface-border bg-raise cursor-grab active:cursor-grabbing hover:bg-accent/[0.08] hover:border-accent/30 hover:text-accent transition-all select-none"
          @dragstart="onTransitionDragStart($event, t.value)"
        >
          <span class="text-[0.45rem] font-bold uppercase tracking-wider opacity-60">{{ t.icon }}</span>
          <span class="text-[0.55rem] leading-tight">{{ t.label }}</span>
        </div>
      </div>
    </div>

    <!-- Context menu -->
    <Teleport to="body">
      <div
        v-if="ctxMenu.open && ctxMenu.asset"
        class="fixed z-[200] min-w-[160px] py-1 rounded-lg border border-surface-border bg-surface-overlay shadow-xl text-xs"
        :style="{ left: ctxMenu.x + 'px', top: ctxMenu.y + 'px' }"
        @click.stop
      >
        <button v-if="ctxMenu.asset.status === 'ready' && ctxMenu.asset.contentType !== 'text/vtt'" class="w-full text-left px-3 py-1.5 hover:bg-raise text-text-strong" @click="emit('addAsset', ctxMenu.asset!); closeContextMenu()">Add to timeline</button>
        <button v-if="ctxMenu.asset.contentType === 'text/vtt'" class="w-full text-left px-3 py-1.5 hover:bg-raise text-text-strong" @click="emit('loadSubtitleVtt', ctxMenu.asset!); closeContextMenu()">Load CC track</button>
        <button class="w-full text-left px-3 py-1.5 hover:bg-raise text-text-strong" @click="startRename(ctxMenu.asset!)">Rename</button>
        <button class="w-full text-left px-3 py-1.5 hover:bg-raise text-text-strong" @click="editTags(ctxMenu.asset!)">Tags…</button>
        <button class="w-full text-left px-3 py-1.5 hover:bg-raise text-text-strong" @click="reveal(ctxMenu.asset!)">Reveal in timeline</button>
        <button class="w-full text-left px-3 py-1.5 hover:bg-raise text-text-strong disabled:opacity-50" :disabled="downloadingId === ctxMenu.asset.assetId" @click="download(ctxMenu.asset!)">{{ downloadingId === ctxMenu.asset.assetId ? 'Downloading…' : 'Download' }}</button>
        <button v-if="ctxMenu.asset.contentType !== 'text/vtt'" class="w-full text-left px-3 py-1.5 hover:bg-raise text-text-strong" @click="startReplace(ctxMenu.asset!)">Replace…</button>
        <button v-if="ctxMenu.asset.status === 'failed'" class="w-full text-left px-3 py-1.5 hover:bg-raise text-accent" @click="retryProbe(ctxMenu.asset!)">Retry probe</button>
        <div class="my-1 h-px bg-surface-border" />
        <button class="w-full text-left px-3 py-1.5 hover:bg-raise text-text-soft" @click="archive(ctxMenu.asset!)">Archive</button>
        <button class="w-full text-left px-3 py-1.5 hover:bg-raise text-danger" @click="remove(ctxMenu.asset!)">Delete</button>
      </div>
    </Teleport>

    <MediaCaptureModal :open="captureOpen" :project-id="projectId" @close="captureOpen = false" />
  </div>
</template>
