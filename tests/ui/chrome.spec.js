import { test, expect } from '@playwright/test';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

import { fileURLToPath } from 'node:url';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const md = path.join(repo, 'src', 'NetieSpace', 'Assets', 'markdown', 'md-editor.html');
const csv = path.join(repo, 'src', 'NetieSpace', 'Assets', 'markdown', 'csv-editor.html');
const jsonSrc = path.join(repo, 'src', 'NetieSpace', 'Assets', 'code-viewer', 'json-viewer.html');

function open(file) {
  return pathToFileURL(file).href;
}

async function barHeight(page) {
  const box = await page.locator('#bar').boundingBox();
  expect(box).not.toBeNull();
  expect(box.height).toBeGreaterThanOrEqual(30);
  expect(box.height).toBeLessThanOrEqual(34);
}

test('markdown bar, split, outline, ask', async ({ page }) => {
  const posted = [];
  await page.exposeBinding('__netieCapture', (_source, msg) => posted.push(msg));
  await page.addInitScript(() => {
    window.chrome = {
      webview: {
        postMessage(s) { window.__netieCapture(s); },
        addEventListener() {},
      },
    };
  });
  await page.goto(open(md), { waitUntil: 'domcontentloaded' });
  await barHeight(page);
  await page.locator('#src').fill('# Hello\n\nbody ==keep==');
  await expect(page.locator('#prev')).toContainText('Hello');
  await page.locator('#btnSide').click();
  await expect(page.locator('#outline')).toContainText('Hello');
  await page.locator('#src').evaluate((el) => {
    el.focus();
    el.setSelectionRange(0, 7);
  });
  await page.locator('#btnAsk').click();
  expect(posted.some((m) => String(m).includes('mdAsk'))).toBe(true);
});

test('csv add row and edit a cell', async ({ page }) => {
  await page.goto(open(csv), { waitUntil: 'domcontentloaded' });
  await barHeight(page);
  const before = await page.locator('#grid tbody tr').count();
  await page.locator('#btnAddRow').click();
  await expect(page.locator('#grid tbody tr')).toHaveCount(before + 1);
  const cell = page.locator('#grid tbody td').first();
  await cell.click();
  await cell.fill('alpha');
  await expect(cell).toHaveText('alpha');
});

test('json tree expand', async ({ page }) => {
  const raw = fs.readFileSync(jsonSrc, 'utf8')
    .replaceAll('__NETIE_KIND__', 'json')
    .replaceAll('__NETIE_TITLE__', 'sample')
    .replaceAll('__NETIE_NAME__', 'sample.json')
    .replaceAll('__NETIE_HL_CSS__', '')
    .replaceAll('__NETIE_HL_JS__', '')
    .replaceAll('__NETIE_SCROLL__', '')
    .replaceAll('__NETIE_TRUNC__', '')
    .replaceAll('__NETIE_SOURCE__', JSON.stringify({ hello: { n: 1 } }, null, 2));
  const file = path.join(os.tmpdir(), 'netie-json-workflow.html');
  fs.writeFileSync(file, raw);
  await page.goto(open(file), { waitUntil: 'domcontentloaded' });
  await barHeight(page);
  await expect(page.locator('#tree')).toContainText('hello');
  await page.locator('#btnExpand').click();
  await expect(page.locator('#tree')).toContainText('n');
});
