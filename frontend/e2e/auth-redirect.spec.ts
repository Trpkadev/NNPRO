import { test, expect } from '@playwright/test'
import {
  loginAs,
  prepareApp,
  resetSession,
  seededUsers,
  submitLogin,
} from './helpers/auth'

test.describe('guest redirects', () => {
  test.use({ storageState: { cookies: [], origins: [] } })

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
    await resetSession(page)
  })

  test('deep link redirects to login and returns after sign-in', async ({ page }) => {
    await page.goto('/profile')
    await expect(page).toHaveURL(/\/login\?.*redirect=(%2F|\/)profile/)

    await submitLogin(page, seededUsers.student)
    await expect(page).toHaveURL(/\/profile\/?$/)
    await expect(page.getByTestId('profile-page')).toBeVisible()
    await expect(page.getByTestId('profile-page')).toContainText('student')
  })

  test('rejects open-redirect style login redirect targets', async ({ page }) => {
    await page.goto('/login?redirect=//evil.example')
    await submitLogin(page, seededUsers.student)
    await expect(page.getByTestId('home-welcome')).toBeVisible()
    await expect(page).toHaveURL(/localhost:5173\/?$/)
    await expect(page).not.toHaveURL(/evil\.example/)
  })
})

// Must not reuse shared student storageState — logout revokes that refresh token server-side.
test.describe('logout', () => {
  test.use({ storageState: { cookies: [], origins: [] } })

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
    await resetSession(page)
  })

  test('protected routes stay blocked after logout', async ({ page }) => {
    await loginAs(page, seededUsers.student)
    await page.getByTestId('nav-logout').click()
    await expect(page).toHaveURL(/\/login/)

    await page.goto('/profile')
    await expect(page).toHaveURL(/\/login/)
    await expect(page.getByTestId('profile-page')).toHaveCount(0)
  })
})
