import { test, type Page, expect } from '@playwright/test'

export const seededUsers = {
  student: { identifier: 'student', password: 'student' },
  admin: { identifier: 'admin', password: 'admin' },
  instructor: { identifier: 'instructor', password: 'instructor' },
} as const

export const authFiles = {
  student: 'e2e/.auth/student.json',
  admin: 'e2e/.auth/admin.json',
  instructor: 'e2e/.auth/instructor.json',
} as const

export async function prepareApp(page: Page) {
  await page.addInitScript(() => {
    window.localStorage.setItem('app_locale', 'en')
  })
}

/** Drop leftover OpenVue toast nodes so UI-mode re-runs / HMR do not stack them. */
export async function dismissToasts(page: Page) {
  await page.evaluate(() => {
    document.querySelectorAll('.p-toast, [data-pc-name="toast"]').forEach((node) => node.remove())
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

export async function fillPasswordField(page: Page, inputId: string, password: string) {
  const input = page.locator(`#${inputId}`)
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
  await dismissToasts(page)
}

export async function registerFreshStudent(page: Page, prefix = 'e2e') {
  const suffix = `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`
  const username = `${prefix}_${suffix}`.slice(0, 32)
  const email = `${username}@example.com`
  const password = 'TestPass1!'

  await page.goto('/register')
  await page.locator('#username').fill(username)
  await page.locator('#email').fill(email)
  await fillPasswordField(page, 'reg-password', password)
  await fillPasswordField(page, 'confirm-password', password)

  const registerResponse = page.waitForResponse(
    (response) =>
      response.url().includes('/api/auth/register') && response.request().method() === 'POST',
  )
  await page.getByTestId('register-submit').click()
  expect((await registerResponse).ok()).toBeTruthy()
  await expect(page.getByTestId('home-welcome')).toBeVisible()
  await dismissToasts(page)
  return { username, email, password }
}


export async function expectLoggedInAs(
  page: Page,
  username: keyof typeof authFiles,
) {
  const authFile = authFiles[username]
  await page.goto('/')
  await expect(page.getByTestId('home-welcome')).toBeVisible()
  await expect(page.getByTestId('home-username')).toContainText(username)
  await dismissToasts(page)
  await page.context().storageState({ path: authFile })
}


export function useSeededAuth(role: keyof typeof authFiles) {
  test.use({ storageState: authFiles[role] })
  test.afterEach(async ({ context }) => {
    await context.storageState({ path: authFiles[role] })
  })
}
