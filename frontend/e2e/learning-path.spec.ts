import { test, expect } from '@playwright/test'
import { prepareApp, registerFreshStudent, resetSession } from './helpers/auth'

const csharpCourseTitle = 'Základy programování v C#'
const methodsQuizTitle = 'C#: Metody, kolekce a operátory'
const methodsSectionTitle = 'Metody, kolekce a výjimky'

test.use({ storageState: { cookies: [], origins: [] } })

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

test('student can open a course, lesson, and complete a quiz attempt', async ({ page }) => {
  await registerFreshStudent(page, 'lp')

  const courseCard = page.locator('[data-testid^="catalog-course-card-"]').filter({
    hasText: csharpCourseTitle,
  })
  await expect(courseCard).toBeVisible()
  const courseTestId = await courseCard.getAttribute('data-testid')
  expect(courseTestId).toMatch(/^catalog-course-card-\d+$/)
  const courseId = courseTestId!.replace('catalog-course-card-', '')

  await page.goto(`/courses/${courseId}`)
  await expect(page).toHaveURL(new RegExp(`/courses/${courseId}`))
  await expect(page.getByTestId('course-content-locked')).toBeVisible()
  await page.getByTestId('course-enroll').click()
  const enrollResponse = page.waitForResponse(
    (response) =>
      response.url().includes('/api/enrollments') && response.request().method() === 'POST',
  )
  await page.getByTestId('enroll-confirm').click()
  expect((await enrollResponse).ok()).toBeTruthy()

  await expect(page.getByTestId('course-curriculum')).toBeVisible()
  await expect(page.getByRole('heading', { level: 1, name: csharpCourseTitle })).toBeVisible()

  const firstLesson = page.locator('[data-testid^="curriculum-lesson-"]').first()
  await expect(firstLesson).toBeVisible()
  const lessonHref = await firstLesson.getAttribute('href')
  expect(lessonHref).toBeTruthy()
  await page.goto(lessonHref!)
  await expect(page).toHaveURL(/\/courses\/\d+\/lessons\/\d+/)
  await expect(page.getByTestId('lesson-title')).toBeVisible()

  await page.goto(`/courses/${courseId}`)
  await expect(page.getByTestId('course-curriculum')).toBeVisible()

  await page.getByRole('button', { name: new RegExp(methodsSectionTitle) }).click()
  const quizLink = page.locator('[data-testid^="curriculum-quiz-"]').filter({
    hasText: methodsQuizTitle,
  })
  await expect(quizLink).toBeVisible()
  const quizHref = await quizLink.getAttribute('href')
  expect(quizHref).toBeTruthy()
  await page.goto(quizHref!)

  await expect(page.getByTestId('quiz-title')).toHaveText(methodsQuizTitle)
  await expect(page.getByTestId('quiz-start')).toBeEnabled()
  await page.getByTestId('quiz-start').click()
  await expect(page.getByTestId('quiz-player')).toBeVisible()

  const questions = page.locator('[data-testid^="quiz-question-"]')
  await expect(questions.first()).toBeVisible()
  const questionCount = await questions.count()
  expect(questionCount).toBeGreaterThan(0)

  for (let i = 0; i < questionCount; i++) {
    await questions.nth(i).locator('[data-testid^="quiz-option-"]').first().click()
  }

  await page.getByTestId('quiz-submit').click()
  await expect(page.getByTestId('quiz-result')).toBeVisible()
})
