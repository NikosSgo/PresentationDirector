import type { DirectorAsset } from '@/types/director-project'

// Minimal content-type → extension map for the formats this editor ingests.
const EXT_BY_CONTENT_TYPE: Record<string, string> = {
  'video/mp4': 'mp4',
  'video/webm': 'webm',
  'video/quicktime': 'mov',
  'video/x-matroska': 'mkv',
  'audio/mpeg': 'mp3',
  'audio/mp4': 'm4a',
  'audio/aac': 'aac',
  'audio/wav': 'wav',
  'audio/x-wav': 'wav',
  'audio/ogg': 'ogg',
  'audio/webm': 'weba',
  'image/jpeg': 'jpg',
  'image/png': 'png',
  'image/gif': 'gif',
  'image/webp': 'webp',
  'image/svg+xml': 'svg',
  'text/vtt': 'vtt',
}

function hasExtension(name: string): boolean {
  const dot = name.lastIndexOf('.')
  return dot > 0 && dot < name.length - 1 && name.length - dot <= 6
}

/**
 * A safe "Save as…" filename for an asset. Prefers the originally uploaded
 * filename; otherwise uses the (possibly renamed) display name, appending an
 * extension inferred from the content type when one is missing.
 */
export function downloadFileName(asset: DirectorAsset): string {
  const base = (asset.originalFileName?.trim() || asset.name?.trim() || 'asset')
  if (hasExtension(base)) return base
  const ext = EXT_BY_CONTENT_TYPE[asset.contentType ?? '']
  return ext ? `${base}.${ext}` : base
}
