// End-to-end QA for /preview.html: drives the real page in Microsoft Edge over the DevTools protocol, places the
// five-stone Sunny Valley proof through the real HTTP API, topples, checks three stars, replays and starts a new run.
// Usage: node preview-e2e.js <preview-url> [screenshot.png]
// Prints one JSON object; exit code 1 on failure. The spec runner (BLD-26) calls this.

const { spawn } = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');

const edge = process.env.DOMINORUSH_EDGE || 'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe';
const url = process.argv[2];
const shotPath = process.argv[3] || '';
if (!url) {
  console.error('usage: node preview-e2e.js <preview-url> [screenshot.png]');
  process.exit(2);
}
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'dr-preview-e2e-'));
const port = 9500 + Math.floor(Math.random() * 300);
const sandboxArgs = process.env.DOMINORUSH_EDGE_NO_SANDBOX === '1' ? ['--no-sandbox'] : [];
const child = spawn(edge, [
  ...sandboxArgs,
  '--headless=new', '--disable-gpu', '--mute-audio', '--no-first-run', '--no-default-browser-check',
  '--disable-extensions', '--disable-sync', '--disable-background-networking', '--no-pings',
  `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, url,
], { stdio: 'ignore' });

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

async function target() {
  const loopback = ['127', '0', '0', '1'].join('.');
  const endpoint = ['http:', '//', loopback, ':', String(port), '/json/list'].join('');
  for (let i = 0; i < 120; i++) {
    try {
      const list = await (await fetch(endpoint)).json();
      const page = list.find((t) => t.type === 'page' && t.url.includes('preview.html'));
      if (page) return page;
    } catch {}
    await sleep(250);
  }
  throw new Error('preview target did not appear');
}

function cleanup() {
  try { child.kill(); } catch {}
  try { fs.rmSync(profile, { recursive: true, force: true, maxRetries: 3, retryDelay: 200 }); } catch {}
}

async function main() {
  const page = await target();
  const ws = new WebSocket(page.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => {
    ws.addEventListener('open', resolve);
    ws.addEventListener('error', reject);
  });
  let nextId = 1;
  const pending = new Map();
  ws.addEventListener('message', (event) => {
    const msg = JSON.parse(event.data);
    if (msg.id && pending.has(msg.id)) {
      const { resolve, reject } = pending.get(msg.id);
      pending.delete(msg.id);
      msg.error ? reject(new Error(JSON.stringify(msg.error))) : resolve(msg.result);
    }
  });
  const send = (method, params = {}) => new Promise((resolve, reject) => {
    const id = nextId++;
    pending.set(id, { resolve, reject });
    ws.send(JSON.stringify({ id, method, params }));
  });

  await send('Runtime.enable');
  await send('Page.enable');
  // CI runners have system animations off, which makes the page skip the replay this test watches.
  await send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-reduced-motion', value: 'no-preference' }] });
  await sleep(2000);

  const expression = `(async () => {
    const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
    const waitFor = async (fn, label, timeout = 12000) => {
      const start = Date.now();
      while (Date.now() - start < timeout) {
        try { if (fn()) return; } catch {}
        await sleep(100);
      }
      throw new Error('timeout: ' + label);
    };
    const slot = (n) => [...document.querySelectorAll('.slot')].find((b) => (b.getAttribute('aria-label') || '').startsWith('Slot ' + n + ','));
    const status = () => document.getElementById('status').textContent;
    await waitFor(() => document.querySelectorAll('.stone').length === 10 && document.querySelectorAll('.slot').length >= 5, 'board');

    const placed = [];
    const place = async (stone, n) => {
      const stoneButton = document.querySelector('.stone[data-stone="' + stone + '"]');
      if (!stoneButton || stoneButton.disabled) throw new Error('stone unavailable: ' + stone);
      stoneButton.click();
      await waitFor(() => document.querySelector('.stone[data-stone="' + stone + '"]').getAttribute('aria-pressed') === 'true', 'select ' + stone, 3000);
      const target = slot(n);
      if (!target) throw new Error('slot missing: ' + n);
      target.click();
      await waitFor(() => slot(n).classList.contains('filled'), 'place ' + stone + ' on ' + n);
      placed.push(stone + '@' + n);
    };

    await place('Gold', 0);
    await place('Gem', 1);
    await place('Gold', 2);
    await place('Fire', 3);
    await place('Wild', 4);
    await waitFor(() => !document.getElementById('topple').disabled, 'topple enabled');
    const before = {
      stones: document.getElementById('hud-stones').textContent,
      slots: [...document.querySelectorAll('.slot')].map((b) => b.getAttribute('aria-label')),
    };

    document.getElementById('topple').click();
    await waitFor(() => !document.getElementById('result').hidden, 'result panel', 15000);
    await waitFor(() => status().startsWith('Toppled!'), 'topple finished', 20000);
    const result = {
      line: document.getElementById('result-line').textContent,
      goals: document.getElementById('result-goals').textContent,
      hash: document.getElementById('result-hash').textContent,
      score: document.getElementById('hud-score').textContent,
      stars: document.getElementById('hud-stars').textContent,
      crowns: document.getElementById('hud-crowns').textContent,
      chest: document.getElementById('result-goals').textContent,
      cards: document.querySelectorAll('.card').length,
      ownedCards: document.querySelectorAll('.card.owned').length,
      rival: document.getElementById('rival-line').textContent,
      leaderboardEntries: document.querySelectorAll('#leaderboard .rank').length,
      leaderboardFirst: document.querySelector('#leaderboard .rank span:nth-child(2)') ? document.querySelector('#leaderboard .rank span:nth-child(2)').textContent : '',
      leaderboardScore: document.querySelector('#leaderboard .rank .score') ? document.querySelector('#leaderboard .rank .score').textContent : '',
      status: status(),
    };
    if (!result.line.includes('Toppled')) throw new Error('not toppled: ' + result.line);
    if (!result.line.includes('3')) throw new Error('expected a three-star run: ' + result.line);
    if (!result.hash.includes('hash ')) throw new Error('missing hash');

    // The replay can start and finish between two polls on a slow runner, so record the status as it changes.
    let sawReplay = false;
    const replayWatch = new MutationObserver(() => { if (status().includes('Replaying')) sawReplay = true; });
    replayWatch.observe(document.getElementById('status'), { childList: true, characterData: true, subtree: true });
    document.getElementById('replay').click();
    await waitFor(() => sawReplay || status().includes('Replaying'), 'replay start', 10000);
    replayWatch.disconnect();
    await waitFor(() => status().startsWith('Toppled!'), 'replay finished', 20000);
    const replayHash = document.getElementById('result-hash').textContent;
    if (replayHash !== result.hash) throw new Error('replay hash changed');

    const next = document.getElementById('next');
    const progression = {
      nextEnabled: !next.disabled,
      nextText: next.textContent,
      dailyEnabled: !document.getElementById('daily').disabled,
      dailyText: document.getElementById('daily').textContent,
      progress: document.getElementById('progress-line').textContent,
      lockedOptions: [...document.querySelectorAll('#level-select option')].filter((option) => option.disabled).length,
    };

    const shopItems = document.querySelectorAll('#shop .shop-item');
    const sunset = document.querySelector('#shop .shop-item[data-theme="theme-sunset"]');
    if (!sunset) throw new Error('sunset theme missing from the shop');
    if (!sunset.classList.contains('equipped')) {
      const sunsetButton = sunset.querySelector('button');
      if (!sunsetButton || sunsetButton.disabled) throw new Error('sunset theme not purchasable');
      sunsetButton.click();
      await waitFor(() => document.querySelector('#shop .shop-item[data-theme="theme-sunset"]').classList.contains('equipped'), 'sunset theme equipped');
    }
    const shop = {
      items: shopItems.length,
      crowns: document.getElementById('hud-crowns').textContent,
      equipped: document.body.dataset.boardTheme || '',
      button: document.querySelector('#shop .shop-item[data-theme="theme-sunset"] button').textContent,
      owned: document.querySelectorAll('#shop .shop-item:not(.equipped) button:not(:disabled)').length,
      status: status(),
    };

    const weekly = {
      count: document.querySelectorAll('#weekly .weekly-goal').length,
      progress: [...document.querySelectorAll('#weekly .weekly-goal small')].map((s) => s.textContent),
      claimable: [...document.querySelectorAll('#weekly .weekly-goal button')].filter((b) => !b.disabled).length,
    };
    const league = {
      entries: document.querySelectorAll('#league .rank').length,
      first: document.querySelector('#league .rank span:nth-child(2)') ? document.querySelector('#league .rank span:nth-child(2)').textContent : '',
      score: document.querySelector('#league .rank .score') ? document.querySelector('#league .rank .score').textContent : '',
      summary: document.querySelector('#league .hint') ? document.querySelector('#league .hint').textContent : '',
    };
    const pass = {
      count: document.querySelectorAll('#pass .pass-tier').length,
      claimable: [...document.querySelectorAll('#pass .pass-tier button')].filter((b) => !b.disabled).length,
      tiers: [...document.querySelectorAll('#pass .pass-tier strong')].map((s) => s.textContent),
    };
    const adButton = document.getElementById('ad-claim');
    const adBefore = adButton.textContent;
    if (adButton.disabled) throw new Error('rewarded ad not available');
    const crownsBeforeAd = Number(document.getElementById('hud-crowns').textContent);
    adButton.click();
    await waitFor(() => Number(document.getElementById('hud-crowns').textContent) === crownsBeforeAd + 25, 'rewarded ad crowns');
    const ads = {
      before: adBefore,
      after: adButton.textContent,
      crowns: document.getElementById('hud-crowns').textContent,
      status: status(),
    };

    document.getElementById('new-run').click();
    await waitFor(() => document.getElementById('result').hidden, 'new run hides result');
    await waitFor(() => [...document.querySelectorAll('.slot')].every((b) => !b.classList.contains('filled')), 'new run clears board');
    const after = {
      stones: document.getElementById('hud-stones').textContent,
      filled: [...document.querySelectorAll('.slot')].filter((b) => b.classList.contains('filled')).length,
      status: status(),
    };
    return {
      passed: true,
      placed,
      before,
      result,
      replayHash,
      progression,
      shop,
      weekly,
      league,
      pass,
      ads,
      after,
      title: document.title,
      canvasLabel: document.getElementById('scene').getAttribute('aria-label'),
    };
  })()`;

  const evaluated = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true, timeout: 60000 });
  if (evaluated.exceptionDetails) {
    throw new Error('page error: ' + JSON.stringify(evaluated.exceptionDetails));
  }
  const value = evaluated.result.value;
  if (shotPath) {
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(shotPath, Buffer.from(shot.data, 'base64'));
    value.screenshot = shotPath;
  }

  await send('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: 2, mobile: true });
  await send('Page.reload');
  await sleep(2500);
  const mobileExpression = `(async () => {
    const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
    const waitFor = async (fn, label, timeout = 15000) => {
      const start = Date.now();
      while (Date.now() - start < timeout) {
        try { if (fn()) return; } catch {}
        await sleep(100);
      }
      throw new Error('timeout: ' + label);
    };
    await waitFor(() => document.querySelectorAll('.stone').length === 10 && document.querySelectorAll('.slot').length >= 5, 'mobile board');
    const controls = [...document.querySelectorAll('button, select')].filter((el) => el.getClientRects().length > 0);
    const smallTargets = controls.filter((el) => {
      const r = el.getBoundingClientRect();
      return r.width < 44 || r.height < 44;
    }).map((el) => (el.getAttribute('aria-label') || el.textContent || el.tagName).trim().slice(0, 40));
    const unnamed = controls.filter((el) => !(el.getAttribute('aria-label') || el.textContent || '').trim()).map((el) => el.outerHTML.slice(0, 60));
    const ids = [...document.querySelectorAll('[id]')].map((el) => el.id);
    const duplicateIds = ids.filter((id, index) => ids.indexOf(id) !== index);
    const scene = document.getElementById('scene');
    const status = document.getElementById('status');
    return {
      innerWidth: window.innerWidth,
      scrollWidth: document.documentElement.scrollWidth,
      horizontalOverflow: document.documentElement.scrollWidth > window.innerWidth + 1,
      smallTargets,
      unnamed,
      duplicateIds,
      inlineScripts: document.querySelectorAll('script:not([src])').length,
      inlineStyles: document.querySelectorAll('[style]').length,
      lang: document.documentElement.lang,
      title: document.title,
      canvasRole: scene.getAttribute('role'),
      canvasLabel: scene.getAttribute('aria-label'),
      statusRole: status.getAttribute('role'),
      statusLive: status.getAttribute('aria-live'),
    };
  })()`;
  const mobile = await send('Runtime.evaluate', { expression: mobileExpression, awaitPromise: true, returnByValue: true, timeout: 30000 });
  if (mobile.exceptionDetails) {
    throw new Error('mobile page error: ' + JSON.stringify(mobile.exceptionDetails));
  }
  value.mobile = mobile.result.value;
  if (shotPath) {
    const mobilePath = shotPath.replace(/\.png$/i, '-mobile.png');
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(mobilePath, Buffer.from(shot.data, 'base64'));
    value.mobile.screenshot = mobilePath;
  }

  console.log(JSON.stringify(value));
  ws.close();
  cleanup();
}

main().then(() => process.exit(0)).catch((error) => {
  console.error(error.stack || String(error));
  cleanup();
  process.exit(1);
});
