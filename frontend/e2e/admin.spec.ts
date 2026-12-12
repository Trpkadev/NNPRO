import { test, expect } from '@playwright/test'
import { expectLoggedInAs, prepareApp, useSeededAuth } from './helpers/auth'

useSeededAuth('admin')

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
})

test('admin can open the admin dashboard', async ({ page }) => {
  await expectLoggedInAs(page, 'admin')

  await expect(page.getByTestId('nav-admin')).toBeVisible()
  await Promise.all([
    page.waitForURL(/\/admin\/?$/),
    page.getByTestId('main-nav-admin-dashboard').click(),
  ])
  await expect(page.getByTestId('admin-dashboard')).toBeVisible()
  await expect(page).not.toHaveURL(/\/forbidden/)
})
