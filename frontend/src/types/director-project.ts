export interface DirectorAsset {
  assetId: string
  projectId: string
  name: string
  originalFileName: string
  contentType: string
  status: 'uploaded' | 'probing' | 'ready' | 'failed' | 'archived'
  sizeBytes: number
  width: number | null
  height: number | null
  frameRate: number | null
  durationSeconds: number | null
  metadataJson: string | null
  createdAt: string
  updatedAt: string
}

/** Structured view of an asset's MetadataJson (plan 06 #9). All fields optional. */
export interface DirectorAssetMetadata {
  videoCodec?: string
  audioCodec?: string
  bitRate?: number
  audioChannels?: number
  sampleRate?: number
  hasAudio?: boolean
  hasVideo?: boolean
  source?: string
  tags?: string[]
  posterKey?: string
  spriteKey?: string
  spriteFrames?: number
  peaksKey?: string
}

export function parseAssetMetadata(json: string | null | undefined): DirectorAssetMetadata {
  if (!json) return {}
  try {
    const parsed = JSON.parse(json)
    return parsed && typeof parsed === 'object' ? parsed as DirectorAssetMetadata : {}
  } catch {
    return {}
  }
}

export interface DirectorProject {
  projectId: string
  name: string
  description: string | null
  createdByUserId: string | null
  canvasWidth: number
  canvasHeight: number
  frameRate: number
  assets: DirectorAsset[]
  createdAt: string
  updatedAt: string
}
