<script setup lang="ts">
import { ref, computed, watch } from 'vue'
import AppModal from '@/components/ui/AppModal.vue'
import AppButton from '@/components/ui/AppButton.vue'
import AppInput from '@/components/ui/AppInput.vue'
import { toast } from 'vue-sonner'
import { toError } from '@/utils/toError'
import { projectService } from '@/services/projectService'
import { useProject } from '@/composables/useProjectData'
import { useQueryCache } from '@pinia/colada'

const props = defineProps<{
  open: boolean
  projectId: string
}>()

const emit = defineEmits<{
  close: []
}>()

const cache = useQueryCache()
const { data: project } = useProject(props.projectId)

const resolutionPresets = [
  { label: '720p', value: '1280x720', resolution: '1280×720', fps: 30, width: 1280, height: 720, frameRate: 30 },
  { label: 'HD', value: '1920x1080', resolution: '1920×1080', fps: 30, width: 1920, height: 1080, frameRate: 30 },
  { label: 'Full HD 60fps', value: '1920x1080_60', resolution: '1920×1080', fps: 60, width: 1920, height: 1080, frameRate: 60 },
  { label: '2K QHD', value: '2560x1440', resolution: '2560×1440', fps: 30, width: 2560, height: 1440, frameRate: 30 },
  { label: '4K UHD', value: '3840x2160', resolution: '3840×2160', fps: 30, width: 3840, height: 2160, frameRate: 30 },
  { label: '4K DCI', value: '4096x2160', resolution: '4096×2160', fps: 24, width: 4096, height: 2160, frameRate: 24 },
  { label: 'Vertical HD', value: '1080x1920', resolution: '1080×1920', fps: 30, width: 1080, height: 1920, frameRate: 30 },
  { label: 'Square', value: '1080x1080', resolution: '1080×1080', fps: 30, width: 1080, height: 1080, frameRate: 30 },
  { label: 'Custom', value: 'custom', resolution: 'Custom', fps: '\u2014', width: 1920, height: 1080, frameRate: 30 },
]

const selectedPreset = ref('1920x1080')
const canvasWidth = ref(1920)
const canvasHeight = ref(1080)
const canvasFrameRate = ref(30)
const isSaving = ref(false)

// Initialize from current project values when modal opens
watch(() => props.open, (open) => {
  const p = project.value
  if (!open || !p) return
  canvasWidth.value = p.canvasWidth
  canvasHeight.value = p.canvasHeight
  canvasFrameRate.value = p.frameRate

  // Try to match current resolution to a preset
  const match = resolutionPresets.find(
    item => item.width === p.canvasWidth && item.height === p.canvasHeight && item.frameRate === p.frameRate && item.value !== 'custom'
  )
  selectedPreset.value = match?.value ?? 'custom'
})

function selectPreset(value: string) {
  selectedPreset.value = value
  if (value === 'custom') return
  const preset = resolutionPresets.find(p => p.value === value)
  if (preset) {
    canvasWidth.value = preset.width
    canvasHeight.value = preset.height
    canvasFrameRate.value = preset.frameRate
  }
}

async function handleSave() {
  if (!project.value) return
  isSaving.value = true
  try {
    await projectService.updateCanvas(
      props.projectId,
      canvasWidth.value,
      canvasHeight.value,
      canvasFrameRate.value,
    )
    await cache.invalidateQueries({ key: ['projects'] })
    await cache.invalidateQueries({ key: ['projects', props.projectId] })
    toast.success('Canvas settings updated')
    emit('close')
  } catch (e: unknown) {
    toast.error(toError(e).message || 'Failed to update canvas settings')
  } finally {
    isSaving.value = false
  }
}
</script>

<template>
  <AppModal :open="open" title="Canvas Settings" size="sm" :closable="true" @close="emit('close')">
    <div class="space-y-4">
      <p class="m-0 text-xs text-text-muted">
        Change the canvas resolution and frame rate for this project.
      </p>

      <!-- Resolution presets -->
      <div class="grid grid-cols-2 gap-2">
        <button
          v-for="preset in resolutionPresets"
          :key="preset.value"
          type="button"
          class="px-3 py-2 rounded-md text-xs text-left border transition-all"
          :class="selectedPreset === preset.value
            ? 'border-accent bg-accent/10 text-accent'
            : 'border-surface-border bg-raise text-text-muted hover:border-accent/30 hover:text-text-strong'"
          @click="selectPreset(preset.value)"
        >
          <div class="font-medium">{{ preset.label }}</div>
          <div class="text-[0.65rem] opacity-70">{{ preset.resolution }} &middot; {{ preset.fps }}fps</div>
        </button>
      </div>

      <!-- Custom resolution inputs -->
      <div v-if="selectedPreset === 'custom'" class="flex gap-3">
        <AppInput
          type="number"
          label="Width"
          :model-value="String(canvasWidth)"
          @update:model-value="canvasWidth = Number($event)"
          class="flex-1"
        />
        <AppInput
          type="number"
          label="Height"
          :model-value="String(canvasHeight)"
          @update:model-value="canvasHeight = Number($event)"
          class="flex-1"
        />
        <AppInput
          type="number"
          label="FPS"
          :model-value="String(canvasFrameRate)"
          @update:model-value="canvasFrameRate = Number($event)"
          class="flex-1"
        />
      </div>
    </div>

    <template #footer>
      <AppButton variant="ghost" size="sm" @click="emit('close')">Cancel</AppButton>
      <AppButton variant="primary" size="sm" :loading="isSaving" @click="handleSave">
        Save
      </AppButton>
    </template>
  </AppModal>
</template>
