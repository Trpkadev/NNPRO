import { test, expect } from '@playwright/test'
import { asGuest, gotoApp, loginAsRole, prepareApp } from './helpers/auth'

asGuest()

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
})

test('admin can open the admin dashboard', async ({ page }) => {
  await loginAsRole(page, 'admin')
  await expect(page.getByTestId('nav-admin')).toBeVisible()
  await expect(page.getByTestId('main-nav-admin-dashboard')).toBeVisible()

  await gotoApp(page, '/admin')
  await expect(page).toHaveURL(/\/admin\/?$/)
  await expect(page.getByTestId('admin-dashboard')).toBeVisible()
  await expect(page).not.toHaveURL(/\/forbidden/)
})
