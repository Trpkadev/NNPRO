import { test, expect } from '@playwright/test'
import { loginAs, prepareApp, resetSession, seededUsers } from './helpers/auth'

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

test('admin can open the admin dashboard', async ({ page }) => {
  await loginAs(page, seededUsers.admin)
  await expect(page.getByTestId('home-username')).toContainText('admin')

  await page.getByTestId('nav-admin').click()
  await expect(page).toHaveURL(/\/admin/)
  await expect(page.getByTestId('admin-dashboard')).toBeVisible()
  await expect(page).not.toHaveURL(/\/forbidden/)
})
