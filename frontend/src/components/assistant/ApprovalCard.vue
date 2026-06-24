<script setup lang="ts">
import { ref } from 'vue'
import AppButton from '@/components/ui/AppButton.vue'
import AppSpinner from '@/components/ui/AppSpinner.vue'
import { ORCHESTRATOR_URL } from '@/config/orchestrator'
import { toError } from '@/utils/toError'
import { useAuthStore } from '@/stores/auth'

export interface PendingApproval {
  actionId: string
  tool: string
  summary: string
  payload: Record<string, unknown>
}

const props = defineProps<{
  approval: PendingApproval
}>()

const emit = defineEmits<{
  resolved: [actionId: string, decision: string]
}>()

const resolving = ref<'approve' | 'reject' | null>(null)
const comment = ref('')
const showComment = ref(false)

async function resolve(decision: 'approved' | 'rejected') {
  resolving.value = decision === 'approved' ? 'approve' : 'reject'
  try {
    const token = useAuthStore().getAccessToken()
    const headers: Record<string, string> = { 'Content-Type': 'application/json' }
    if (token) headers['Authorization'] = `Bearer ${token}`
    const res = await fetch(`${ORCHESTRATOR_URL}/director/approval`, {
      method: 'POST',
      headers,
      body: JSON.stringify({
        actionId: props.approval.actionId,
        decision,
        comment: comment.value || null,
      }),
    })
    if (!res.ok) throw new Error(`Approval failed: ${res.status}`)
    emit('resolved', props.approval.actionId, decision)
  } catch (e: unknown) {
    console.error(toError(e))
  } finally {
    resolving.value = null
  }
}
</script>

<template>
  <div class="rounded-lg border border-accent/30 bg-accent/5 p-3 space-y-3">
    <!-- Header -->
    <div class="flex items-start gap-2.5">
      <span class="shrink-0 w-7 h-7 flex items-center justify-center rounded-md bg-accent/15 text-accent">
        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round">
          <path d="M12 9v3.75m9-.75a9 9 0 11-18 0 9 9 0 0118 0zm-9 3.75h.008v.008H12v-.008z"/>
        </svg>
      </span>
      <div class="flex-1 min-w-0">
        <p class="m-0 text-xs font-medium text-text-strong">Approval Required</p>
        <p class="m-0 text-xs text-text-muted mt-0.5">{{ approval.summary }}</p>
        <span class="inline-block mt-1 text-[10px] font-mono text-accent bg-accent/10 px-1.5 py-0.5 rounded">
          {{ approval.tool }}
        </span>
      </div>
    </div>

    <!-- Payload (collapsible) -->
    <div v-if="approval.payload && Object.keys(approval.payload).length > 0">
      <button
        class="text-[10px] text-text-muted hover:text-text-strong transition-colors"
        @click="showComment = !showComment"
      >
        {{ showComment ? 'Hide' : 'Show' }} details
      </button>
      <pre v-if="showComment" class="m-0 mt-1 text-[10px] leading-relaxed text-text-soft font-mono bg-sink rounded p-2 overflow-x-auto whitespace-pre-wrap">{{ JSON.stringify(approval.payload, null, 1) }}</pre>
    </div>

    <!-- Comment input -->
    <div>
      <input
        v-model="comment"
        type="text"
        placeholder="Optional comment..."
        class="w-full rounded-md bg-raise border border-surface-border px-2.5 py-1.5 text-xs text-text-strong placeholder:text-text-muted focus-visible:outline-accent/70 outline-none transition-colors"
      />
    </div>

    <!-- Action buttons -->
    <div class="flex gap-2">
      <AppButton
        variant="ghost"
        size="sm"
        class="flex-1"
        :disabled="resolving !== null"
        :loading="resolving === 'reject'"
        @click="resolve('rejected')"
      >
        Reject
      </AppButton>
      <AppButton
        variant="primary"
        size="sm"
        class="flex-1"
        :disabled="resolving !== null"
        :loading="resolving === 'approve'"
        @click="resolve('approved')"
      >
        Approve
      </AppButton>
    </div>
  </div>
</template>
