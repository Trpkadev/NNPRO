const apiBase = process.env.VITE_DEV_API_PROXY ?? 'http://localhost:8080'
const appOrigin = process.env.PLAYWRIGHT_BASE_URL ?? 'http://localhost:5173'

export default async function globalSetup() {
  const health = await fetch(`${apiBase}/health`).catch(() => null)
  if (!health?.ok) {
    throw new Error(`Backend not reachable at ${apiBase}/health`)
  }

  for (let i = 0; i < 30; i++) {
    try {
      if ((await fetch(appOrigin)).ok) return
    } catch {}
    await new Promise((r) => setTimeout(r, 500))
  }
}
