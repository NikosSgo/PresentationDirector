<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { useProjectStore } from '@/stores/project'
import { useProjectsList, useCreateProject } from '@/composables/useProjectData'
import AppShell from '@/components/layout/AppShell.vue'
import AppCard from '@/components/ui/AppCard.vue'
import AppButton from '@/components/ui/AppButton.vue'
import AppModal from '@/components/ui/AppModal.vue'
import AppInput from '@/components/ui/AppInput.vue'
import AppSpinner from '@/components/ui/AppSpinner.vue'
import AppEmptyState from '@/components/ui/AppEmptyState.vue'
import { toast } from 'vue-sonner'
import { toError } from '@/utils/toError'
import { useAuthStore } from '@/stores/auth'

const router = useRouter()
const store = useProjectStore()
const auth = useAuthStore()

const { data: projects, asyncStatus: projectsStatus, error: projectsError, refresh } = useProjectsList()
const { mutateAsync: createProject, asyncStatus: createStatus } = useCreateProject()

const showCreateModal = ref(false)
const newProjectName = ref('')
const newProjectDescription = ref('')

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

async function handleCreate() {
  if (!newProjectName.value.trim()) return
  try {
    const project = await createProject({
      name: newProjectName.value.trim(),
      description: newProjectDescription.value.trim() || undefined,
      canvasWidth: canvasWidth.value,
      canvasHeight: canvasHeight.value,
      frameRate: canvasFrameRate.value,
    })
    showCreateModal.value = false
    newProjectName.value = ''
    newProjectDescription.value = ''
    store.setCurrentProject(project)
    router.push(`/director/${project.projectId}`)
  } catch (e: unknown) {
    toast.error(toError(e).message || 'Failed to create project')
  }
}

const isLoading = () => projectsStatus.value === 'loading'
</script>

<template>
  <AppShell title="Projects">
    <template #topbar-actions>
      <button class="w-8 h-8 flex items-center justify-center rounded-md border border-surface-border bg-raise text-text-muted hover:text-danger hover:border-danger/30 hover:bg-danger/10 transition-all"
        title="Sign out"
        @click="auth.logout()">
        <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4" />
          <polyline points="16 17 21 12 16 7" />
          <line x1="21" y1="12" x2="9" y2="12" />
        </svg>
      </button>
    </template>
    <div class="h-full overflow-y-auto p-6">
      <div class="max-w-3xl mx-auto">
        <section class="mb-10">
          <p class="text-[0.7rem] font-bold tracking-[0.18em] uppercase text-accent mb-1">Director Engine</p>
          <h1 class="text-2xl font-display text-text-strong mb-2">Projects</h1>
          <p class="text-text-muted text-sm">
            Select a project to open the editor, browse media, build edit patches, and manage renders.
          </p>
        </section>

        <div class="flex items-center justify-between mb-6">
          <div class="flex items-center gap-2">
            <h2 class="text-lg font-display text-text-strong">Project list</h2>
            <button class="w-7 h-7 flex items-center justify-center rounded-md border border-surface-border bg-raise text-text-muted hover:text-text-strong hover:border-accent/30 hover:bg-accent/10 transition-all"
              title="Refresh"
              :disabled="isLoading()"
              @click="refresh()">
              <svg class="w-3.5 h-3.5" :class="isLoading() ? 'animate-spin' : ''" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                <polyline points="23 4 23 10 17 10" />
                <polyline points="1 20 1 14 7 14" />
                <path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15" />
              </svg>
            </button>
          </div>
          <AppButton variant="primary" size="sm" @click="showCreateModal = true">Create project</AppButton>
        </div>

        <p v-if="projectsError" class="text-danger text-sm mb-4">{{ projectsError.message }}</p>

        <div v-if="isLoading()" class="flex items-center justify-center py-12">
          <AppSpinner size="lg" />
        </div>
        <AppEmptyState v-else-if="!projects || projects.length === 0" title="No projects yet" description="Create your first project to start editing.">
          <template #action>
            <AppButton variant="primary" size="sm" @click="showCreateModal = true">Create project</AppButton>
          </template>
        </AppEmptyState>
        <div v-else class="flex flex-col gap-3">
          <router-link
            v-for="project in projects"
            :key="project.projectId"
            :to="`/director/${project.projectId}`"
            class="block"
          >
            <AppCard variant="default" padding="md" class="hover:border-accent/25 hover:bg-accent/5 transition-all duration-150 cursor-pointer">
              <div class="flex items-start justify-between gap-4">
                <div class="min-w-0">
                  <h3 class="text-base font-medium text-text-strong mb-1">{{ project.name }}</h3>
                  <p class="text-sm text-text-muted">{{ project.description || 'No description yet.' }}</p>
                </div>
                <div class="flex items-center gap-3 text-xs text-text-muted shrink-0">
                  <span>{{ project.assets.length }} assets</span>
                  <span>Updated {{ new Date(project.updatedAt).toLocaleDateString() }}</span>
                </div>
              </div>
            </AppCard>
          </router-link>
        </div>
      </div>
    </div>
  </AppShell>

  <AppModal :open="showCreateModal" title="Create project" size="sm" @close="showCreateModal = false">
    <form class="flex flex-col gap-4" @submit.prevent="handleCreate">
      <AppInput v-model="newProjectName" label="Project name" placeholder="My edit" />
      <AppInput v-model="newProjectDescription" label="Description" placeholder="Optional description" />
      <div class="flex flex-col gap-2">
        <label class="text-xs font-medium text-text-strong">Canvas resolution</label>
        <div class="grid grid-cols-3 gap-2">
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
            <div class="text-[0.65rem] opacity-70">{{ preset.resolution }} · {{ preset.fps }}fps</div>
          </button>
        </div>
      </div>
      <div v-if="selectedPreset === 'custom'" class="flex gap-3">
        <AppInput type="number" label="Width" :min="1" :max="7680"
          :model-value="String(canvasWidth)"
          @update:model-value="canvasWidth = Number($event)" class="flex-1" />
        <AppInput type="number" label="Height" :min="1" :max="4320"
          :model-value="String(canvasHeight)"
          @update:model-value="canvasHeight = Number($event)" class="flex-1" />
        <AppInput type="number" label="FPS" :min="1" :max="120"
          :model-value="String(canvasFrameRate)"
          @update:model-value="canvasFrameRate = Number($event)" class="flex-1" />
      </div>
      <button type="submit" aria-hidden="true" class="hidden"></button>
    </form>
    <template #footer>
      <AppButton variant="ghost" @click="showCreateModal = false">Cancel</AppButton>
      <AppButton variant="primary" :loading="createStatus === 'loading'" :disabled="!newProjectName.trim()" @click="handleCreate">
        Create
      </AppButton>
    </template>
  </AppModal>
</template>
