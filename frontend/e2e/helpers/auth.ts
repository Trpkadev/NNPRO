import { type Page, expect } from '@playwright/test'

export const seededUsers = {
  student: { identifier: 'student', password: 'student' },
  admin: { identifier: 'admin', password: 'admin' },
  instructor: { identifier: 'instructor', password: 'instructor' },
} as const

export async function prepareApp(page: Page) {
  await page.addInitScript(() => {
    window.localStorage.setItem('app_locale', 'en')
  })
}

export async function resetSession(page: Page) {
  await page.goto('/login')
  await page.evaluate(() => {
    window.localStorage.removeItem('has_session')
  })
}

async function fillPassword(page: Page, password: string) {
  const passwordInput = page.locator('#password')
  await passwordInput.click()
  await passwordInput.fill('')
  await passwordInput.pressSequentially(password, { delay: 15 })
  await expect(passwordInput).toHaveValue(password)
}

export async function submitLogin(
  page: Page,
  user: { identifier: string; password: string },
) {
  const identifier = page.locator('#identifier')
  await expect(identifier).toBeVisible()
  await identifier.fill(user.identifier)
  await expect(identifier).toHaveValue(user.identifier)
  await fillPassword(page, user.password)

  const loginResponse = page.waitForResponse(
    (response) =>
      response.url().includes('/api/auth/login') && response.request().method() === 'POST',
  )
  await page.getByTestId('login-submit').click()
  const response = await loginResponse
  expect(response.ok(), `login failed with status ${response.status()}`).toBeTruthy()
}

export async function loginAs(
  page: Page,
  user: { identifier: string; password: string },
) {
  await page.goto('/login')
  await submitLogin(page, user)
  await expect(page.getByTestId('home-welcome')).toBeVisible()
}
