/**
 * Trigger a browser "Save as…" for an in-memory Blob. Assets are auth-protected,
 * so we fetch the bytes via apiClient (Bearer header) and hand the resulting Blob
 * here rather than pointing an <a href> at the API URL directly.
 */
export function saveBlob(blob: Blob, filename: string): void {
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = filename || 'download'
  a.rel = 'noopener'
  document.body.appendChild(a)
  a.click()
  a.remove()
  // Revoke on the next tick so the navigation has started using the URL.
  setTimeout(() => URL.revokeObjectURL(url), 0)
}
