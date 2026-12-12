import { test, expect } from '@playwright/test'
import {
  expectLoggedInAs,
  prepareApp,
  resetSession,
  seededUsers,
  submitLogin,
  useSeededAuth,
} from './helpers/auth'

test.describe('guest', () => {
  test.use({ storageState: { cookies: [], origins: [] } })

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
    await resetSession(page)
  })

  test('redirects unauthenticated users from home to login', async ({ page }) => {
    await page.goto('/')
    await expect(page).toHaveURL(/\/login/)
    await expect(page.locator('#identifier')).toBeVisible()
  })

  test('shows an error for invalid credentials', async ({ page }) => {
    await page.goto('/login')
    await page.locator('#identifier').fill('student')
    const passwordInput = page.locator('#password')
    await passwordInput.click()
    await passwordInput.fill('')
    await passwordInput.pressSequentially('wrong-password', { delay: 15 })
    await page.getByTestId('login-submit').click()
    await expect(page.getByTestId('login-error')).toBeVisible()
    await expect(page).toHaveURL(/\/login/)
  })
})

test.describe('student session', () => {
  useSeededAuth('student')

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
  })

  test('logs in as seeded student and shows home welcome', async ({ page }) => {
    await expectLoggedInAs(page, 'student')
    await expect(page).toHaveURL(/\/$|\/\?/)
  })
})

test.describe('live login', () => {
  test.use({ storageState: { cookies: [], origins: [] } })

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
    await resetSession(page)
  })

  test('can sign in through the login form', async ({ page }) => {
    await page.goto('/login')
    await submitLogin(page, seededUsers.student)
    await expect(page.getByTestId('home-welcome')).toBeVisible()
    await expect(page.getByTestId('home-username')).toContainText('student')
  })
})
