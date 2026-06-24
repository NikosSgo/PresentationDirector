<template>
  <div class="rounded-xl border border-emerald-500/30 bg-emerald-500/5 p-3 text-sm space-y-2">
    <div class="flex items-start justify-between gap-2">
      <div class="flex items-center gap-1.5 text-emerald-400 font-medium text-xs">
        <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5">
          <path d="M12 20h9M16.5 3.5a2.121 2.121 0 0 1 3 3L7 19l-4 1 1-4L16.5 3.5z"/>
        </svg>
        Edit command
      </div>
      <span class="text-[10px] text-text-muted font-mono">{{ plan.operations.length }} op{{ plan.operations.length !== 1 ? 's' : '' }}</span>
    </div>

    <p class="text-text-strong text-xs leading-relaxed">{{ plan.explanation }}</p>

    <div class="space-y-1">
      <div
        v-for="(op, i) in plan.operations"
        :key="i"
        class="flex items-center gap-2 rounded-lg bg-raise px-2 py-1"
      >
        <span class="font-mono text-[10px] text-emerald-400/80 shrink-0">{{ op.operationType }}</span>
        <span class="text-[10px] text-text-muted truncate">{{ formatPayload(op.payloadJson) }}</span>
      </div>
    </div>

    <div class="flex gap-2 pt-1">
      <button
        class="flex-1 rounded-lg bg-emerald-500/20 hover:bg-emerald-500/30 text-emerald-300 text-xs font-medium py-1.5 transition-colors disabled:opacity-50"
        :disabled="applying"
        @click="apply"
      >
        {{ applying ? 'Applying…' : 'Apply patch' }}
      </button>
      <button
        class="rounded-lg bg-raise hover:bg-raise-strong text-text-muted text-xs px-3 py-1.5 transition-colors"
        @click="$emit('dismiss')"
      >
        Dismiss
      </button>
    </div>
    <p v-if="error" class="text-xs text-red-400">{{ error }}</p>
  </div>
</template>

<script setup lang="ts">
import { ref } from 'vue'
import { assistantService, type EditCommandPlan } from '@/services/assistantService'
import { toast } from 'vue-sonner'

const props = defineProps<{ projectId: string; plan: EditCommandPlan }>()
const emit = defineEmits<{
  applied: [patchId: string]
  dismiss: []
}>()
const applying = ref(false)
const error = ref('')

async function apply() {
  applying.value = true
  error.value = ''
  try {
    await assistantService.applyEditCommand(props.projectId, props.plan.patchId)
    toast.success('Patch applied')
    emit('applied', props.plan.patchId)
  } catch (e) {
    error.value = String(e)
  } finally {
    applying.value = false
  }
}

function formatPayload(json: string): string {
  try {
    const obj = JSON.parse(json)
    return Object.entries(obj)
      .slice(0, 3)
      .map(([k, v]) => `${k}: ${typeof v === 'number' ? (v as number).toFixed(1) : v}`)
      .join(', ')
  } catch {
    return json.slice(0, 60)
  }
}
</script>
