<script setup lang="ts">
/**
 * Record from the user's camera/mic or screen and upload the result as an asset
 * (plan 06 #13). Browser-only via MediaRecorder — no backend changes; the clip
 * goes through the normal upload + probe pipeline.
 */
import { ref, onBeforeUnmount } from 'vue'
import AppModal from '@/components/ui/AppModal.vue'
import AppButton from '@/components/ui/AppButton.vue'
import { toast } from 'vue-sonner'
import { toError } from '@/utils/toError'
import { projectService } from '@/services/projectService'
import { useQueryCache } from '@pinia/colada'

const props = defineProps<{ open: boolean; projectId: string }>()
const emit = defineEmits<{ close: [] }>()

const cache = useQueryCache()
const mode = ref<'camera' | 'screen'>('camera')
const previewRef = ref<HTMLVideoElement | null>(null)
const recording = ref(false)
const uploading = ref(false)
const elapsed = ref(0)

let stream: MediaStream | null = null
let recorder: MediaRecorder | null = null
let chunks: BlobPart[] = []
let timer: ReturnType<typeof setInterval> | null = null

function stopStream() {
  stream?.getTracks().forEach((t) => t.stop())
  stream = null
  if (previewRef.value) previewRef.value.srcObject = null
}

async function startPreview() {
  stopStream()
  try {
    stream = mode.value === 'screen'
      ? await navigator.mediaDevices.getDisplayMedia({ video: true, audio: true })
      : await navigator.mediaDevices.getUserMedia({ video: true, audio: true })
    if (previewRef.value) {
      previewRef.value.srcObject = stream
      previewRef.value.muted = true
      await previewRef.value.play().catch(() => {})
    }
  } catch (e: unknown) {
    toast.error(toError(e).message || 'Could not access device')
  }
}

function pickMimeType(): string {
  const candidates = ['video/webm;codecs=vp9,opus', 'video/webm;codecs=vp8,opus', 'video/webm']
  return candidates.find((t) => MediaRecorder.isTypeSupported(t)) ?? 'video/webm'
}

function startRecording() {
  if (!stream) { void startPreview(); return }
  chunks = []
  recorder = new MediaRecorder(stream, { mimeType: pickMimeType() })
  recorder.ondataavailable = (e) => { if (e.data.size > 0) chunks.push(e.data) }
  recorder.onstop = () => { void uploadRecording() }
  recorder.start()
  recording.value = true
  elapsed.value = 0
  timer = setInterval(() => { elapsed.value++ }, 1000)
}

function stopRecording() {
  recorder?.stop()
  recording.value = false
  if (timer) { clearInterval(timer); timer = null }
}

async function uploadRecording() {
  const blob = new Blob(chunks, { type: 'video/webm' })
  if (blob.size === 0) return
  const name = `${mode.value === 'screen' ? 'Screen' : 'Camera'} recording ${new Date().toLocaleString()}.webm`
  const file = new File([blob], name, { type: 'video/webm' })
  uploading.value = true
  try {
    await projectService.uploadAsset(props.projectId, file)
    await cache.invalidateQueries({ key: ['projects', props.projectId, 'assets'] })
    toast.success('Recording added to media')
    close()
  } catch (e: unknown) {
    toast.error(toError(e).message || 'Upload failed')
  } finally {
    uploading.value = false
  }
}

function close() {
  stopRecording()
  stopStream()
  emit('close')
}

function setMode(m: 'camera' | 'screen') {
  mode.value = m
  void startPreview()
}

function fmt(s: number): string {
  const m = Math.floor(s / 60)
  return `${m}:${(s % 60).toString().padStart(2, '0')}`
}

onBeforeUnmount(() => { stopRecording(); stopStream() })
</script>

<template>
  <AppModal :open="open" title="Record Media" size="md" :closable="!recording" @close="close">
    <div class="space-y-3">
      <div class="flex gap-1">
        <button
          class="px-3 py-1.5 rounded-lg text-xs font-medium border transition-colors"
          :class="mode === 'camera' ? 'border-accent/50 bg-accent/10 text-accent' : 'border-surface-border text-text-muted hover:text-text-soft'"
          :disabled="recording" @click="setMode('camera')"
        >Camera + Mic</button>
        <button
          class="px-3 py-1.5 rounded-lg text-xs font-medium border transition-colors"
          :class="mode === 'screen' ? 'border-accent/50 bg-accent/10 text-accent' : 'border-surface-border text-text-muted hover:text-text-soft'"
          :disabled="recording" @click="setMode('screen')"
        >Screen</button>
      </div>

      <div class="relative aspect-video w-full rounded-xl bg-black overflow-hidden border border-surface-border">
        <video ref="previewRef" class="w-full h-full object-contain" playsinline />
        <div v-if="!stream" class="absolute inset-0 flex items-center justify-center text-xs text-text-muted">
          Choose a source to start the preview.
        </div>
        <div v-if="recording" class="absolute top-2 left-2 flex items-center gap-1.5 px-2 py-0.5 rounded-full bg-danger/90 text-white text-[0.65rem] font-semibold">
          <span class="w-2 h-2 rounded-full bg-white animate-pulse" /> REC {{ fmt(elapsed) }}
        </div>
      </div>

      <div class="flex items-center justify-end gap-2">
        <AppButton v-if="!stream" variant="secondary" size="sm" @click="startPreview">Enable preview</AppButton>
        <AppButton v-if="stream && !recording" variant="primary" size="sm" :loading="uploading" @click="startRecording">Start recording</AppButton>
        <AppButton v-if="recording" variant="danger" size="sm" @click="stopRecording">Stop & upload</AppButton>
      </div>
    </div>
  </AppModal>
</template>
