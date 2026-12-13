import { test, expect } from '@playwright/test'
import { asGuest, loginAs, prepareApp, resetSession, seededUsers, submitLogin } from './helpers/auth'

test.describe('redirects', () => {
  asGuest()

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
    await resetSession(page)
  })

  test('returns to deep link after sign-in', async ({ page }) => {
    await page.goto('/profile')
    await expect(page).toHaveURL(/\/login\?.*redirect=(%2F|\/)profile/)

    await submitLogin(page, seededUsers.student)
    await expect(page).toHaveURL(/\/profile\/?$/)
    await expect(page.getByTestId('profile-page')).toBeVisible()
    await expect(page.getByTestId('profile-page')).toContainText('student')
  })

  test('ignores open-redirect login targets', async ({ page }) => {
    await page.goto('/login?redirect=//evil.example')
    await submitLogin(page, seededUsers.student)
    await expect(page.getByTestId('home-welcome')).toBeVisible()
    await expect(page).toHaveURL(/localhost:5173\/?$/)
    await expect(page).not.toHaveURL(/evil\.example/)
  })
})

test.describe('logout', () => {
  asGuest()

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
    await resetSession(page)
  })

  test('blocks protected routes after sign-out', async ({ page }) => {
    await loginAs(page, seededUsers.student)
    await page.getByTestId('nav-logout').click()
    await expect(page).toHaveURL(/\/login/)

    await page.goto('/profile')
    await expect(page).toHaveURL(/\/login/)
    await expect(page.getByTestId('profile-page')).toHaveCount(0)
  })
})
