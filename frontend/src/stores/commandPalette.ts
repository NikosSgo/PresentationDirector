import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import type { PaletteCommand } from '@/types/command-palette'

function fuzzyScore(query: string, text: string): number {
  const q = query.toLowerCase()
  const t = text.toLowerCase()
  let qi = 0
  let score = 0
  let prevMatch = -2
  let ti = 0

  for (ti = 0; ti < t.length && qi < q.length; ti++) {
    if (t[ti] === q[qi]) {
      score += ti === prevMatch + 1 ? 2 : 1
      prevMatch = ti
      qi++
    }
  }

  if (qi < q.length) return 0

  // Bonus for exact prefix match
  if (t.startsWith(q)) score += 5
  // Bonus for word boundary match
  if (ti > 0 && (t[ti - 1] === ' ' || t[ti - 1] === '-' || t[ti - 1] === '.')) score += 3

  return score
}

function tokenize(text: string): string[] {
  return text.toLowerCase().split(/[\s.-]+/).filter(Boolean)
}

export const useCommandPaletteStore = defineStore('commandPalette', () => {
  const isOpen = ref(false)
  const query = ref('')
  const selectedIndex = ref(0)
  const commands = ref<PaletteCommand[]>([])
  const searchMode = ref(false) // true = showing search results, false = showing all groups

  const filteredCommands = computed(() => {
    const q = query.value.trim()
    if (!q) return commands.value

    // Try fuzzy search first
    const scored = commands.value
      .map((cmd) => {
        const titleScore = fuzzyScore(q, cmd.title)
        const descScore = fuzzyScore(q, cmd.description)
        const aliasScores = (cmd.aliases ?? []).map((a) => fuzzyScore(q, a))
        const maxAlias = aliasScores.length ? Math.max(...aliasScores) : 0
        return { cmd, score: Math.max(titleScore * 2, descScore, maxAlias * 1.5) }
      })
      .filter((item) => item.score > 0)
      .sort((a, b) => b.score - a.score)

    if (scored.length > 0) return scored.map((item) => item.cmd)

    // Fallback: token-based matching
    const tokens = tokenize(q)
    return commands.value.filter((cmd) => {
      const haystack = `${cmd.title} ${cmd.description} ${(cmd.aliases ?? []).join(' ')}`.toLowerCase()
      return tokens.every((token) => haystack.includes(token))
    })
  })

  const groupedCommands = computed(() => {
    const groups = new Map<string, PaletteCommand[]>()
    const list = filteredCommands.value

    if (list.length === 0) return []

    // If query is present, don't group — just flat list
    if (query.value.trim()) {
      return [{ group: 'Results', commands: list }]
    }

    // Otherwise group by category
    for (const cmd of list) {
      const group = groups.get(cmd.group) ?? []
      group.push(cmd)
      groups.set(cmd.group, group)
    }

    const order = ['Assistant', 'Media', 'Edit', 'Render', 'Workspace', 'Diagnostics']
    return order
      .filter((g) => groups.has(g))
      .map((g) => ({ group: g, commands: groups.get(g)! }))
  })

  function open() {
    isOpen.value = true
    query.value = ''
    selectedIndex.value = 0
  }

  function close() {
    isOpen.value = false
    query.value = ''
    selectedIndex.value = 0
  }

  function toggle() {
    if (isOpen.value) close()
    else open()
  }

  function registerCommands(cmds: PaletteCommand[]) {
    const existingIds = new Set(commands.value.map(c => c.id))
    const newCmds = cmds.filter(c => !existingIds.has(c.id))
    commands.value.push(...newCmds)
  }

  function removeCommandsByGroup(group: string) {
    commands.value = commands.value.filter(c => c.group !== group)
  }

  function selectNext() {
    const total = filteredCommands.value.length
    if (total === 0) return
    selectedIndex.value = (selectedIndex.value + 1) % total
  }

  function selectPrev() {
    const total = filteredCommands.value.length
    if (total === 0) return
    selectedIndex.value = (selectedIndex.value - 1 + total) % total
  }

  function executeSelected() {
    const cmd = filteredCommands.value[selectedIndex.value]
    if (!cmd) return
    close()
    if (cmd.modal) {
      // Let the component handle modals
      return { modal: cmd.modal }
    }
    cmd.run?.()
    return null
  }

  function executeCommand(id: string) {
    const cmd = commands.value.find((c) => c.id === id)
    if (!cmd) return
    close()
    cmd.run?.()
  }

  return {
    isOpen, query, selectedIndex, commands, filteredCommands, groupedCommands,
    open, close, toggle, registerCommands, removeCommandsByGroup, selectNext, selectPrev,
    executeSelected, executeCommand,
  }
})
