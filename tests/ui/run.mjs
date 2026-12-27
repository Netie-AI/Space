// Playwright workflows for the HTML surfaces. The `playwright test` CLI
// deadlocks on this Node (module.register). This runner uses the same library.
import { chromium } from '@playwright/test';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL, fileURLToPath } from 'node:url';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const md = path.join(repo, 'src', 'NetieSpace', 'Assets', 'markdown', 'md-editor.html');
const csv = path.join(repo, 'src', 'NetieSpace', 'Assets', 'markdown', 'csv-editor.html');
const jsonSrc = path.join(repo, 'src', 'NetieSpace', 'Assets', 'code-viewer', 'json-viewer.html');

function open(file) {
  return pathToFileURL(file).href;
}

function assertBar(box, label) {
  if (!box) throw new Error(label + ' bar missing');
  if (box.height < 30 || box.height > 34)
    throw new Error(label + ' bar height ' + box.height + ' (want 32)');
}

const browser = await chromium.launch({ channel: 'chrome' });
const page = await browser.newPage({ viewport: { width: 1100, height: 720 } });
const fails = [];

async function step(name, fn) {
  try {
    await fn();
    console.log('OK', name);
  } catch (err) {
    console.error('FAIL', name, err.message || err);
    fails.push(name);
  }
}

await step('markdown', async () => {
  const posted = [];
  await page.exposeBinding('__netieCapture', (_source, msg) => { posted.push(msg); });
  await page.addInitScript(() => {
    window.chrome = {
      webview: {
        postMessage(s) { window.__netieCapture(s); },
        addEventListener() {},
      },
    };
  });
  await page.goto(open(md), { waitUntil: 'domcontentloaded' });
  assertBar(await page.locator('#bar').boundingBox(), 'markdown');
  await page.locator('#src').fill('# Hello\n\nbody ==keep==');
  const preview = await page.locator('#prev').innerText();
  if (!preview.includes('Hello')) throw new Error('preview missing Hello');
  await page.locator('#btnSide').click();
  const outline = await page.locator('#outline').innerText();
  if (!outline.includes('Hello')) throw new Error('outline missing Hello');
  await page.locator('#src').evaluate((el) => {
    el.focus();
    el.setSelectionRange(0, 7);
  });
  await page.locator('#btnAsk').click();
  if (!posted.some((m) => String(m).includes('mdAsk'))) throw new Error('mdAsk not posted');
});

await step('csv', async () => {
  await page.goto(open(csv), { waitUntil: 'domcontentloaded' });
  assertBar(await page.locator('#bar').boundingBox(), 'csv');
  const before = await page.locator('#grid tbody tr').count();
  await page.locator('#btnAddRow').click();
  const after = await page.locator('#grid tbody tr').count();
  if (after !== before + 1) throw new Error('row count ' + before + ' -> ' + after);
  const cell = page.locator('#grid tbody td').first();
  await cell.click();
  await cell.fill('alpha');
  const text = await cell.innerText();
  if (text !== 'alpha') throw new Error('cell text ' + text);
});

await step('json', async () => {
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
  assertBar(await page.locator('#bar').boundingBox(), 'json');
  const tree = await page.locator('#tree').innerText();
  if (!tree.includes('hello')) throw new Error('tree missing hello: ' + tree.slice(0, 120));
  await page.locator('#btnExpand').click();
  const expanded = await page.locator('#tree').innerText();
  if (!expanded.includes('n')) throw new Error('tree missing n');
});

await step('markdown-1.5x', async () => {
  const hi = await browser.newPage({ viewport: { width: 1100, height: 720 }, deviceScaleFactor: 1.5 });
  await hi.goto(open(md), { waitUntil: 'domcontentloaded' });
  assertBar(await hi.locator('#bar').boundingBox(), 'markdown 1.5x');
  await hi.close();
});

await browser.close();
if (fails.length) {
  console.error('FAILED', fails.join(', '));
  process.exit(1);
}
console.log('OK: playwright workflows');
