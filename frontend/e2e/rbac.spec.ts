import { test, expect } from '@playwright/test'
import { expectLoggedInAs, prepareApp, useSeededAuth } from './helpers/auth'

useSeededAuth('student')

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
})

test('student cannot open admin zone', async ({ page }) => {
  await expectLoggedInAs(page, 'student')
  await expect(page.getByTestId('nav-admin')).toHaveCount(0)

  await page.goto('/admin')
  await expect(page).toHaveURL(/\/forbidden/)
  await expect(page.getByTestId('forbidden-page')).toBeVisible()
  await expect(page.getByTestId('admin-dashboard')).toHaveCount(0)
})

test('student cannot open instructor zone', async ({ page }) => {
  await expectLoggedInAs(page, 'student')

  await page.goto('/instructor')
  await expect(page).toHaveURL(/\/forbidden/)
  await expect(page.getByTestId('forbidden-page')).toBeVisible()
})
