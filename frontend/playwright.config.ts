import { defineConfig } from '@playwright/test';
export default defineConfig({testDir: './e2e', workers: 1, use: { baseURL: process.env['RESEARCH_DESK_URL'] || 'http://127.0.0.1:5189', headless: true, screenshot: 'only-on-failure', launchOptions: {executablePath: process.env['PLAYWRIGHT_CHROMIUM_EXECUTABLE']} }, reporter: 'list'});
