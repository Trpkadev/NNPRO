import { test, expect } from '@playwright/test'
import { expectLoggedInAs, prepareApp, useSeededAuth } from './helpers/auth'

test.describe('instructor session', () => {
  useSeededAuth('instructor')

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
  })

  test('instructor can open the instructor studio', async ({ page }) => {
    await expectLoggedInAs(page, 'instructor')
    await expect(page.getByTestId('nav-instructor')).toBeVisible()
    await expect(page.getByTestId('nav-admin')).toHaveCount(0)

    await Promise.all([
      page.waitForURL(/\/instructor\/?$/),
      page.getByTestId('main-nav-instructor-dashboard').click(),
    ])
    await expect(page.getByTestId('instructor-dashboard')).toBeVisible()
    await expect(page).not.toHaveURL(/\/forbidden/)
  })
})

test.describe('student session', () => {
  useSeededAuth('student')

  test.beforeEach(async ({ page }) => {
    await prepareApp(page)
  })

  test('student does not see instructor nav', async ({ page }) => {
    await expectLoggedInAs(page, 'student')
    await expect(page.getByTestId('nav-instructor')).toHaveCount(0)
    await expect(page.getByTestId('main-nav-instructor-dashboard')).toHaveCount(0)
  })
})
