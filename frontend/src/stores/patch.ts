import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import type { DirectorPatch, DirectorPatchOperation } from '@/types/director-patch'

export const usePatchStore = defineStore('patch', () => {
  const selectedPatchId = ref<string | null>(null)

  const patches = ref<DirectorPatch[]>([])

  function setPatches(list: DirectorPatch[]) {
    patches.value = list
  }

  function selectPatch(patchId: string | null) {
    selectedPatchId.value = patchId
  }

  const activeEditPatch = computed<DirectorPatch | null>(() => {
    const list = patches.value
    if (list.length === 0) return null
    const pagePriority: Record<string, number> = { draft: 4, validated: 3, submitted: 2 }
    const sorted = [...list].sort((a, b) => {
      const prio = (pagePriority[b.status] ?? 0) - (pagePriority[a.status] ?? 0)
      return prio !== 0 ? prio : b.updatedAt.localeCompare(a.updatedAt)
    })
    return sorted[0] ?? null
  })

  const draftPatch = computed<DirectorPatch | null>(() =>
    patches.value.find((p) => p.status === 'draft') ?? null,
  )

  const hasDraft = computed(() => patches.value.some((p) => p.status === 'draft'))

  return {
    selectedPatchId, patches,
    activeEditPatch, draftPatch, hasDraft,
    selectPatch, setPatches,
  }
})
