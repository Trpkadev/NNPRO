import { test, expect } from '@playwright/test'
import { asGuest, gotoApp, loginAsRole, prepareApp } from './helpers/auth'

asGuest()

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
})

test('student cannot open admin zone', async ({ page }) => {
  await loginAsRole(page, 'student')
  await expect(page.getByTestId('nav-admin')).toHaveCount(0)

  await gotoApp(page, '/admin')
  await expect(page).toHaveURL(/\/forbidden/)
  await expect(page.getByTestId('forbidden-page')).toBeVisible()
  await expect(page.getByTestId('admin-dashboard')).toHaveCount(0)
})

test('student cannot open instructor zone', async ({ page }) => {
  await loginAsRole(page, 'student')

  await gotoApp(page, '/instructor')
  await expect(page).toHaveURL(/\/forbidden/)
  await expect(page.getByTestId('forbidden-page')).toBeVisible()
})
