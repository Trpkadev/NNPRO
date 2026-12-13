import { test, expect } from '@playwright/test'
import { asGuest, gotoApp, loginAsRole, prepareApp } from './helpers/auth'

test.describe('instructor', () => {
  asGuest()

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
  })

  test('can open the instructor studio', async ({ page }) => {
    await loginAsRole(page, 'instructor')
    await expect(page.getByTestId('nav-instructor')).toBeVisible()
    await expect(page.getByTestId('nav-admin')).toHaveCount(0)
    await expect(page.getByTestId('main-nav-instructor-dashboard')).toBeVisible()

    await gotoApp(page, '/instructor')
    await expect(page).toHaveURL(/\/instructor\/?$/)
    await expect(page.getByTestId('instructor-dashboard')).toBeVisible()
    await expect(page).not.toHaveURL(/\/forbidden/)
  })
})

test.describe('student', () => {
  asGuest()

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
  })

  test('does not see instructor nav', async ({ page }) => {
    await loginAsRole(page, 'student')
    await expect(page.getByTestId('nav-instructor')).toHaveCount(0)
    await expect(page.getByTestId('main-nav-instructor-dashboard')).toHaveCount(0)
  })
})
