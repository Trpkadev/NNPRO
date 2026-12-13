import { test, expect } from '@playwright/test'
import {
  asGuest,
  catalogCourseId,
  gotoApp,
  prepareApp,
  registerFreshStudent,
  resetSession,
  testIdSuffix,
} from './helpers/auth'

const courseTitle = 'Základy programování v C#'
const quizTitle = 'C#: Metody, kolekce a operátory'
const sectionTitle = 'Metody, kolekce a výjimky'

asGuest()

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

test('student can open a course, lesson, and complete a quiz attempt', async ({ page }) => {
  await registerFreshStudent(page, 'lp')
  const courseId = await catalogCourseId(page, courseTitle)

  await gotoApp(page, `/courses/${courseId}`)
  await expect(page.getByTestId('course-content-locked')).toBeVisible()
  await page.getByTestId('course-enroll').click()

  const enroll = page.waitForResponse(
    (res) => res.url().includes('/api/enrollments') && res.request().method() === 'POST',
  )
  await page.getByTestId('enroll-confirm').click()
  expect((await enroll).ok()).toBeTruthy()

  await expect(page.getByTestId('course-curriculum')).toBeVisible()
  await expect(page.getByRole('heading', { level: 1, name: courseTitle })).toBeVisible()

  const lessonLink = page.locator('[data-testid^="curriculum-lesson-"]').first()
  await expect(lessonLink).toBeVisible()
  const lessonId = testIdSuffix(await lessonLink.getAttribute('data-testid'), 'curriculum-lesson-')

  const lessonApi = page.waitForResponse(
    (res) =>
      res.url().includes(`/api/lessons/${lessonId}`) && res.request().method() === 'GET',
  )
  await gotoApp(page, `/courses/${courseId}/lessons/${lessonId}`)
  expect((await lessonApi).ok()).toBeTruthy()
  await expect(page.getByTestId('lesson-title')).toBeVisible()

  await gotoApp(page, `/courses/${courseId}`)
  await expect(page.getByTestId('course-curriculum')).toBeVisible()
  await page.getByRole('button', { name: new RegExp(sectionTitle) }).click()

  const quizLink = page.locator('[data-testid^="curriculum-quiz-"]').filter({ hasText: quizTitle })
  await expect(quizLink).toBeVisible()
  const quizId = testIdSuffix(await quizLink.getAttribute('data-testid'), 'curriculum-quiz-')

  const quizApi = page.waitForResponse(
    (res) => res.url().includes(`/api/quizzes/${quizId}`) && res.request().method() === 'GET',
  )
  await gotoApp(page, `/courses/${courseId}/quizzes/${quizId}`)
  expect((await quizApi).ok()).toBeTruthy()

  await expect(page.getByTestId('quiz-title')).toHaveText(quizTitle)
  await expect(page.getByTestId('quiz-start')).toBeEnabled()
  await page.getByTestId('quiz-start').click()
  await expect(page.getByTestId('quiz-player')).toBeVisible()

  const questions = page.locator('[data-testid^="quiz-question-"]')
  await expect(questions.first()).toBeVisible()
  const count = await questions.count()
  expect(count).toBeGreaterThan(0)

  for (let i = 0; i < count; i++) {
    await questions.nth(i).locator('[data-testid^="quiz-option-"]').first().click()
  }

  await page.getByTestId('quiz-submit').click()
  await expect(page.getByTestId('quiz-result')).toBeVisible()
})
