import { computed } from 'vue'
import { useColorMode, usePreferredDark } from '@vueuse/core'

export type ThemeMode = 'light' | 'dark' | 'auto'

/**
 * App theme. Persists choice in localStorage and writes `data-theme` on <html>,
 * which drives the semantic token layer in style.css (see docs/refactor/01-design-system.md).
 *
 * `mode` is the user's choice ('light' | 'dark' | 'auto'); when 'auto' the DOM
 * attribute resolves to the OS preference. An inline script in index.html applies
 * the same logic before mount to avoid a flash of the wrong theme.
 */
export function useTheme() {
  const mode = useColorMode({
    attribute: 'data-theme',
    storageKey: 'director-theme',
    modes: { light: 'light', dark: 'dark' },
  })

  const prefersDark = usePreferredDark()
  const isDark = computed(() =>
    mode.value === 'auto' ? prefersDark.value : mode.value === 'dark',
  )

  function setMode(m: ThemeMode) {
    mode.value = m
  }

  function toggle() {
    mode.value = isDark.value ? 'light' : 'dark'
  }

  return { mode, isDark, setMode, toggle }
}
