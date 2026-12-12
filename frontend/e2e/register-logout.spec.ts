import { test, expect, type Page } from '@playwright/test'
import { prepareApp, resetSession } from './helpers/auth'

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

test('registers a new student and can log out', async ({ page }) => {
  const suffix = Date.now().toString(36)
  const username = `e2e_${suffix}`
  const email = `e2e_${suffix}@example.com`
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
  const response = await registerResponse
  expect(response.ok(), `register failed with status ${response.status()}`).toBeTruthy()

  await expect(page.getByTestId('home-welcome')).toBeVisible()
  await expect(page.getByTestId('home-username')).toContainText(username)

  const logoutResponse = page.waitForResponse(
    (response) =>
      response.url().includes('/api/auth/logout') && response.request().method() === 'POST',
  )
  await page.getByTestId('nav-logout').click()
  await logoutResponse

  await expect(page).toHaveURL(/\/login/)
  await expect(page.locator('#identifier')).toBeVisible()

  await page.goto('/')
  await expect(page).toHaveURL(/\/login/)
})
