<script setup lang="ts">
import { ref, onErrorCaptured } from 'vue'

withDefaults(defineProps<{
  fallbackTitle?: string
  fallbackMessage?: string
}>(), {
  fallbackTitle: 'Something went wrong',
  fallbackMessage: 'An unexpected error occurred. Try refreshing the page.',
})

const emit = defineEmits<{
  error: [err: Error, instance: unknown, info: string]
}>()

const hasError = ref(false)
const lastError = ref<Error | null>(null)

onErrorCaptured((err: Error, instance: unknown, info: string) => {
  hasError.value = true
  lastError.value = err
  emit('error', err, instance, info)
  return false
})

function reset() {
  hasError.value = false
  lastError.value = null
}
</script>

<template>
  <div v-if="hasError" class="flex flex-col items-center justify-center py-16 px-6">
    <span class="w-14 h-14 text-danger/40 mb-5">
      <svg width="56" height="56" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.2">
        <circle cx="12" cy="12" r="10" />
        <path stroke-linecap="round" d="M12 9v4m0 4h.01" />
      </svg>
    </span>
    <p class="text-text-strong text-base font-medium mb-1">{{ fallbackTitle }}</p>
    <p class="text-text-muted text-sm mb-4 max-w-sm text-center">{{ fallbackMessage }}</p>
    <p v-if="lastError" class="text-danger/60 text-xs font-mono mb-4 max-w-md truncate">{{ lastError.message }}</p>
    <button
      class="px-4 py-2 rounded-lg border border-surface-border bg-raise text-text-soft text-sm hover:bg-raise-strong transition-colors"
      @click="reset"
    >
      Try again
    </button>
  </div>
  <slot v-else />
</template>