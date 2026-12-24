import { defineConfig, devices } from '@playwright/test';

/**
 * The demo videos (GU-160, `.kiro/specs/demo-videos/`): scripted recordings against the running dev stack, as the
 * e2e tests run, but slow and narrated. Not part of `npm run e2e`. `npm run demo -- 03a` records one video into
 * `demo/videos/`. Each recording makes its own browsers (one video file per person or app) and cuts them together
 * with ffmpeg at the end.
 */
export default defineConfig({
  testDir: '.',
  testMatch: '**/*.demo.ts',
  outputDir: '.results',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  // A recording is several minutes, plus Keycloak and the cut
  timeout: 15 * 60_000,
  expect: { timeout: 20_000 },
  reporter: [['list']],
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:5173',
    trace: 'off',
    screenshot: 'off',
    video: 'off',
    actionTimeout: 20_000,
    navigationTimeout: 45_000,
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
});
