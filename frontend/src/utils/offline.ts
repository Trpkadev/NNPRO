import axios from 'axios'

export const PWA_API_CACHE_NAMES = ['api-content-cache', 'api-files-cache'] as const
export const OFFLINE_CHUNK_ERROR_EVENT = 'pwa:offline-chunk-error'

const CHUNK_RELOAD_STORAGE_KEY = 'pwa_chunk_reload_at'
const CHUNK_RELOAD_COOLDOWN_MS = 15_000

const CHUNK_ERROR_PATTERNS = [
  /failed to fetch dynamically imported module/i,
  /importing a module script failed/i,
  /error loading dynamically imported module/i,
  /unable to preload css/i,
  /loading chunk [\d\w-]+ failed/i,
  /chunkloaderror/i,
]

export function isBrowserOffline(): boolean {
  return typeof navigator !== 'undefined' && navigator.onLine === false
}

/**
 * Rozpozná síťovou chybu způsobenou výpadkem připojení (bez HTTP odpovědi ze serveru).
 */
export function isOfflineNetworkError(error: unknown): boolean {
  if (isBrowserOffline()) {
    if (axios.isAxiosError(error)) {
      return !error.response
    }
    return true
  }

  if (axios.isAxiosError(error)) {
    return !error.response && (error.code === 'ERR_NETWORK' || error.message === 'Network Error')
  }

  return false
}

/**
 * Rozpozná selhání dynamického importu JS/CSS chunku (např. offline nebo po nasazení nové verze).
 */
export function isChunkLoadError(error: unknown): boolean {
  const message =
    error instanceof Error
      ? `${error.name}: ${error.message}`
      : typeof error === 'string'
        ? error
        : ''

  return CHUNK_ERROR_PATTERNS.some((pattern) => pattern.test(message))
}

/**
 * Ošetří chybu při načítání dynamického modulu:
 * - v offline režimu upozorní uživatele vlastní událostí (bez prázdného zamrznutí navigace),
 * - v online režimu (zastaralé hashe po novém buildu) provede jedno chráněné obnovení stránky.
 */
export function handleChunkLoadError(error: unknown): boolean {
  if (!isChunkLoadError(error)) {
    return false
  }

  if (isBrowserOffline()) {
    if (typeof window !== 'undefined') {
      window.dispatchEvent(new CustomEvent(OFFLINE_CHUNK_ERROR_EVENT))
    }
    return true
  }

  if (typeof window !== 'undefined' && typeof sessionStorage !== 'undefined') {
    const lastReloadRaw = sessionStorage.getItem(CHUNK_RELOAD_STORAGE_KEY)
    const lastReload = lastReloadRaw ? Number(lastReloadRaw) : 0
    const now = Date.now()

    if (!Number.isFinite(lastReload) || now - lastReload > CHUNK_RELOAD_COOLDOWN_MS) {
      sessionStorage.setItem(CHUNK_RELOAD_STORAGE_KEY, String(now))
      window.location.reload()
    }
  }

  return true
}

/**
 * Smaže runtime API a souborové cache Service Workeru (např. při odhlášení uživatele).
 */
export async function clearPwaApiCaches(): Promise<void> {
  if (typeof caches === 'undefined') return

  await Promise.allSettled(PWA_API_CACHE_NAMES.map((cacheName) => caches.delete(cacheName)))
}
