import fs from 'node:fs';
import { chromium } from '../web/node_modules/playwright-core/index.mjs';
import AxeBuilder from '../web/node_modules/@axe-core/playwright/dist/index.mjs';
import { startServer } from './serve.mjs';

const edgeCandidates = [
  process.env.DOMINORUSH_EDGE,
  'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
  'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe',
].filter(Boolean);
const edgePath = edgeCandidates.find((candidate) => fs.existsSync(candidate));
if (!edgePath) {
  console.error('Microsoft Edge was not found; set DOMINORUSH_EDGE to msedge.exe.');
  process.exit(2);
}

const server = await startServer({ port: 0 });
const browser = await chromium.launch({ executablePath: edgePath, headless: true });
const context = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true });
const page = await context.newPage();
const results = [];
let failed = false;

async function scan(label) {
  const analysis = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
  const blocking = analysis.violations.filter((violation) => violation.impact === 'serious' || violation.impact === 'critical');
  const advisory = analysis.violations.filter((violation) => violation.impact !== 'serious' && violation.impact !== 'critical');
  const summary = {
    label,
    blocking: blocking.map((violation) => ({ id: violation.id, impact: violation.impact, nodes: violation.nodes.length, help: violation.help })),
    advisory: advisory.map((violation) => ({ id: violation.id, impact: violation.impact, nodes: violation.nodes.length, help: violation.help })),
    passes: analysis.passes.length,
    incomplete: analysis.incomplete.length,
  };
  results.push(summary);
  if (blocking.length > 0) {
    failed = true;
    console.log(`FAIL  axe ${label}: ${blocking.map((violation) => `${violation.id}(${violation.nodes.length})`).join(', ')}`);
    for (const violation of blocking) {
      for (const node of violation.nodes.slice(0, 3)) console.log(`      ${node.target.join(' ')}: ${node.failureSummary}`);
    }
  } else {
    console.log(`PASS  axe ${label}: 0 serious/critical${advisory.length ? `, advisory ${advisory.map((violation) => violation.id).join(', ')}` : ''}`);
  }
}

try {
  await page.goto(`${server.url}?fast=1&mute=1&seed=20261224`, { waitUntil: 'domcontentloaded' });
  await page.waitForFunction(() => window.greyboxDebug && window.greyboxDebug.ready === true, null, { timeout: 20000 });
  await page.waitForTimeout(500);
  await scan('home');
  await page.locator('#push-btn').click();
  await page.waitForFunction(() => window.greyboxDebug && window.greyboxDebug.snapshot().busy === false, null, { timeout: 15000 });
  await scan('after-push');
  await page.locator('.side-btn[data-panel="raid"]').click();
  await scan('raid-panel');
  await page.locator('#modal-root [data-close]').click();
  await page.locator('.side-btn[data-panel="settings"]').click();
  await page.locator('[data-setting="highContrast"]').click();
  await scan('settings-high-contrast');
  await page.locator('#modal-root [data-close]').click();
  await page.locator('#dev-toggle').click();
  await scan('dev-overlay');
  const report = { url: server.url, checks: results, failed };
  console.log(JSON.stringify(report, null, 2));
} catch (error) {
  failed = true;
  console.error('a11y smoke crashed:', error);
} finally {
  await context.close().catch(() => {});
  await browser.close().catch(() => {});
  await server.close().catch(() => {});
}
process.exit(failed ? 1 : 0);
