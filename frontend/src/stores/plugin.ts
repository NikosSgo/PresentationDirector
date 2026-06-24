import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import { registryService } from '@/services/registryService'
import { useCommandPaletteStore } from '@/stores/commandPalette'
import type { DirectorPlugin, DirectorRegistryOperation } from '@/types/director-plugin'

export const usePluginStore = defineStore('plugin', () => {
  const plugins = ref<DirectorPlugin[]>([])
  const isLoaded = ref(false)
  const isLoading = ref(false)
  const error = ref<string | null>(null)

  const pluginOperations = computed<DirectorRegistryOperation[]>(() => {
    return plugins.value.flatMap(p => p.operations)
  })

  function getPluginByKey(key: string): DirectorPlugin | undefined {
    return plugins.value.find(p => p.pluginKey === key)
  }

  function getOperationsByPlugin(key: string): DirectorRegistryOperation[] {
    return plugins.value.find(p => p.pluginKey === key)?.operations ?? []
  }

  function getPluginForOperation(opType: string): DirectorPlugin | undefined {
    return plugins.value.find(p =>
      p.operations.some(op => op.operationType === opType),
    )
  }

  function registerPluginCommands() {
    const palette = useCommandPaletteStore()
    for (const plugin of plugins.value) {
      for (const op of plugin.operations) {
        palette.registerCommands([{
          id: `plugin.${plugin.pluginKey}.${op.operationType}`,
          title: `${plugin.pluginKey}: ${op.operationType}`,
          description: op.description ?? `Run ${op.operationType} via ${plugin.pluginKey}`,
          group: 'Plugins',
          aliases: [op.operationType],
          modal: `plugin-${op.operationType}`,
        }])
      }
    }
  }

  function removePluginCommands() {
    const palette = useCommandPaletteStore()
    palette.removeCommandsByGroup('Plugins')
  }

  async function fetchPlugins(): Promise<void> {
    if (isLoading.value) return
    isLoading.value = true
    error.value = null
    try {
      plugins.value = await registryService.listPlugins()
      isLoaded.value = true
      registerPluginCommands()
    } catch (e) {
      error.value = e instanceof Error ? e.message : 'Failed to load plugins'
    } finally {
      isLoading.value = false
    }
  }

  async function reloadPlugin(pluginKey: string): Promise<void> {
    try {
      await registryService.reloadPlugin(pluginKey)
      removePluginCommands()
      await fetchPlugins()
    } catch (e) {
      error.value = e instanceof Error ? e.message : `Failed to reload plugin ${pluginKey}`
    }
  }

  async function unregisterPlugin(pluginKey: string): Promise<void> {
    try {
      await registryService.unregisterPlugin(pluginKey)
      removePluginCommands()
      await fetchPlugins()
    } catch (e) {
      error.value = e instanceof Error ? e.message : `Failed to unregister plugin ${pluginKey}`
    }
  }

  return {
    plugins, isLoaded, isLoading, error,
    pluginOperations,
    getPluginByKey, getOperationsByPlugin, getPluginForOperation,
    fetchPlugins, reloadPlugin, unregisterPlugin,
    registerPluginCommands, removePluginCommands,
  }
})
