<script setup lang="ts">
/**
 * Accessible segmented control (single choice). Replaces the hand-rolled
 * edit/ai mode toggle and similar inline toggles.
 *
 * `modelValue` is a plain string; bind a typed ref via explicit
 * `:model-value` + `@update:model-value` with a cast when the values are a
 * string union. Use the `option` scoped slot for icon content.
 */
import { ref } from 'vue'

const props = defineProps<{
  modelValue: string
  options: { value: string; label: string; title?: string }[]
  /** Accessible group name (rendered as aria-label on the radiogroup). */
  label: string
  size?: 'sm' | 'md'
}>()

const emit = defineEmits<{
  'update:modelValue': [value: string]
}>()

const btns = ref<HTMLButtonElement[]>([])

function select(value: string) {
  if (value !== props.modelValue) emit('update:modelValue', value)
}

function onKeydown(e: KeyboardEvent, index: number) {
  const last = props.options.length - 1
  let next = index
  if (e.key === 'ArrowRight' || e.key === 'ArrowDown') next = index === last ? 0 : index + 1
  else if (e.key === 'ArrowLeft' || e.key === 'ArrowUp') next = index === 0 ? last : index - 1
  else return
  e.preventDefault()
  const opt = props.options[next]
  select(opt.value)
  btns.value[next]?.focus()
}
</script>

<template>
  <div
    role="radiogroup"
    :aria-label="label"
    class="inline-flex gap-1 p-0.5 rounded-lg border border-surface-border bg-sink"
  >
    <button
      v-for="(opt, i) in options"
      :key="opt.value"
      ref="btns"
      type="button"
      role="radio"
      :aria-checked="opt.value === modelValue"
      :title="opt.title ?? opt.label"
      :tabindex="opt.value === modelValue ? 0 : -1"
      :class="[
        'inline-flex items-center justify-center gap-1.5 rounded-md font-medium transition-all duration-150',
        'focus-visible:outline-2 focus-visible:outline-accent/70 focus-visible:outline-offset-1',
        opt.value === modelValue
          ? 'text-text-strong bg-accent/10 border border-accent/25'
          : 'text-text-soft hover:text-text-strong border border-transparent hover:bg-raise',
        size === 'sm' ? 'h-7 px-2 text-xs' : 'h-8 px-3 text-sm',
      ]"
      @click="select(opt.value)"
      @keydown="onKeydown($event, i)"
    >
      <slot name="option" :option="opt" :active="opt.value === modelValue">
        {{ opt.label }}
      </slot>
    </button>
  </div>
</template>
