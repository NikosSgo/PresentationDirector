<script setup lang="ts">
/**
 * DynamicFormRenderer — renders a form from a JSON Schema definition.
 * Supports basic JSON Schema types: string, number, boolean, array, object.
 * Nested objects render as indented sub-groups. Unknown types render as text input.
 * Used by plugin operations that declare input/output schemas.
 */
import { ref, computed, watch } from 'vue'

export interface SchemaProperty {
  type?: string
  title?: string
  description?: string
  default?: unknown
  enum?: string[]
  items?: SchemaProperty
  properties?: Record<string, SchemaProperty>
  required?: string[]
  minimum?: number
  maximum?: number
}

export interface JsonSchema {
  type?: string
  title?: string
  description?: string
  properties?: Record<string, SchemaProperty>
  required?: string[]
  $schema?: string
}

const props = defineProps<{
  schema: JsonSchema | null
  modelValue: Record<string, unknown>
}>()

const emit = defineEmits<{
  'update:modelValue': [value: Record<string, unknown>]
}>()

const formData = ref<Record<string, unknown>>({ ...props.modelValue })

watch(() => props.schema, () => {
  // Reset form data when schema changes, preserving defaults
  const next: Record<string, unknown> = {}
  if (props.schema?.properties) {
    for (const [key, prop] of Object.entries(props.schema.properties)) {
      next[key] = props.modelValue[key] ?? prop.default ?? getDefaultForType(prop.type)
    }
  }
  formData.value = next
  emit('update:modelValue', next)
}, { immediate: true })

watch(formData, (val) => {
  emit('update:modelValue', { ...val })
}, { deep: true })

function getDefaultForType(type?: string): unknown {
  switch (type) {
    case 'string': return ''
    case 'number': case 'integer': return 0
    case 'boolean': return false
    case 'array': return []
    case 'object': return {}
    default: return ''
  }
}

function isRequired(key: string): boolean {
  return props.schema?.required?.includes(key) ?? false
}

const schemaProperties = computed(() => {
  return Object.entries(props.schema?.properties ?? {})
})
</script>

<template>
  <div class="space-y-3">
    <!-- Schema title/description -->
    <div v-if="schema?.title || schema?.description" class="mb-2">
      <h4 v-if="schema?.title" class="text-sm font-medium text-text-strong">{{ schema.title }}</h4>
      <p v-if="schema?.description" class="text-xs text-text-muted mt-0.5">{{ schema.description }}</p>
    </div>

    <!-- No properties -->
    <p v-if="schemaProperties.length === 0" class="text-xs text-text-muted italic">
      No parameters required.
    </p>

    <!-- Render each property -->
    <div v-for="[key, prop] in schemaProperties" :key="key" class="space-y-1">
      <label class="flex items-center gap-1 text-xs font-medium text-text-strong">
        {{ prop.title ?? key }}
        <span v-if="isRequired(key)" class="text-red-400">*</span>
      </label>

      <p v-if="prop.description" class="text-[0.65rem] text-text-muted">{{ prop.description }}</p>

      <!-- String enum → select -->
      <select
        v-if="prop.enum && prop.enum.length > 0"
        v-model="formData[key]"
        class="w-full px-2 py-1.5 text-xs rounded-lg border border-surface-border bg-surface-3 text-text-strong focus:outline-none focus:border-accent/50"
      >
        <option v-for="opt in prop.enum" :key="opt" :value="opt">{{ opt }}</option>
      </select>

      <!-- Boolean → checkbox -->
      <label
        v-else-if="prop.type === 'boolean'"
        class="flex items-center gap-2 cursor-pointer"
      >
        <input
          type="checkbox"
          v-model="formData[key]"
          class="rounded border-surface-border bg-surface-3 text-accent focus:ring-accent/30"
        />
        <span class="text-xs text-text-soft">{{ prop.title ?? key }}</span>
      </label>

      <!-- Number / Integer → number input -->
      <input
        v-else-if="prop.type === 'number' || prop.type === 'integer'"
        type="number"
        v-model.number="formData[key]"
        :min="prop.minimum"
        :max="prop.maximum"
        :placeholder="prop.title ?? key"
        class="w-full px-2 py-1.5 text-xs rounded-lg border border-surface-border bg-surface-3 text-text-strong placeholder-text-muted focus:outline-none focus:border-accent/50"
      />

      <!-- Object → nested sub-form -->
      <div
        v-else-if="prop.type === 'object' && prop.properties"
        class="ml-3 pl-3 border-l border-surface-border space-y-2"
      >
        <DynamicFormRenderer
          :schema="{ properties: prop.properties, required: prop.required }"
          :modelValue="(formData[key] as Record<string, unknown>) ?? {}"
          @update:modelValue="(val: Record<string, unknown>) => { formData[key] = val }"
        />
      </div>

      <!-- Array → simple text input for comma-separated values -->
      <div v-else-if="prop.type === 'array'" class="space-y-1">
        <input
          type="text"
          :value="Array.isArray(formData[key]) ? (formData[key] as unknown[]).join(', ') : ''"
          @input="(e: Event) => {
            const val = (e.target as HTMLInputElement).value
            formData[key] = val ? val.split(',').map(s => s.trim()).filter(Boolean) : []
          }"
          placeholder="Comma-separated values"
          class="w-full px-2 py-1.5 text-xs rounded-lg border border-surface-border bg-surface-3 text-text-strong placeholder-text-muted focus:outline-none focus:border-accent/50"
        />
      </div>

      <!-- Default: string / text input -->
      <input
        v-else
        type="text"
        v-model="formData[key]"
        :placeholder="prop.title ?? key"
        class="w-full px-2 py-1.5 text-xs rounded-lg border border-surface-border bg-surface-3 text-text-strong placeholder-text-muted focus:outline-none focus:border-accent/50"
      />
    </div>
  </div>
</template>
