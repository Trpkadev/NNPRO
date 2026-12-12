import { mkdirSync, writeFileSync } from 'node:fs'
import { authFiles, seededUsers } from './helpers/auth'

const apiBase = process.env.VITE_DEV_API_PROXY ?? 'http://localhost:8080'
const appOrigin = process.env.PLAYWRIGHT_BASE_URL ?? 'http://localhost:5173'

function parseRefreshCookie(setCookieHeader: string | null): {
  value: string
  expires: number
  secure: boolean
  httpOnly: boolean
  sameSite: 'Strict' | 'Lax' | 'None'
  path: string
} {
  if (!setCookieHeader) {
    throw new Error('login response missing Set-Cookie')
  }

  const refreshPart = setCookieHeader
    .split(/,(?=\s*[^;=]+=[^;]+)/)
    .map((part) => part.trim())
    .find((part) => part.startsWith('refreshToken='))

  if (!refreshPart) {
    throw new Error(`login response missing refreshToken cookie: ${setCookieHeader}`)
  }

  const segments = refreshPart.split(';').map((part) => part.trim())
  const value = segments[0].slice('refreshToken='.length)
  const attrs = Object.fromEntries(
    segments.slice(1).map((segment) => {
      const eq = segment.indexOf('=')
      if (eq === -1) return [segment.toLowerCase(), 'true']
      return [segment.slice(0, eq).toLowerCase(), segment.slice(eq + 1)]
    }),
  )

  const maxAge = Number(attrs['max-age'] ?? 86400)
  const sameSiteRaw = String(attrs.samesite ?? 'None')
  const sameSite =
    sameSiteRaw.toLowerCase() === 'strict'
      ? 'Strict'
      : sameSiteRaw.toLowerCase() === 'lax'
        ? 'Lax'
        : 'None'

  return {
    value,
    expires: Date.now() / 1000 + maxAge,
    secure: 'secure' in attrs,
    httpOnly: 'httponly' in attrs,
    sameSite,
    path: attrs.path ?? '/api/auth',
  }
}

async function seedRole(role: keyof typeof seededUsers) {
  const user = seededUsers[role]
  const response = await fetch(`${apiBase}/api/auth/login`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      Origin: appOrigin,
    },
    body: JSON.stringify({
      username: user.identifier,
      password: user.password,
    }),
  })

  if (!response.ok) {
    throw new Error(
      `global setup login as ${role} failed: ${response.status} ${await response.text()}`,
    )
  }

  const cookie = parseRefreshCookie(response.headers.get('set-cookie'))
  const storageState = {
    cookies: [
      {
        name: 'refreshToken',
        value: cookie.value,
        domain: 'localhost',
        path: cookie.path,
        expires: cookie.expires,
        httpOnly: cookie.httpOnly,
        secure: cookie.secure,
        sameSite: cookie.sameSite,
      },
    ],
    origins: [
      {
        origin: appOrigin,
        localStorage: [
          { name: 'has_session', value: '1' },
          { name: 'app_locale', value: 'en' },
        ],
      },
    ],
  }

  writeFileSync(authFiles[role], JSON.stringify(storageState, null, 2))
}

export default async function globalSetup() {
  mkdirSync('e2e/.auth', { recursive: true })

  const health = await fetch(`${apiBase}/health`).catch(() => null)
  if (!health?.ok) {
    throw new Error(
      `Backend not reachable at ${apiBase}/health. Start it before running Playwright.`,
    )
  }

  for (const role of Object.keys(seededUsers) as Array<keyof typeof seededUsers>) {
    await seedRole(role)
  }
}
