import { onMounted, type Ref } from 'vue'
import type { Router } from 'vue-router'
import { useCommandPaletteStore } from '@/stores/commandPalette'
import { useHotkey } from '@/composables/useHotkey'
import type { useModal } from '@/composables/useModal'
import type { PaletteCommand } from '@/types/command-palette'

/**
 * Registers the editor's command-palette entries and global hotkeys.
 *
 * Extracted from DirectorEditorPage to keep the page a thin wiring hub: this is
 * pure registration with the page's reactive state and action callbacks injected
 * as dependencies. Registration runs unconditionally on mount — it doesn't depend
 * on project data, so the palette is populated even on slow connections.
 * See docs/refactor/04-code-architecture.md.
 */
export function useEditorCommands(deps: {
  pluginPanelOpen: Ref<boolean>
  editorMode: Ref<'edit' | 'ai'>
  modal: ReturnType<typeof useModal>
  router: Router
  onSplit: () => void
  onUndo: () => void
  onRedo: () => void
}) {
  const { pluginPanelOpen, editorMode, modal, router, onSplit, onUndo, onRedo } = deps
  const palette = useCommandPaletteStore()
  const hotkey = useHotkey()

  const commands: PaletteCommand[] = [
    {
      id: 'director.plugins.manager',
      title: 'Plugin Manager',
      description: 'Open the plugin manager to inspect, reload, and manage registered plugins.',
      group: 'Workspace',
      aliases: ['plugins', 'extensions', 'addons', 'plugin manager'],
      run: () => { pluginPanelOpen.value = true },
    },
    {
      id: 'director.media.open',
      title: 'Open media bin',
      description: 'Focus source media, generated assets, thumbnails, filters, and asset recovery.',
      group: 'Media',
      aliases: ['assets', 'files', 'source bin', 'clips', 'show media'],
      run: () => { editorMode.value = 'edit'; modal.open('diagnostics') },
    },
    {
      id: 'director.media.failed',
      title: 'Show failed media',
      description: 'Open Media and filter failed assets that need retry, replacement, or review.',
      group: 'Media',
      aliases: ['failed assets', 'probe failed', 'broken media', 'recovery'],
      run: () => { editorMode.value = 'edit'; modal.open('diagnostics') },
    },
    {
      id: 'director.media.import',
      title: 'Import media',
      description: 'Open the import modal for source video, audio, or image assets.',
      group: 'Media',
      aliases: ['upload', 'load clip', 'add file', 'add media'],
      modal: 'clip-upload',
    },
    {
      id: 'director.edit.open',
      title: 'Open edit controls',
      description: 'Focus the edit panel with draft work, timeline operations, clip inspector, and history.',
      group: 'Edit',
      aliases: ['patch', 'timeline', 'operation history', 'cut controls'],
      run: () => { editorMode.value = 'edit'; modal.open('diagnostics') },
    },
    {
      id: 'director.edit.add-media',
      title: 'Add media to timeline',
      description: 'Guide selection of a Ready source, then place it on the timeline through existing Edit controls.',
      group: 'Edit',
      aliases: ['append clip', 'insert clip', 'add asset to timeline', 'place media'],
      run: () => { editorMode.value = 'edit'; modal.open('diagnostics') },
    },
    {
      id: 'director.edit.trim',
      title: 'Trim selected clip',
      description: 'Open Edit and use the clip inspector to change source in and duration.',
      group: 'Edit',
      aliases: ['cut clip', 'shorten clip', 'source in', 'duration'],
      modal: 'diagnostics',
    },
    {
      id: 'director.render.preview',
      title: 'Render preview',
      description: 'Open the render workflow for the selected edit without bypassing validation.',
      group: 'Render',
      aliases: ['create execution', 'run preview', 'export preview', 'render'],
      modal: 'diagnostics',
    },
    {
      id: 'director.render.retry',
      title: 'Retry render',
      description: 'Open the render workflow and review failed execution recovery actions.',
      group: 'Render',
      aliases: ['retry execution', 'failed render', 'run ready nodes'],
      run: () => { editorMode.value = 'edit'; modal.open('diagnostics') },
    },
    {
      id: 'director.assistant.next-step',
      title: 'Ask assistant for next step',
      description: 'Ask the AI panel for project-aware guidance and approved operation suggestions.',
      group: 'Assistant',
      aliases: ['ai', 'agent', 'workflow coach', 'what next', 'suggest edit', 'ask ai'],
      run: () => { editorMode.value = 'ai' },
    },
    {
      id: 'director.assistant.selected-asset',
      title: 'Ask assistant about selected asset',
      description: 'Ask AI to suggest the best next edit for the selected media asset.',
      group: 'Assistant',
      aliases: ['selected asset', 'asset advice', 'use this media', 'source review'],
      run: () => { editorMode.value = 'ai' },
    },
    {
      id: 'director.assistant.selected-clip',
      title: 'Ask assistant about selected clip',
      description: 'Ask AI to review the selected timeline clip for trim, move, render, or reuse actions.',
      group: 'Assistant',
      aliases: ['selected clip', 'clip advice', 'timeline clip', 'trim suggestion'],
      run: () => { editorMode.value = 'ai' },
    },
    {
      id: 'director.assistant.render-review',
      title: 'Ask assistant to review render',
      description: 'Ask AI to inspect the latest render state and suggest reuse, retry, or recovery.',
      group: 'Assistant',
      aliases: ['render review', 'review result', 'artifact advice', 'reuse generated media'],
      run: () => { editorMode.value = 'ai' },
    },
    {
      id: 'director.workspace.shortcuts',
      title: 'Keyboard shortcuts',
      description: 'Show the keyboard-shortcut quick reference.',
      group: 'Workspace',
      aliases: ['hotkeys', 'keys', 'cheat sheet', 'shortcuts', 'help'],
      run: () => { modal.open('shortcuts') },
    },
    {
      id: 'director.workspace.settings',
      title: 'Open settings',
      description: 'Open editor settings and registered shortcuts.',
      group: 'Workspace',
      aliases: ['preferences', 'shortcuts', 'hotkeys'],
      modal: 'settings',
    },
    {
      id: 'director.project.canvas-settings',
      title: 'Canvas Settings',
      description: 'Change project resolution, frame rate and canvas size.',
      group: 'Workspace',
      aliases: ['resolution', 'canvas', 'project settings', 'video settings', 'frame rate'],
      modal: 'canvas-settings',
    },
    {
      id: 'director.diagnostics.history',
      title: 'Open diagnostics and history',
      description: 'Focus Edit where operation history, execution history, and diagnostics are available.',
      group: 'Diagnostics',
      aliases: ['history', 'execution history', 'operation json', 'debug'],
      run: () => { editorMode.value = 'edit'; modal.open('diagnostics') },
    },
    {
      id: 'director.projects.list',
      title: 'Back to projects',
      description: 'Return to the project hub page.',
      group: 'Workspace',
      aliases: ['projects', 'hub', 'project list', 'home'],
      run: () => router.push('/director/projects'),
    },
  ]

  onMounted(() => {
    palette.registerCommands(commands)

    hotkey.register({
      key: 'p',
      ctrl: true,
      context: 'editor',
      description: 'Open command palette',
      priority: 10,
      handler: () => palette.open(),
    })

    hotkey.register({
      key: '?',
      context: 'editor',
      description: 'Show keyboard shortcuts',
      priority: 5,
      handler: () => modal.open('shortcuts'),
    })

    hotkey.register({
      key: 's',
      ctrl: true,
      context: 'editor',
      description: 'Split selected clip at playhead',
      priority: 5,
      handler: () => onSplit(),
    })

    hotkey.register({
      key: 'z',
      ctrl: true,
      shift: false,
      context: 'editor',
      description: 'Undo last action',
      priority: 10,
      handler: () => onUndo(),
    })

    hotkey.register({
      key: 'z',
      ctrl: true,
      shift: true,
      context: 'editor',
      description: 'Redo last undone action',
      priority: 10,
      handler: () => onRedo(),
    })

    hotkey.register({
      key: 'y',
      ctrl: true,
      context: 'editor',
      description: 'Redo last undone action',
      priority: 10,
      handler: () => onRedo(),
    })
  })
}
