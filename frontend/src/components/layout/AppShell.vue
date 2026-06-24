<script setup lang="ts">
import AppTopbar from './AppTopbar.vue'

defineProps<{
  title: string
  subtitle?: string
}>()
</script>

<template>
  <div
    class="app-canvas h-screen grid overflow-hidden"
    :style="{ gridTemplateRows: 'auto 1fr' }"
  >
    <AppTopbar :title="title" :subtitle="subtitle">
      <template #mode-bar>
        <slot name="mode-bar" />
      </template>
      <template #actions>
        <slot name="topbar-actions" />
      </template>
    </AppTopbar>

    <main class="min-h-0 overflow-hidden">
      <slot />
    </main>
  </div>
</template>
