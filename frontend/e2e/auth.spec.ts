import { test, expect } from '@playwright/test'
import {
  asGuest,
  loginAsRole,
  prepareApp,
  resetSession,
  seededUsers,
  submitLogin,
} from './helpers/auth'

test.describe('guest', () => {
  asGuest()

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
    const password = page.locator('#password')
    await password.click()
    await password.fill('')
    await password.pressSequentially('wrong-password', { delay: 15 })
    await page.getByTestId('login-submit').click()
    await expect(page.getByTestId('login-error')).toBeVisible()
    await expect(page).toHaveURL(/\/login/)
  })
})

test.describe('student', () => {
  asGuest()

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
  })

  test('can sign in and see home welcome', async ({ page }) => {
    await loginAsRole(page, 'student')
    await expect(page).toHaveURL(/\/$|\/\?/)
  })
})

test.describe('login form', () => {
  asGuest()

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
    await resetSession(page)
  })

  test('accepts seeded student credentials', async ({ page }) => {
    await page.goto('/login')
    await submitLogin(page, seededUsers.student)
    await expect(page.getByTestId('home-welcome')).toBeVisible()
    await expect(page.getByTestId('home-username')).toContainText('student')
  })
})
