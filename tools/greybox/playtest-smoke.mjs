import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from '../web/node_modules/playwright-core/index.mjs';
import { startServer } from './serve.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const config = JSON.parse(fs.readFileSync(path.resolve(here, '..', '..', 'config', 'g0', 'tumble-config.v1.json'), 'utf8'));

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

const screenshotDir = path.join(os.tmpdir(), 'kilo', 'greybox-web');
fs.mkdirSync(screenshotDir, { recursive: true });

const checks = [];
function check(condition, name, detail = '') {
  checks.push({ name, ok: Boolean(condition), detail: String(detail) });
  if (!condition) console.error(`FAIL  ${name}${detail ? ` (${detail})` : ''}`);
}

function parseTiming(value) {
  if (typeof value === 'number') return value;
  if (typeof value === 'string' && value.endsWith('°')) return Number.parseFloat(value);
  return Number(value);
}

async function snapshot(page) {
  return page.evaluate(() => window.greyboxDebug.snapshot());
}

async function waitReady(page) {
  await page.waitForFunction(() => window.greyboxDebug && window.greyboxDebug.ready === true, null, { timeout: 20000 });
  await page.waitForTimeout(350);
}

async function waitIdle(page) {
  await page.waitForFunction(() => window.greyboxDebug && window.greyboxDebug.ready === true && window.greyboxDebug.snapshot().busy === false, null, { timeout: 20000 });
  await page.waitForTimeout(120);
}

async function clickPush(page) {
  await page.locator('#push-btn').click();
  await waitIdle(page);
}

async function clickWorldChip(page, index) {
  await page.evaluate((i) => {
    const button = document.querySelectorAll('.world-chip .cost-btn')[i];
    if (!button) throw new Error('missing world chip ' + i);
    if (button.disabled) throw new Error('world chip is disabled: ' + i);
    button.click();
  }, index);
  await page.waitForTimeout(180);
}

const server = await startServer({ port: 0 });
const browser = await chromium.launch({ executablePath: edgePath, headless: true });
const context = await browser.newContext({
  viewport: { width: 390, height: 844 },
  deviceScaleFactor: 2,
  isMobile: true,
  hasTouch: true,
});
const page = await context.newPage();
const consoleErrors = [];
const pageErrors = [];
page.on('console', (message) => { if (message.type() === 'error') consoleErrors.push(message.text()); });
page.on('pageerror', (error) => pageErrors.push(String(error)));

