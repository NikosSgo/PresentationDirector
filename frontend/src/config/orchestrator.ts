// In production the orchestrator is reached same-origin under the /orchestrator
// prefix (nginx strips it before proxying to ai-orchestrator), keeping the
// SPA's /director/* routes free. In dev, VITE_AI_ORCHESTRATOR_URL points
// straight at the orchestrator (e.g. http://localhost:8010).
export const ORCHESTRATOR_URL: string =
  import.meta.env.VITE_AI_ORCHESTRATOR_URL ?? '/orchestrator'
