import { chromium } from '@playwright/test';
import { mkdir, rename, rm } from 'node:fs/promises';
import { resolve } from 'node:path';

const output = resolve('../docs/screenshots');
await mkdir(output, {recursive: true});
const browser = await chromium.launch({headless: true, executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE});
const context = await browser.newContext({viewport: {width: 1440, height: 1050}, deviceScaleFactor: 1, recordVideo: {dir: output, size: {width: 1440, height: 1050}}});
const page = await context.newPage();
try {
  await page.goto(process.env.RESEARCH_DESK_URL || 'http://127.0.0.1:5189');
  await page.getByRole('button', {name: 'New request', exact: true}).waitFor();
  await page.locator('tbody tr').first().waitFor();
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({path: resolve(output, 'queue.png'), fullPage: true});
  await page.waitForTimeout(1100);
  await page.locator('tbody .request-link').first().click();
  const panel = page.getByRole('complementary');
  await panel.locator('.detail-title').waitFor();
  await page.screenshot({path: resolve(output, 'request-details.png'), fullPage: true});
  await page.waitForTimeout(1200);
  await panel.getByRole('button', {name:'Close request details'}).click();
  await page.getByRole('button', {name:'New request', exact:true}).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Request title').fill('Regional logistics outlook');
  await dialog.getByLabel('Subject', {exact:true}).fill('Sector research');
  await dialog.getByLabel('Owner', {exact:true}).selectOption({label:'Maya Chen'});
  await dialog.getByLabel('Due date').fill('2027-01-15');
  await dialog.getByLabel('Research brief').fill('Compare synthetic demand and capacity trends across regional logistics providers. Summarize the key drivers, uncertainties, and questions for follow-up.');
  await page.screenshot({path: resolve(output, 'new-request.png'), fullPage: true});
  await page.waitForTimeout(1800);
  await dialog.getByRole('button', {name:'Create request',exact:true}).click();
  await dialog.waitFor({state:'hidden'});
  await panel.getByRole('heading', {name:'Regional logistics outlook'}).waitFor();
  await page.waitForTimeout(1100);
  await panel.getByRole('button', {name:'Start review'}).click();
  await panel.getByRole('button', {name:'Complete request'}).waitFor();
  await panel.getByLabel('Add a note', {exact:true}).fill('Initial brief agreed. Reviewing the synthetic demand assumptions next.');
  await panel.getByRole('button', {name:'Add note',exact:true}).click();
  await panel.getByText('Note added.', {exact:true}).waitFor();
  await page.waitForTimeout(1800);
} finally {
  const recording = page.video();
  await context.close();
  if (recording) {
    const recordedPath = await recording.path();
    const finalPath = resolve(output, 'research-workflow.webm');
    await rm(finalPath, {force:true});
    await rename(recordedPath, finalPath);
  }
  await browser.close();
}
