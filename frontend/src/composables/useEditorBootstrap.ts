import { computed, watchEffect, onMounted, type Ref } from 'vue'
import { useRouter } from 'vue-router'
import { useProjectStore } from '@/stores/project'
import { usePatchStore } from '@/stores/patch'
import { useExecutionStore } from '@/stores/execution'
import { usePluginStore } from '@/stores/plugin'
import { useHotkey } from '@/composables/useHotkey'
import { useProjectsList, useProjectAssets } from '@/composables/useProjectData'
import { usePatchesList } from '@/composables/usePatchData'
import { useExecutionsList } from '@/composables/useExecutionData'
import { useExecutionRealtime } from '@/composables/useExecutionRealtime'
import { injectSignalR } from '@/signalr'
import type { DirectorProject } from '@/types/director-project'

/**
 * Boots the editor for a project: loads server data, mirrors it into the stores
 * (single source of truth for all child components), wires real-time execution
 * updates, and on mount joins the SignalR group, fetches plugins, and guards
 * against a missing project (redirect to the hub).
 *
 * Extracted from DirectorEditorPage to keep the page a thin wiring hub.
 * See docs/refactor/04-code-architecture.md.
 */
export function useEditorBootstrap(projectId: Ref<string>) {
  const router = useRouter()
  const projectStore = useProjectStore()
  const patchStore = usePatchStore()
  const executionStore = useExecutionStore()
  const pluginStore = usePluginStore()
  const hotkey = useHotkey()

  const { data: projectsData, isPending: projectsPending } = useProjectsList()
  const { data: assetsData, refetch: refetchAssets } = useProjectAssets(projectId.value)
  const { data: patchesData, isPending: patchesPending } = usePatchesList(projectId.value)
  const { data: executionsData, isPending: executionsPending, refetch: refetchExecutions } = useExecutionsList(projectId.value)

  // Sync server data into stores — keeps stores as single source of truth for all components.
  watchEffect(() => { if (projectsData.value) projectStore.setProjects(projectsData.value) })
  watchEffect(() => { if (assetsData.value) projectStore.setAssets(assetsData.value) })
  watchEffect(() => { if (patchesData.value) patchStore.setPatches(patchesData.value) })
  watchEffect(() => { if (executionsData.value) executionStore.setExecutions(executionsData.value) })

  const isDataReady = computed(() =>
    !projectsPending.value &&
    !patchesPending.value &&
    !executionsPending.value
  )

  const currentProject = computed(() =>
    projectsData.value?.find((p: DirectorProject) => p.projectId === projectId.value) ?? null
  )

  // Real-time updates via SignalR (app-wide singleton, inject anywhere).
  const signalR = injectSignalR()
  // Wire typed SignalR execution events → store, with activity heartbeat refetch.
  useExecutionRealtime(projectId, refetchExecutions)

  onMounted(async () => {
    signalR.joinProjectExecutions(projectId.value)
    hotkey.setContext('editor')
    // Plugins don't depend on project data — fetch unconditionally so the palette
    // and Plugin Manager are populated even on slow connections.
    pluginStore.fetchPlugins()

    // Guard: redirect if project doesn't exist.
    if (projectsPending.value) return
    if (!projectsData.value?.some((p: DirectorProject) => p.projectId === projectId.value)) {
      router.replace('/director/projects')
      return
    }
    projectStore.selectProject(projectId.value)
  })

  return { assetsData, refetchAssets, isDataReady, currentProject }
}
