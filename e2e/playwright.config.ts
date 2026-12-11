import { defineConfig, devices } from '@playwright/test';

/** The stack under test: nginx serving the web app and proxying /api and /health (docker compose). */
const baseURL = process.env.E2E_BASE_URL ?? 'http://localhost:8080';

/**
 * Optional: run with an installed Chrome/Chromium instead of Playwright's downloaded browser
 * (e.g. PW_CHROME_PATH=/usr/bin/google-chrome where browser downloads are blocked).
 * CI leaves it unset and runs `npx playwright install --with-deps chromium`.
 */
const chromePath = process.env.PW_CHROME_PATH;

const isCI = !!process.env.CI;

export default defineConfig({
  testDir: './tests',
  globalSetup: './tests/global-setup.ts',
  // One shared, stateful stack: run spec files one at a time so imports never race each other.
  fullyParallel: false,
  workers: 1,
  forbidOnly: isCI,
  retries: isCI ? 1 : 0,
  timeout: 30_000,
  expect: { timeout: 10_000 },
  reporter: isCI
    ? [['list'], ['github'], ['html', { open: 'never' }]]
    : [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    // Video needs Playwright's own ffmpeg download, which a system Chrome setup does not have.
    video: chromePath ? 'off' : 'retain-on-failure',
    // Charts skip their animations, so screenshots on failure show the real state.
    reducedMotion: 'reduce',
    locale: 'en-US',
    timezoneId: 'America/Chicago',
  },
  projects: [
    {
      name: 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        ...(chromePath ? { launchOptions: { executablePath: chromePath } } : {}),
      },
    },
  ],
});
