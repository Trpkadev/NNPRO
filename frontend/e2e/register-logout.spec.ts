import { test, expect } from '@playwright/test'
import { prepareApp, registerFreshStudent, resetSession } from './helpers/auth'

test.use({ storageState: { cookies: [], origins: [] } })

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

test('registers a new student and can log out', async ({ page }) => {
  const { username } = await registerFreshStudent(page, 'e2e')
  await expect(page.getByTestId('home-username')).toContainText(username)

  const logoutResponse = page.waitForResponse(
    (response) =>
      response.url().includes('/api/auth/logout') && response.request().method() === 'POST',
  )
  await page.getByTestId('nav-logout').click()
  await logoutResponse

  await expect(page).toHaveURL(/\/login/)
  await expect(page.locator('#identifier')).toBeVisible()

  await page.goto('/')
  await expect(page).toHaveURL(/\/login/)
})
