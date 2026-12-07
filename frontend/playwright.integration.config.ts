import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './integration',
  testMatch: ['gallery.spec.ts', 'public-access.spec.ts'],
  workers: 1,
  reporter: 'list',
  use: {
    baseURL: process.env.GALLERY_TEST_URL ?? 'http://127.0.0.1:8111/',
    channel: process.env.GALLERY_TEST_BROWSER || 'msedge',
    screenshot: 'only-on-failure'
  },
  projects: [
    { name: 'desktop', use: { viewport: { width: 1440, height: 900 } } },
    { name: 'phone', use: { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true } }
  ]
});
