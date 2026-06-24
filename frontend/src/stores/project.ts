import { defineStore } from 'pinia'
import { ref } from 'vue'
import type { DirectorProject, DirectorAsset } from '@/types/director-project'

export const useProjectStore = defineStore('project', () => {
  const currentProject = ref<DirectorProject | null>(null)
  const currentAsset = ref<DirectorAsset | null>(null)
  const currentProjectId = ref<string | null>(null)

  const projects = ref<DirectorProject[]>([])
  const assets = ref<DirectorAsset[]>([])

  const isLoaded = ref(false)

  function selectProject(projectId: string) {
    currentProjectId.value = projectId
    currentAsset.value = null
  }

  function selectAsset(asset: DirectorAsset | null) {
    currentAsset.value = asset
  }

  function setCurrentProject(project: DirectorProject) {
    currentProject.value = project
    currentProjectId.value = project.projectId
  }

  function setProjects(list: DirectorProject[]) {
    projects.value = list
    if (list.length > 0) isLoaded.value = true
  }

  function setAssets(list: DirectorAsset[]) {
    assets.value = list
  }

  return {
    currentProject, currentAsset, currentProjectId,
    projects, assets, isLoaded,
    selectProject, selectAsset, setCurrentProject,
    setProjects, setAssets,
  }
})
