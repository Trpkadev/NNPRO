import { test, expect } from '@playwright/test'
import {
  asGuest,
  catalogCourseId,
  prepareApp,
  registerFreshStudent,
  resetSession,
} from './helpers/auth'

const courseTitle = 'Základy programování v C#'

asGuest()

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

test('student can enroll in a public course and unenroll', async ({ page }) => {
  await registerFreshStudent(page, 'enr')
  const courseId = await catalogCourseId(page, courseTitle)

  await page.goto(`/courses/${courseId}`)
  await expect(page).toHaveURL(new RegExp(`/courses/${courseId}`))
  await expect(page.getByTestId('course-content-locked')).toBeVisible()
  await expect(page.getByTestId('course-enroll')).toBeVisible()

  await page.getByTestId('course-enroll').click()
  const enroll = page.waitForResponse(
    (res) => res.url().includes('/api/enrollments') && res.request().method() === 'POST',
  )
  await page.getByTestId('enroll-confirm').click()
  expect((await enroll).ok()).toBeTruthy()

  await expect(page.getByTestId('course-unenroll')).toBeVisible()
  await expect(page.locator('[data-testid^="curriculum-lesson-"]').first()).toBeVisible()
  await expect(page.getByTestId('course-content-locked')).toHaveCount(0)

  await page.getByTestId('course-unenroll').click()
  const unenroll = page.waitForResponse(
    (res) => res.url().includes('/api/enrollments') && res.request().method() === 'DELETE',
  )
  await page.getByRole('button', { name: /^yes$/i }).click()
  expect((await unenroll).ok()).toBeTruthy()

  await expect(page.getByTestId('course-enroll')).toBeVisible()
  await expect(page.getByTestId('course-content-locked')).toBeVisible()
})
