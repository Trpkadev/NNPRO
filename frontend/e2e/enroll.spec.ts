import { test, expect, type Page } from '@playwright/test'
import { prepareApp, resetSession } from './helpers/auth'

const publicCourseTitle = 'Základy programování v C#'

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

async function fillPasswordField(page: Page, inputId: string, password: string) {
  const input = page.locator(`#${inputId}`)
  await input.click()
  await input.fill('')
  await input.pressSequentially(password, { delay: 15 })
  await expect(input).toHaveValue(password)
}

async function registerFreshStudent(page: Page) {
  const suffix = Date.now().toString(36)
  const username = `enr_${suffix}`
  const email = `enr_${suffix}@example.com`
  const password = 'TestPass1!'

  await page.goto('/register')
  await page.locator('#username').fill(username)
  await page.locator('#email').fill(email)
  await fillPasswordField(page, 'reg-password', password)
  await fillPasswordField(page, 'confirm-password', password)

  const registerResponse = page.waitForResponse(
    (response) =>
      response.url().includes('/api/auth/register') && response.request().method() === 'POST',
  )
  await page.getByTestId('register-submit').click()
  expect((await registerResponse).ok()).toBeTruthy()
  await expect(page.getByTestId('home-welcome')).toBeVisible()
}

test('student can enroll in a public course and unenroll', async ({ page }) => {
  await registerFreshStudent(page)

  const courseCard = page.locator('[data-testid^="catalog-course-card-"]').filter({
    hasText: publicCourseTitle,
  })
  await expect(courseCard).toBeVisible()
  await courseCard.locator('[data-testid^="catalog-course-open-"]').click()

  await expect(page.getByRole('heading', { name: publicCourseTitle })).toBeVisible()
  await expect(page.getByTestId('course-content-locked')).toBeVisible()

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
