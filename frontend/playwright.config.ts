import { defineConfig, devices } from '@playwright/test'

export default defineConfig({
  testDir: './tests/e2e',
  testMatch: '**/*.pw.ts',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  workers: 1,
  retries: 0,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    ...devices['Desktop Chrome'],
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    launchOptions: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE ? {
      executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE,
    } : {},
  },
  projects: [
    { name: 'mock', testMatch: ['**/auth-chats.pw.ts', '**/projects-files.pw.ts', '**/acceptance-smoke.pw.ts'], use: { baseURL: 'http://127.0.0.1:4175' } },
    { name: 'contract-stub', testMatch: ['**/recovery.pw.ts', '**/files-access.pw.ts'], use: { baseURL: 'http://127.0.0.1:4176' } },
  ],
  webServer: [
    { command: 'npm run dev:mock -- --host 127.0.0.1 --port 4175 --strictPort', url: 'http://127.0.0.1:4175', reuseExistingServer: false, timeout: 60_000 },
    { command: 'npm run dev -- --host 127.0.0.1 --port 4176 --strictPort', url: 'http://127.0.0.1:4176', reuseExistingServer: false, timeout: 60_000 },
  ],
})
