import { test, expect } from '@playwright/test'
import { loginAs, prepareApp, resetSession, seededUsers } from './helpers/auth'

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

test('redirects unauthenticated users from home to login', async ({ page }) => {
  await page.goto('/')
  await expect(page).toHaveURL(/\/login/)
  await expect(page.locator('#identifier')).toBeVisible()
})

test('logs in as seeded student and shows home welcome', async ({ page }) => {
  await loginAs(page, seededUsers.student)
  await expect(page.getByTestId('home-username')).toContainText('student')
  await expect(page).toHaveURL(/\/$|\/\?/)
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
