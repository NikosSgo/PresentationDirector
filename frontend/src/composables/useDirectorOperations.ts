import { toValue, type MaybeRefOrGetter } from 'vue'
import { toast } from 'vue-sonner'
import { useEditorStore } from '@/stores/editor'
import { useTimelineStore } from '@/stores/timeline'
import { usePatchStore } from '@/stores/patch'
import { useCreatePatch, useAddPatchOperation } from '@/composables/usePatchData'
import { toError } from '@/utils/toError'
import type { DirectorPatch } from '@/types/director-patch'

/** A single patch operation to apply. Defaults: version 1, no plugin, empty payload. */
export interface OpInput {
  operationType: string
  payload?: Record<string, unknown>
  operationVersion?: number
  pluginKey?: string | null
}

/**
 * Centralizes the patch-operation boilerplate that was duplicated across ~25
 * `handle*` functions in DirectorEditorPage: ensure draft patch → add op(s) →
 * push to undo group → bump timeline epoch → toast → cancel group on error.
 *
 * `apply` runs N ops as one atomic undo group, so ripple/merge/keyframe-update
 * flows (which emit several ops) become a single undoable action.
 *
 * See docs/refactor/04-code-architecture.md.
 */
export function useDirectorOperations(projectId: MaybeRefOrGetter<string>) {
  const editorStore = useEditorStore()
  const timelineStore = useTimelineStore()
  const patchStore = usePatchStore()
  const { mutateAsync: createPatch } = useCreatePatch()
  const addOp = useAddPatchOperation(toValue(projectId))

  async function ensureDraftPatch(pid: string): Promise<DirectorPatch | null> {
    try {
      const list = patchStore.patches
      let patch = list.find((p: DirectorPatch) => p.status === 'draft' && p.projectId === pid)
      if (!patch) patch = (await createPatch(pid)) as unknown as DirectorPatch
      return patch
    } catch (e: unknown) {
      console.error('[directorOp] ensureDraftPatch:', toError(e).message)
      toast.error(toError(e).message || 'Failed to prepare draft patch')
      return null
    }
  }

  function makeOp(op: OpInput) {
    return {
      operationType: op.operationType,
      operationVersion: op.operationVersion ?? 1,
      pluginKey: op.pluginKey ?? null,
      payloadJson: JSON.stringify(op.payload ?? {}),
      outputs: null,
    }
  }

  /** Apply one or more operations as a single undo group. Returns success. */
  async function apply(
    ops: OpInput[],
    opts: { success?: string; error?: string } = {},
  ): Promise<boolean> {
    if (ops.length === 0) return false
    editorStore.startActionGroup()
    try {
      const patch = await ensureDraftPatch(toValue(projectId))
      if (!patch) {
        editorStore.cancelActionGroup()
        return false
      }
      for (const op of ops) {
        const opData = makeOp(op)
        await addOp.mutateAsync({ patchId: patch.patchId, operation: opData })
        editorStore.pushOperationToGroup(opData)
      }
      timelineStore.bumpEpoch()
      editorStore.endActionGroup()
      if (opts.success) toast.success(opts.success)
      return true
    } catch (e: unknown) {
      editorStore.cancelActionGroup()
      const msg = toError(e).message
      console.error('[directorOp] apply:', msg)
      toast.error(opts.error ?? msg ?? 'Operation failed')
      return false
    }
  }

  return { apply, ensureDraftPatch, addOp }
}
