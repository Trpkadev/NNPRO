import { test, expect } from '@playwright/test'
import { loginAs, prepareApp, resetSession, seededUsers } from './helpers/auth'

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

test('instructor can open the instructor studio', async ({ page }) => {
  await loginAs(page, seededUsers.instructor)
  await expect(page.getByTestId('home-username')).toContainText('instructor')
  await expect(page.getByTestId('nav-instructor')).toBeVisible()
  await expect(page.getByTestId('nav-admin')).toHaveCount(0)

  await Promise.all([
    page.waitForURL(/\/instructor\/?$/),
    page.getByRole('navigation').getByRole('link', { name: /instructor zone/i }).click(),
  ])
  await expect(page.getByTestId('instructor-dashboard')).toBeVisible()
  await expect(page).not.toHaveURL(/\/forbidden/)
})

test('student does not see instructor nav', async ({ page }) => {
  await loginAs(page, seededUsers.student)
  await expect(page.getByTestId('nav-instructor')).toHaveCount(0)
  await expect(
    page.getByRole('navigation').getByRole('link', { name: /instructor zone/i }),
  ).toHaveCount(0)
})
