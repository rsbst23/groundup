import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end tests of the sample web app (GU-105 task 13): a real browser against the running dev
 * stack (Postgres, Keycloak, Mailpit, the sample API on :5000 and this app's dev server on :5173).
 * Start them first (see e2e/README.md); the tests do not start servers. They create new users and
 * organizations on every run, named with the run's id, so they need no reset in between.
 */
export default defineConfig({
  testDir: 'e2e',
  outputDir: 'e2e/.results',
  // One worker: the parts of a story share users and run in order
  fullyParallel: false,
  workers: 1,
  retries: 0,
  // Keycloak's pages and the email round trip are slow
  timeout: 120_000,
  expect: { timeout: 15_000 },
  reporter: [['list'], ['html', { outputFolder: 'e2e/.report', open: 'never' }]],
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:5173',
    // Off: tracing records every context's actions even when it keeps only failures, and the cost
    // builds up over a run until the last parts time out. To debug, run with --trace retain-on-failure
    trace: 'off',
    screenshot: 'only-on-failure',
    video: 'off',
    // To watch a run: $env:E2E_SLOW_MO=600; npx playwright test --headed (milliseconds between actions)
    launchOptions: { slowMo: Number(process.env.E2E_SLOW_MO ?? 0) },
    // A missing element fails the step quickly instead of waiting out the whole test
    actionTimeout: 15_000,
    navigationTimeout: 30_000,
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
});