let summary;
try {
  const url = `${server.url}?fast=1&mute=1&seed=20261224`;
  await page.goto(url, { waitUntil: 'domcontentloaded' });
  await waitReady(page);

  const initial = await snapshot(page);
  check(initial.ready, 'prototype ready');
  check(initial.configVersion === 'g0-tumble-v1', 'config version loaded', initial.configVersion);
  check(initial.coins === 0 && initial.pushes === 5 && initial.shields === 0, 'initial wallet/pushes', `${initial.coins}/${initial.pushes}/${initial.shields}`);
  check(initial.render && initial.render.calls > 0 && initial.render.triangles > 1000, 'WebGL scene rendered', JSON.stringify(initial.render));
  check(initial.viewport.width === 390 && initial.viewport.height === 844, 'viewport 390x844', JSON.stringify(initial.viewport));

  const ui = await page.evaluate(() => {
    const visible = (el) => {
      const rect = el.getBoundingClientRect();
      return rect.width > 0 && rect.height > 0 && getComputedStyle(el).visibility !== 'hidden';
    };
    const buttons = [...document.querySelectorAll('button')].filter(visible);
    const small = buttons.filter((el) => el.getBoundingClientRect().height < 44).map((el) => `${el.textContent.trim()}:${el.getBoundingClientRect().height.toFixed(1)}`);
    return {
      lanes: document.querySelectorAll('.lane').length,
      side: document.querySelectorAll('.side-btn').length,
      pushVisible: visible(document.getElementById('push-btn')),
      pushHeight: document.getElementById('push-btn').getBoundingClientRect().height,
      small,
      overflow: document.documentElement.scrollWidth - window.innerWidth,
      chips: [...document.querySelectorAll('.top-hud .chip')].length,
    };
  });
  check(ui.lanes === 3, 'three lanes visible', ui.lanes);
  check(ui.side === 4, 'four side buttons (cap 4)', ui.side);
  check(ui.chips === 4, 'four HUD chips', ui.chips);
  check(ui.pushVisible && ui.pushHeight >= 44, 'push button visible and >= 44px', ui.pushHeight);
  check(ui.small.length === 0, 'all visible buttons >= 44px tall', ui.small.join(', '));
  check(ui.overflow <= 1, 'no horizontal overflow at 390px', ui.overflow);

  const expectedOutcomes = ['coinsMedium', 'coinsMedium', 'raid', 'relic', 'shield'];
  const observed = [];
  const prompts = [];
  let upgradePush = 0;
  let coinsAfterUpgrade = 0;
  let banners = [];
  let raidText = '';
  let shieldAfterPush5 = 0;

  for (let pushNumber = 1; pushNumber <= 5; pushNumber += 1) {
    await clickPush(page);
    const state = await snapshot(page);
    observed.push(state.lastOutcome);
    check(state.lastOutcome === expectedOutcomes[pushNumber - 1], `push ${pushNumber} scripted outcome`, state.lastOutcome);
    check(state.pushes === 5 - pushNumber, `push ${pushNumber} decremented pushes`, state.pushes);
    check(state.lastTimeline.length > 0 && state.lastTimeline[state.lastTimeline.length - 1].kind === 'settled', `push ${pushNumber} timeline settled`, state.lastTimeline.length);

    if (!state.ftue.first_upgrade) {
      const options = state.landmarks
        .map((landmark, index) => ({ landmark, index }))
        .filter(({ landmark }) => !landmark.damaged && landmark.nextCost !== null && landmark.nextCost <= state.coins)
        .sort((a, b) => a.landmark.nextCost - b.landmark.nextCost || a.index - b.index);
      const affordable = options.length > 0 ? options[0].index : -1;
      if (affordable >= 0) {
        const before = state.landmarks[affordable];
        await clickWorldChip(page, affordable);
        const after = await snapshot(page);
        if (after.ftue.first_upgrade && !upgradePush) {
          upgradePush = after.totalPushes;
          coinsAfterUpgrade = before.nextCost;
          check(after.landmarks[affordable].step === before.step + 1, 'landmark step incremented after upgrade', `${before.step}->${after.landmarks[affordable].step}`);
          check(after.coins <= state.coins - before.nextCost, 'upgrade spends coins', `${state.coins}->${after.coins}`);
        }
      }
    }

    if (state.prompt) {
      prompts.push(state.prompt.kind);
      const promptVisible = await page.locator('#prompt-root').isVisible();
      check(promptVisible, `prompt ${state.prompt.kind} visible`);
      const promptText = await page.locator('#prompt-root').innerText();
      if (state.prompt.kind === 'raid') {
        raidText = promptText;
        check(promptText.includes('SPARRING'), 'raid prompt labels Sparring', promptText.slice(0, 80));
        check(promptText.includes('Vault steal:') && promptText.includes(String(state.prompt.rewards.raidStolen)), 'raid prompt shows the committed steal', state.prompt.rewards.raidStolen);
        await page.locator('.prompt-card .primary').click();
        await page.waitForTimeout(120);
        const afterPrompt = await snapshot(page);
        check(afterPrompt.prompt === null, 'raid prompt cleared after confirm');
        const bannerText = await page.locator('#banner').innerText();
        check(bannerText.toLowerCase().includes('raid committed'), 'raid confirmation banner', bannerText);
      }
    }

    if (pushNumber === 4) {
      check(state.uniqueCards >= 1, 'relic card granted by push 4', state.uniqueCards);
      check(state.ftue.first_relic !== null, 'FTUE first_relic recorded');
    }
    if (pushNumber === 5) {
      shieldAfterPush5 = state.shields;
      check(state.shields === 1, 'shield granted by push 5', state.shields);
      banners = await page.locator('#banner').innerText();
    }
  }

  const afterFtue = await snapshot(page);
  check(observed.join(',') === expectedOutcomes.join(','), 'FTUE script outcomes match', observed.join(','));
  check(upgradePush > 0 && upgradePush <= 2, 'first landmark upgrade within 2 pushes', upgradePush);
  check(upgradePush <= 2 && afterFtue.ftue.first_upgrade !== null && afterFtue.ftue.first_upgrade >= afterFtue.ftue.first_push, 'first_upgrade timing recorded after first_push', `${afterFtue.ftue.first_push} -> ${afterFtue.ftue.first_upgrade}`);
  check(parseTiming(afterFtue.ftue.first_relic) - parseTiming(afterFtue.ftue.first_push) <= 90000, 'first relic inside session', parseTiming(afterFtue.ftue.first_relic) - parseTiming(afterFtue.ftue.first_push));
  check(afterFtue.ftueComplete, 'core loop FTUE complete');
  check(afterFtue.inviteShown, 'invite teaser shown after value moment');
  check(prompts.includes('raid'), 'raid prompt occurred in first session', prompts.join(','));
  check(afterFtue.reconcile === 0, 'coin ledger reconciles', afterFtue.reconcile);
  check(afterFtue.coins >= 0, 'no negative wallet', afterFtue.coins);
  check(afterFtue.maxShieldsHeld <= 2, 'shield cap respected', afterFtue.maxShieldsHeld);
  check(afterFtue.maxRaidSteal <= 1000, 'raid steal cap respected', afterFtue.maxRaidSteal);
  check(afterFtue.rivals.every((rival) => rival.sparring), 'all rivals labeled Sparring');
  check(coinsAfterUpgrade > 0, 'landmark upgrade consumed coins', coinsAfterUpgrade);

  const screenshot390 = path.join(screenshotDir, 'greybox-390-after-ftue.png');
  await page.screenshot({ path: screenshot390 });

  await page.locator('.side-btn[data-panel="raid"]').click();
  await page.waitForTimeout(100);
  const raidPanelText = await page.locator('#modal-root').innerText();
  check(raidPanelText.includes('SPARRING RIVALS') && raidPanelText.includes('SPARRING'), 'raid panel lists Sparring rivals');
  await page.screenshot({ path: path.join(screenshotDir, 'greybox-390-raid-panel.png') });
  await page.locator('#modal-root [data-close]').click();
  check(!(await page.locator('#modal-root').isVisible()), 'modal closes');

  await page.locator('.side-btn[data-panel="album"]').click();
  const albumInfo = await page.evaluate(() => ({
    text: document.getElementById('modal-root').innerText,
    cards: document.querySelectorAll('.album-card').length,
    owned: document.querySelectorAll('.album-card.owned').length,
  }));
  check(albumInfo.text.includes('RELIC ALBUM') && albumInfo.cards === 9 && albumInfo.owned === afterFtue.uniqueCards, 'album panel shows first set', `${albumInfo.cards} cards, ${albumInfo.owned} owned`);
  await page.locator('#modal-root [data-close]').click();

  await page.locator('.side-btn[data-panel="settings"]').click();
  await page.locator('[data-setting="highContrast"]').click();
  const highContrastOn = await page.evaluate(() => document.getElementById('app').classList.contains('high-contrast'));
  check(highContrastOn, 'high contrast toggles root class');
  await page.screenshot({ path: path.join(screenshotDir, 'greybox-390-high-contrast.png') });
  await page.locator('[data-setting="reducedMotion"]').click();
  const settingsState = await snapshot(page);
  check(settingsState.settings.highContrast === true && settingsState.settings.reducedMotion === true, 'settings toggles update state', JSON.stringify(settingsState.settings));
  await page.locator('[data-setting="highContrast"]').click();
  await page.locator('[data-setting="reducedMotion"]').click();
  await page.locator('#modal-root [data-close]').click();

  await page.keyboard.press('ArrowRight');
  const laneAfterKey = await snapshot(page);
  check(laneAfterKey.selectedLane === 'relics', 'keyboard arrow selects next lane', laneAfterKey.selectedLane);
  await page.keyboard.press('ArrowLeft');
  const laneBack = await snapshot(page);
  check(laneBack.selectedLane === 'fortune', 'keyboard arrow returns lane', laneBack.selectedLane);

  await page.setViewportSize({ width: 320, height: 568 });
  await page.waitForTimeout(350);
  const smallLayout = await page.evaluate(() => {
    const app = document.getElementById('app');
    const push = document.getElementById('push-btn').getBoundingClientRect();
    const lanes = [...document.querySelectorAll('.lane')].map((el) => el.getBoundingClientRect());
    const visibleButtons = [...document.querySelectorAll('button')].filter((el) => {
      const rect = el.getBoundingClientRect();
      return rect.width > 0 && rect.height > 0 && getComputedStyle(el).visibility !== 'hidden';
    });
    const small = visibleButtons.filter((el) => el.getBoundingClientRect().height < 44).length;
    return {
      width: app.clientWidth,
      height: app.clientHeight,
      overflow: document.documentElement.scrollWidth - window.innerWidth,
      pushBottom: push.bottom,
      pushTop: push.top,
      lanesFit: lanes.every((rect) => rect.left >= 0 && rect.right <= app.clientWidth + 1),
      small,
    };
  });
  check(smallLayout.width === 320 && smallLayout.height === 568, '320x568 app fills viewport', JSON.stringify(smallLayout));
  check(smallLayout.overflow <= 1, 'no horizontal overflow at 320px', smallLayout.overflow);
  check(smallLayout.lanesFit, 'lanes fit at 320px');
  check(smallLayout.pushTop >= 0 && smallLayout.pushBottom <= 568, 'push button inside 320x568 viewport', JSON.stringify({ top: smallLayout.pushTop, bottom: smallLayout.pushBottom }));
  check(smallLayout.small === 0, 'all visible buttons >= 44px at 320px', smallLayout.small);
  const screenshot320 = path.join(screenshotDir, 'greybox-320.png');
  await page.screenshot({ path: screenshot320 });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.waitForTimeout(250);

  await page.locator('#dev-toggle').click();
  const devVisible = await page.locator('#dev-panel').isVisible();
  const devText = await page.locator('#dev-panel').innerText();
  check(devVisible && devText.includes('FTUE:') && devText.includes('first_upgrade='), 'dev overlay shows FTUE timings and timeline', devText.slice(0, 80));
  await page.screenshot({ path: path.join(screenshotDir, 'greybox-390-dev.png') });
  const beforeWreck = await snapshot(page);
  await page.locator('[data-dev="wreck"]').click();
  await page.waitForTimeout(150);
  const afterWreck = await snapshot(page);
  check(afterWreck.shields === beforeWreck.shields - 1, 'incoming wreck consumes a shield (blocked)', `${beforeWreck.shields}->${afterWreck.shields}`);
  const wreckBanner = await page.locator('#banner').innerText();
  check(wreckBanner.toLowerCase().includes('shield blocked'), 'shield block banner shown', wreckBanner);
  await page.locator('[data-dev="reset"]').click();
  await page.waitForTimeout(250);
  const resetState = await snapshot(page);
  check(resetState.pushes === 5 && resetState.coins === 0 && resetState.totalPushes === 0, 'reset restores fresh session', `${resetState.pushes}/${resetState.coins}/${resetState.totalPushes}`);
  check(resetState.ftue.first_push === null && resetState.inviteShown === false, 'reset clears FTUE and invite');

  await page.locator('#dev-toggle').click();
  await page.locator('[data-dev="wreck"]').click();
  await page.waitForTimeout(150);
  const damagedState = await snapshot(page);
  const damagedIndex = damagedState.landmarks.findIndex((landmark) => landmark.damaged);
  check(damagedIndex >= 0, 'unshielded incoming wreck damages a landmark', damagedIndex);
  const damagedBanner = await page.locator('#banner').innerText();
  check(damagedBanner.toLowerCase().includes('sparring wreck damaged'), 'wreck damage banner shown', damagedBanner);
  await page.locator('[data-dev="close"]').click();
  await clickWorldChip(page, damagedIndex);
  const repairedState = await snapshot(page);
  check(repairedState.landmarks[damagedIndex].damaged === false, 'damaged landmark repaired after discounted repair');
  check(repairedState.coins === config.incoming.rebuildRewardCoins, 'repair with 0 coins grants only the rebuild reward', repairedState.coins);
  const repairedBanner = await page.locator('#banner').innerText();
  check(repairedBanner.toLowerCase().includes('repaired'), 'repair banner shown', repairedBanner);

  check(consoleErrors.length === 0, 'no browser console errors', consoleErrors.slice(0, 3).join(' | '));
  check(pageErrors.length === 0, 'no page errors', pageErrors.slice(0, 3).join(' | '));

  summary = {
    url,
    outcomes: observed,
    upgradePush,
    prompts,
    raidText: raidText.slice(0, 120),
    banners,
    ftueBeforeReset: afterFtue.ftue,
    coinsBeforeReset: afterFtue.coins,
    uniqueCardsBeforeReset: afterFtue.uniqueCards,
    shieldsAfterPush5: shieldAfterPush5,
    render: afterFtue.render,
    resetState: { pushes: resetState.pushes, coins: resetState.coins, totalPushes: resetState.totalPushes },
    screenshots: [screenshot390, path.join(screenshotDir, 'greybox-390-raid-panel.png'), path.join(screenshotDir, 'greybox-390-high-contrast.png'), screenshot320, path.join(screenshotDir, 'greybox-390-dev.png')],
    consoleErrors,
    pageErrors,
  };
} catch (error) {
  check(false, 'smoke script completed without exception', error.message);
  summary = { error: String(error && error.stack ? error.stack : error), consoleErrors, pageErrors };
} finally {
  await context.close().catch(() => {});
  await browser.close().catch(() => {});
  await server.close().catch(() => {});
}

const passed = checks.filter((item) => item.ok).length;
const failed = checks.filter((item) => !item.ok);
for (const item of checks) {
  if (item.ok) console.log(`PASS  ${item.name}${item.detail ? ` (${item.detail})` : ''}`);
}
console.log('');
console.log(`Greybox web smoke: ${passed}/${checks.length} checks passed.`);
if (summary) console.log(JSON.stringify(summary, null, 2));
if (failed.length > 0) {
  console.error(`FAILED: ${failed.map((item) => item.name).join('; ')}`);
  process.exit(1);
}
