import { test, type Page, expect } from '@playwright/test'

export const seededUsers = {
  student: { identifier: 'student', password: 'student' },
  admin: { identifier: 'admin', password: 'admin' },
  instructor: { identifier: 'instructor', password: 'instructor' },
} as const

export type SeededRole = keyof typeof seededUsers

export const emptyStorage = { cookies: [], origins: [] }

export async function prepareApp(page: Page) {
  await page.addInitScript(() => {
    window.localStorage.setItem('app_locale', 'en')
  })
}

export async function dismissToasts(page: Page) {
  await page.evaluate(() => {
    document.querySelectorAll('.p-toast, [data-pc-name="toast"]').forEach((node) => node.remove())
  })
}

export async function gotoApp(page: Page, path: string) {
  const root = page.locator('#app > *').first()
  let lastError: unknown

  for (let attempt = 0; attempt < 3; attempt++) {
    try {
      await page.goto(path, { waitUntil: 'load', timeout: 30_000 })
      await root.waitFor({ state: 'visible', timeout: 15_000 })
      return
    } catch (error) {
      lastError = error
    }
  }

  throw lastError
}

export async function resetSession(page: Page) {
  await gotoApp(page, '/login')
  await page.evaluate(() => localStorage.removeItem('has_session'))
}

async function typePassword(page: Page, selector: string, password: string) {
  const input = page.locator(selector)
  await input.click()
  await input.fill('')
  await input.pressSequentially(password, { delay: 15 })
  await expect(input).toHaveValue(password)
}

export async function submitLogin(
  page: Page,
  user: { identifier: string; password: string },
) {
  const identifier = page.locator('#identifier')
  await expect(identifier).toBeVisible()
  await identifier.fill(user.identifier)
  await typePassword(page, '#password', user.password)

  const login = page.waitForResponse(
    (res) => res.url().includes('/api/auth/login') && res.request().method() === 'POST',
  )
  await page.getByTestId('login-submit').click()
  const response = await login
  expect(response.ok(), `login failed (${response.status()})`).toBeTruthy()
}

async function landOnHome(page: Page) {
  try {
    await expect(page.getByTestId('home-welcome')).toBeVisible({ timeout: 8_000 })
  } catch {
    await gotoApp(page, '/')
    await expect(page.getByTestId('home-welcome')).toBeVisible()
  }
  await dismissToasts(page)
}

export async function loginAs(
  page: Page,
  user: { identifier: string; password: string },
) {
  await gotoApp(page, '/login')
  await submitLogin(page, user)
  await landOnHome(page)
}

export async function loginAsRole(page: Page, role: SeededRole) {
  await loginAs(page, seededUsers[role])
  await expect(page.getByTestId('home-username')).toContainText(role)
}

export async function registerFreshStudent(page: Page, prefix = 'e2e') {
  const suffix = `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`
  const username = `${prefix}_${suffix}`.slice(0, 32)
  const email = `${username}@example.com`
  const password = 'TestPass1!'

  await gotoApp(page, '/register')
  await page.locator('#username').fill(username)
  await page.locator('#email').fill(email)
  await typePassword(page, '#reg-password', password)
  await typePassword(page, '#confirm-password', password)

  const register = page.waitForResponse(
    (res) => res.url().includes('/api/auth/register') && res.request().method() === 'POST',
  )
  await page.getByTestId('register-submit').click()
  expect((await register).ok()).toBeTruthy()
  await landOnHome(page)

  return { username, email, password }
}

export function asGuest() {
  test.use({ storageState: emptyStorage })
}

export function testIdSuffix(testId: string | null, prefix: string) {
  expect(testId).toMatch(new RegExp(`^${prefix}\\d+$`))
  return testId!.slice(prefix.length)
}

export async function catalogCourseId(page: Page, title: string) {
  const card = page.locator('[data-testid^="catalog-course-card-"]').filter({ hasText: title })
  await expect(card).toBeVisible()
  return testIdSuffix(await card.getAttribute('data-testid'), 'catalog-course-card-')
}
