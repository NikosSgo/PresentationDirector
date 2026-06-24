<script setup lang="ts">
import { DialogRoot, DialogPortal, DialogOverlay, DialogContent, DialogTitle, DialogClose } from 'reka-ui'

withDefaults(defineProps<{
  open: boolean
  title?: string
  size?: 'sm' | 'md' | 'lg' | 'xl'
  closable?: boolean
}>(), {
  title: '',
  size: 'md',
  closable: true,
})

const emit = defineEmits<{
  close: []
}>()
</script>

<template>
  <DialogRoot :open="open" @update:open="(val: boolean) => { if (!val) emit('close') }">
    <DialogPortal>
      <Transition name="modal">
        <DialogOverlay
          v-if="open"
          class="fixed inset-0 z-50 bg-black/60 backdrop-blur-sm"
        />
      </Transition>

      <Transition name="modal-content">
        <DialogContent
          v-if="open"
          :class="[
            'fixed left-1/2 top-1/2 z-50 -translate-x-1/2 -translate-y-1/2 flex flex-col max-h-[85vh] rounded-xl border border-surface-border shadow-lg',
            'bg-surface-overlay',
            size === 'sm' && 'w-full max-w-sm',
            size === 'md' && 'w-full max-w-lg',
            size === 'lg' && 'w-full max-w-2xl',
            size === 'xl' && 'w-full max-w-4xl',
          ]"
        >
          <div v-if="title || closable" class="flex items-center justify-between px-5 py-4 border-b border-surface-border">
            <DialogTitle class="m-0 text-base font-semibold text-text-strong font-display">
              {{ title }}
            </DialogTitle>
            <DialogClose
              v-if="closable"
              class="flex items-center justify-center w-8 h-8 rounded-lg text-text-muted hover:text-text-strong hover:bg-raise transition-colors"
            >
              <span class="w-4 h-4 flex items-center justify-center">
                <svg width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M4 4l8 8M12 4l-8 8" />
                </svg>
              </span>
            </DialogClose>
          </div>

          <div class="flex-1 min-h-0 overflow-y-auto p-5">
            <slot />
          </div>

          <div v-if="$slots.footer" class="flex items-center justify-end gap-3 px-5 py-4 border-t border-surface-border">
            <slot name="footer" />
          </div>
        </DialogContent>
      </Transition>
    </DialogPortal>
  </DialogRoot>
</template>

<style scoped>
.modal-enter-active,
.modal-leave-active {
  transition: opacity 0.15s ease;
}
.modal-enter-from,
.modal-leave-to {
  opacity: 0;
}

.modal-content-enter-active,
.modal-content-leave-active {
  transition: opacity 0.15s ease, transform 0.15s ease;
}
.modal-content-enter-from {
  opacity: 0;
  transform: translate(-50%, -50%) scale(0.95);
}
.modal-content-leave-to {
  opacity: 0;
  transform: translate(-50%, -50%) scale(0.95);
}
</style>
