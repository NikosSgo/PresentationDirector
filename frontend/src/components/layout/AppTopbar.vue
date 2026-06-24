<script setup lang="ts">
defineProps<{
  title: string
  subtitle?: string
}>()

const emit = defineEmits<{
  command: []
}>()
</script>

<template>
  <header
    class="topbar-surface relative z-20 grid items-center gap-4 px-5 py-2.5 border-b border-surface-border"
    :style="{ gridTemplateColumns: 'minmax(0, auto) 1fr auto' }"
  >
    <div class="flex items-center gap-3 min-w-0">
      <p class="m-0 text-[0.7rem] font-bold tracking-[0.18em] uppercase text-accent">Director</p>
      <h1 class="m-0 font-display text-[clamp(1.08rem,1.4vw,1.35rem)] tracking-[0.08em] uppercase truncate">
        {{ title }}
      </h1>
      <span v-if="subtitle" class="hidden sm:inline text-text-muted text-sm">· {{ subtitle }}</span>
    </div>

    <div class="justify-self-center">
      <slot name="mode-bar" />
    </div>

    <nav class="flex items-center gap-2.5 justify-end">
      <slot name="actions" />
    </nav>
  </header>
</template>
