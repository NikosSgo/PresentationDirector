<script setup lang="ts">
withDefaults(defineProps<{
  modelValue: string
  placeholder?: string
  type?: string
  disabled?: boolean
  readonly?: boolean
  error?: string | null
  label?: string
}>(), {
  placeholder: '',
  type: 'text',
  disabled: false,
  readonly: false,
  error: null,
  label: '',
})

const emit = defineEmits<{
  'update:modelValue': [value: string]
}>()

function onInput(e: Event) {
  const target = e.target as HTMLInputElement
  emit('update:modelValue', target.value)
}
</script>

<template>
  <div class="flex flex-col gap-1.5">
    <label v-if="label" class="text-xs font-medium text-text-muted tracking-wide uppercase">{{ label }}</label>
    <input
      :type="type"
      :value="modelValue"
      :placeholder="placeholder"
      :disabled="disabled"
      :readonly="readonly"
      @input="onInput"
      :class="[
        'w-full rounded-lg border bg-raise px-3.5 py-2.5 text-sm text-text-strong placeholder:text-text-muted/50',
        'transition-colors duration-150',
        'focus:outline-none focus:border-accent/40 focus:ring-1 focus:ring-accent/20',
        error ? 'border-danger/40' : 'border-surface-border',
        disabled && 'opacity-40 pointer-events-none',
      ]"
    />
    <p v-if="error" class="m-0 text-xs text-danger">{{ error }}</p>
  </div>
</template>
