import { test, expect } from '@playwright/test'
import { prepareApp, registerFreshStudent, resetSession } from './helpers/auth'

const publicCourseTitle = 'Základy programování v C#'

test.use({ storageState: { cookies: [], origins: [] } })

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

test('student can enroll in a public course and unenroll', async ({ page }) => {
  await registerFreshStudent(page, 'enr')

  const courseCard = page.locator('[data-testid^="catalog-course-card-"]').filter({
    hasText: publicCourseTitle,
  })
  await expect(courseCard).toBeVisible()
  const courseTestId = await courseCard.getAttribute('data-testid')
  expect(courseTestId).toMatch(/^catalog-course-card-\d+$/)
  const courseId = courseTestId!.replace('catalog-course-card-', '')

  
   await page.goto(`/courses/${courseId}`)
  await expect(page).toHaveURL(new RegExp(`/courses/${courseId}`))
  await expect(page.getByTestId('course-content-locked')).toBeVisible()
  await expect(page.getByTestId('course-enroll')).toBeVisible()

  await page.getByTestId('course-enroll').click()
  const enrollResponse = page.waitForResponse(
    (response) =>
      response.url().includes('/api/enrollments') && response.request().method() === 'POST',
  )
  await page.getByTestId('enroll-confirm').click()
  expect((await enrollResponse).ok()).toBeTruthy()

  await expect(page.getByTestId('course-unenroll')).toBeVisible()
  await expect(page.locator('[data-testid^="curriculum-lesson-"]').first()).toBeVisible()
  await expect(page.getByTestId('course-content-locked')).toHaveCount(0)

  await page.getByTestId('course-unenroll').click()
  const unenrollResponse = page.waitForResponse(
    (response) =>
      response.url().includes('/api/enrollments') && response.request().method() === 'DELETE',
  )
  await page.getByRole('button', { name: /^yes$/i }).click()
  expect((await unenrollResponse).ok()).toBeTruthy()

  await expect(page.getByTestId('course-enroll')).toBeVisible()
  await expect(page.getByTestId('course-content-locked')).toBeVisible()
})
