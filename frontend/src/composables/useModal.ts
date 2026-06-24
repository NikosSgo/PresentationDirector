import { ref } from 'vue'

type ModalId = string

const openModals = ref<Set<ModalId>>(new Set())

export function useModal() {
  function open(id: ModalId) {
    openModals.value = new Set([...openModals.value, id])
  }

  function close(id: ModalId) {
    const next = new Set(openModals.value)
    next.delete(id)
    openModals.value = next
  }

  function toggle(id: ModalId) {
    if (openModals.value.has(id)) {
      close(id)
    } else {
      open(id)
    }
  }

  function isOpen(id: ModalId): boolean {
    return openModals.value.has(id)
  }

  function closeAll() {
    openModals.value = new Set()
  }

  return { openModals, open, close, toggle, isOpen, closeAll }
}
