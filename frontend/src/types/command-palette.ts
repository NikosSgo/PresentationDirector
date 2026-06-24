export interface PaletteCommand {
  id: string
  title: string
  description: string
  group: string
  aliases?: string[]
  modal?: string
  run?: () => void
}
