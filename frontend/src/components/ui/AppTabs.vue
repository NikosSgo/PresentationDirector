<script setup lang="ts">
defineProps<{
  tabs: { id: string; label: string }[]
  modelValue: string
}>()

const emit = defineEmits<{
  'update:modelValue': [id: string]
}>()
</script>

<template>
  <div class="inline-flex flex-wrap gap-1 p-0.5 rounded-lg border border-surface-border bg-sink">
    <button
      v-for="tab in tabs"
      :key="tab.id"
      @click="emit('update:modelValue', tab.id)"
      :class="[
        'px-3.5 py-1.5 rounded-md text-sm font-medium transition-all duration-150',
        modelValue === tab.id
          ? 'text-text-strong border border-accent/30 bg-gradient-to-b from-accent/16 to-accent/7 shadow-sm shadow-accent/5'
          : 'text-text-soft hover:text-text-strong border border-transparent hover:bg-raise',
      ]"
    >
      {{ tab.label }}
    </button>
  </div>
</template>
