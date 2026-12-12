import { test, expect } from '@playwright/test'
import { loginAs, prepareApp, resetSession, seededUsers } from './helpers/auth'

const csharpCourseTitle = 'Základy programování v C#'
const firstLessonTitle = 'Proměnné, datové typy a operátory'
const methodsQuizTitle = 'C#: Metody, kolekce a operátory'
const methodsSectionTitle = 'Metody, kolekce a výjimky'

test.beforeEach(async ({ page }) => {
  await prepareApp(page)
  await resetSession(page)
})

test('student can open a course, lesson, and complete a quiz attempt', async ({ page }) => {
  await loginAs(page, seededUsers.student)

  const courseCard = page.locator('[data-testid^="catalog-course-card-"]').filter({
    hasText: csharpCourseTitle,
  })
  await expect(courseCard).toBeVisible()
  const courseTestId = await courseCard.getAttribute('data-testid')
  expect(courseTestId).toMatch(/^catalog-course-card-\d+$/)
  const courseId = courseTestId!.replace('catalog-course-card-', '')
 
   await courseCard.locator('[data-testid^="catalog-course-open-"]').click()
  await expect(page).toHaveURL(new RegExp(`/courses/${courseId}`))
  await expect(page.getByTestId('course-curriculum')).toBeVisible()
  await expect(page.getByRole('heading', { name: csharpCourseTitle })).toBeVisible()

  const firstLesson = page.getByRole('link', { name: new RegExp(firstLessonTitle) })
  await expect(firstLesson).toBeVisible()
  await Promise.all([
    page.waitForURL(/\/courses\/\d+\/lessons\/\d+/),
    firstLesson.click(),
  ])
  await expect(page.getByTestId('lesson-title')).toBeVisible()

  await page.getByRole('button', { name: /back to course/i }).click()
  await expect(page.getByTestId('course-curriculum')).toBeVisible()

  await page.getByRole('button', { name: new RegExp(methodsSectionTitle) }).click()
  const quizLink = page.getByRole('link', { name: new RegExp(methodsQuizTitle) })
  await expect(quizLink).toBeVisible()
  await Promise.all([
    page.waitForURL(/\/courses\/\d+\/quizzes\/\d+/),
    quizLink.click(),
  ])

  await expect(page.getByTestId('quiz-title')).toHaveText(methodsQuizTitle)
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
