import { test, expect } from '@playwright/test'
import { asGuest, prepareApp, registerFreshStudent, resetSession } from './helpers/auth'

asGuest()

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

test('registers a new student and can log out', async ({ page }) => {
  const { username } = await registerFreshStudent(page, 'e2e')
  await expect(page.getByTestId('home-username')).toContainText(username)

  const logout = page.waitForResponse(
    (res) => res.url().includes('/api/auth/logout') && res.request().method() === 'POST',
  )
  await page.getByTestId('nav-logout').click()
  await logout

  await expect(page).toHaveURL(/\/login/)
  await expect(page.locator('#identifier')).toBeVisible()

  await page.goto('/')
  await expect(page).toHaveURL(/\/login/)
})
