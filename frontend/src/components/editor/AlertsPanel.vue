<script setup lang="ts">
import { ref, computed } from 'vue'
import { useProjectStore } from '@/stores/project'
import type { DirectorAsset } from '@/types/director-project'
import AppBadge from '@/components/ui/AppBadge.vue'
import AppIconButton from '@/components/ui/AppIconButton.vue'

// The "failed asset(s)" notice used to be an always-on banner above the workspace.
// It's now a compact topbar trigger that opens a slide-up drawer (same pattern as
// the executions drawer), so it doesn't steal vertical space from the editor.
const projectStore = useProjectStore()

const drawerOpen = ref(false)

const failedAssets = computed(() =>
  projectStore.assets.filter((a: DirectorAsset) => a.status === 'failed'),
)
</script>

<template>
  <!-- Compact trigger (lives in the topbar) -->
  <div class="relative">
    <AppIconButton
      label="Alerts"
      :variant="failedAssets.length > 0 ? 'danger' : 'ghost'"
      :active="drawerOpen"
      @click="drawerOpen = !drawerOpen"
    >
      <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
        <path d="M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z" />
        <line x1="12" y1="9" x2="12" y2="13" />
        <line x1="12" y1="17" x2="12.01" y2="17" />
      </svg>
    </AppIconButton>
    <span
      v-if="failedAssets.length > 0"
      class="absolute -top-1.5 -right-1.5 min-w-[1rem] h-4 px-1 rounded-full bg-danger text-white text-[0.55rem] font-bold leading-none flex items-center justify-center ring-2 ring-surface-2"
    >
      {{ failedAssets.length }}
    </span>
  </div>

  <!-- Slide-up drawer with the alerts -->
  <Teleport to="body">
    <Transition name="drawer-fade">
      <div
        v-if="drawerOpen"
        class="fixed inset-0 z-50 bg-black/40"
        @click="drawerOpen = false"
      />
    </Transition>
    <Transition name="drawer-slide">
      <div
        v-if="drawerOpen"
        class="fixed inset-x-0 bottom-0 z-50 max-h-[55vh] flex flex-col rounded-t-xl border-t border-x border-surface-border bg-surface-overlay shadow-2xl"
      >
        <!-- Drawer header -->
        <div class="flex items-center justify-between px-4 py-2.5 border-b border-surface-border shrink-0">
          <div class="flex items-center gap-2">
            <span class="text-[0.65rem] font-bold tracking-[0.18em] uppercase text-danger">Alerts</span>
            <span v-if="failedAssets.length > 0" class="text-xs text-danger">{{ failedAssets.length }} failed asset(s)</span>
          </div>
          <AppIconButton label="Close alerts" variant="subtle" size="sm" @click="drawerOpen = false">
            <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
              <line x1="18" y1="6" x2="6" y2="18" />
              <line x1="6" y1="6" x2="18" y2="18" />
            </svg>
          </AppIconButton>
        </div>

        <!-- Drawer body -->
        <div class="min-h-0 overflow-y-auto">
          <div v-if="failedAssets.length === 0" class="flex items-center justify-center py-8">
            <div class="text-center">
              <p class="text-sm text-text-muted">No alerts</p>
              <p class="text-xs text-text-muted mt-1">Failed assets and import problems will show up here.</p>
            </div>
          </div>

          <div v-else class="divide-y divide-surface-border">
            <div
              v-for="asset in failedAssets"
              :key="asset.assetId"
              class="px-4 py-3 flex items-center justify-between gap-3"
            >
              <div class="min-w-0">
                <div class="flex items-center gap-2">
                  <span class="text-xs font-medium text-text-strong truncate">
                    {{ asset.name || asset.originalFileName }}
                  </span>
                  <AppBadge variant="danger" size="sm">failed</AppBadge>
                </div>
                <p class="text-[0.6rem] text-text-muted mt-0.5 truncate">
                  {{ asset.originalFileName }} · {{ asset.contentType }}
                </p>
              </div>
            </div>
          </div>

          <p v-if="failedAssets.length > 0" class="px-4 py-2.5 text-[0.6rem] text-text-muted border-t border-surface-border">
            Review and retry or replace these before the next clean edit pass.
          </p>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<style scoped>
/* Backdrop fade */
.drawer-fade-enter-active,
.drawer-fade-leave-active {
  transition: opacity 0.2s ease;
}
.drawer-fade-enter-from,
.drawer-fade-leave-to {
  opacity: 0;
}

/* Panel slide-up */
.drawer-slide-enter-active,
.drawer-slide-leave-active {
  transition: transform 0.22s cubic-bezier(0.32, 0.72, 0, 1), opacity 0.22s ease;
}
.drawer-slide-enter-from,
.drawer-slide-leave-to {
  transform: translateY(100%);
  opacity: 0.6;
}
</style>
