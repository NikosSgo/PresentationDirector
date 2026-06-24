import { defineStore } from 'pinia'
import { useStorage } from '@vueuse/core'

/** Which content the right dock shows. */
export type RightDockTab = 'inspector' | 'copilot'

/**
 * Editor workspace layout: dock visibility and the active right-dock tab.
 * Panel *sizes* are persisted separately by reka-ui Splitter via autoSaveId;
 * this store only owns collapse state and tab selection (persisted to localStorage).
 *
 * See docs/refactor/02-editor-ia.md.
 */
export const useWorkspaceStore = defineStore('workspace', () => {
  const leftCollapsed = useStorage('director-ws-left-collapsed', false)
  const rightCollapsed = useStorage('director-ws-right-collapsed', false)
  const bottomCollapsed = useStorage('director-ws-bottom-collapsed', false)
  const rightTab = useStorage<RightDockTab>('director-ws-right-tab', 'inspector')

  function toggleLeft() { leftCollapsed.value = !leftCollapsed.value }
  function toggleRight() { rightCollapsed.value = !rightCollapsed.value }
  function toggleBottom() { bottomCollapsed.value = !bottomCollapsed.value }

  /** Select a right-dock tab; auto-expands the dock if it was collapsed. */
  function showRight(tab: RightDockTab) {
    rightTab.value = tab
    rightCollapsed.value = false
  }

  return {
    leftCollapsed,
    rightCollapsed,
    bottomCollapsed,
    rightTab,
    toggleLeft,
    toggleRight,
    toggleBottom,
    showRight,
  }
})
