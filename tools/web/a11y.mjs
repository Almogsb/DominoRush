// PX-18: run axe-core against the real game page in the approved Edge build at a phone and a desktop
// viewport, waiting for whichever game stage the active config shows (the line stage or the legacy
// board). Invoked by scripts\check-a11y.ps1 after that script starts a throwaway server.
import { existsSync } from 'node:fs';
import { chromium } from 'playwright-core';
import AxeBuilder from '@axe-core/playwright';

const url = process.argv[2];
if (!url) {
  console.error('usage: node tools/web/a11y.mjs <url>');
  process.exit(2);
}

const VIEWPORTS = [
  { name: 'phone', width: 390, height: 844 },
  { name: 'desktop', width: 1280, height: 800 },
];

const candidates = [
  process.env.DOMINORUSH_EDGE,
  'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
  'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe',
].filter(Boolean);
const edge = candidates.find((candidate) => existsSync(candidate));
if (!edge) {
  console.error('FAIL  Microsoft Edge was not found; set DOMINORUSH_EDGE to msedge.exe.');
  process.exit(2);
}

async function waitForGame(page) {
  await page.waitForFunction(() => {
    const boot = document.querySelector('#boot-screen');
    if (boot && !boot.hidden) return false;
    const line = document.querySelector('#line-stage');
    const track = document.querySelector('#track');
    const lineVisible = Boolean(line && line.hidden === false);
    const trackVisible = Boolean(track && track.offsetParent !== null);
    return lineVisible || trackVisible;
  }, null, { timeout: 20000 });
}

const args = ['--disable-gpu', '--mute-audio', '--no-first-run', '--no-default-browser-check'];
if (process.env.DOMINORUSH_EDGE_NO_SANDBOX === '1') {
  args.unshift('--no-sandbox');
}
const browser = await chromium.launch({
  executablePath: edge,
  headless: true,
  args,
});

let failed = false;
try {
  for (const viewport of VIEWPORTS) {
    const context = await browser.newContext({ viewport: { width: viewport.width, height: viewport.height } });
    const page = await context.newPage();
    await page.goto(url, { waitUntil: 'domcontentloaded', timeout: 30000 });
    await waitForGame(page);
    // Let bootstrap, fonts and the first frame settle before measuring.
    await page.waitForTimeout(1500);

    const results = await new AxeBuilder({ page })
      .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
      .analyze();

    const blocking = results.violations.filter((v) => v.impact === 'serious' || v.impact === 'critical');
    const advisory = results.violations.filter((v) => v.impact !== 'serious' && v.impact !== 'critical');

    if (process.env.A11Y_DEBUG === '1') {
      const style = await page.evaluate(() => {
        const badge = document.querySelector('.feature-tab-side-games > .feature-badge');
        if (!badge) return null;
        const s = getComputedStyle(badge);
        return {
          text: badge.textContent,
          color: s.color,
          background: s.backgroundColor,
          backgroundImage: s.backgroundImage,
          fontSize: s.fontSize,
          fontWeight: s.fontWeight,
          textStroke: s.webkitTextStroke,
        };
      });
      console.log(`[${viewport.name}] badge style:`, JSON.stringify(style));
    }

    for (const violation of results.violations) {
      console.log(`${violation.impact?.toUpperCase() ?? 'UNKNOWN'}  [${viewport.name}] ${violation.id}: ${violation.help}`);
      for (const node of violation.nodes.slice(0, 5)) {
        console.log(`    ${node.target.join(' ')}`);
        if (node.failureSummary) console.log(`    ${node.failureSummary.split('\n')[0]}`);
      }
    }

    console.log(`${viewport.name} ${viewport.width}x${viewport.height}: axe ${results.violations.length} violation(s), ` +
      `${results.passes.length} pass rule(s), ${blocking.length} serious/critical, ${advisory.length} advisory.`);
    if (blocking.length > 0) {
      failed = true;
    }
    await context.close();
  }
} finally {
  await browser.close();
}

if (failed) {
  console.error('FAIL  Serious or critical accessibility violations were found.');
  process.exit(1);
}
console.log('PASS  No serious or critical accessibility violations on the game page at 390x844 and 1280x800.');
