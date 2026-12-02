import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: '.',
  testMatch: '**/*.spec.js',
  timeout: 20000,
  workers: 1,
  use: {
    channel: 'chrome',
    viewport: { width: 1100, height: 720 },
  },
});
