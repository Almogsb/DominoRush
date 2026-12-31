// Domino Rush build & topple preview. The server owns the build session, the seed and the outcome; this file only
// renders the timeline it returns. No inline code or external resources, so the self-only CSP still holds.

const STONES = {
  Gold: { emblem: 'G', role: 'baseline connector' },
  Gem: { emblem: '\u25C6', role: 'drops a gem' },
  Wild: { emblem: 'W', role: 'bridges a gap' },
  Fire: { emblem: 'F', role: 'ignites next two' },
  Chain: { emblem: 'C', role: 'replays previous' },
  Key: { emblem: 'K', role: 'opens a gate' },
  Shield: { emblem: 'S', role: 'absorbs a hazard' },
  Heavy: { emblem: 'H', role: 'stronger impulse' },
  Bouncer: { emblem: 'B', role: 'takes a branch' },
  Mystery: { emblem: '?', role: 'seeded bonus' },
};

const COLORS = {
  Gold: '#e6a92c', Gem: '#2fb8a6', Wild: '#8a63d2', Fire: '#e4572e', Chain: '#4a7ad1',
  Key: '#c9932c', Shield: '#71859c', Heavy: '#4a5560', Bouncer: '#d6559a', Mystery: '#7d6bd8',
  track: '#d8b57e', trackDark: '#b9925a', gate: '#8a5a2b', hazard: '#e4572e', ink: '#25313d',
  start: '#3d8f5f', finish: '#c93d3d',
};

const WIDTH = 900;
const HEIGHT = 620;

// Client error telemetry (R0-09): an allow-listed kind and page label only; never a message, stack or player id.
function reportClientError(kind) {
  try {
    void fetch('/api/v1/telemetry/client-error', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ kind: kind, route: 'preview' }),
      keepalive: true,
    }).catch(() => undefined);
  } catch (error) {
    console.error(error);
  }
}

window.addEventListener('error', () => { reportClientError('js-error'); });
window.addEventListener('unhandledrejection', () => { reportClientError('unhandled-rejection'); });

const canvas = document.getElementById('scene');
const ctx = canvas.getContext('2d');
const statusLine = document.getElementById('status');
const palette = document.getElementById('palette');
const slots = document.getElementById('slots');
const toppleButton = document.getElementById('topple');
const removeButton = document.getElementById('remove');
const replayButton = document.getElementById('replay');
const newRunButton = document.getElementById('new-run');
const nextButton = document.getElementById('next');
const dailyButton = document.getElementById('daily');
const progressLine = document.getElementById('progress-line');
const levelSelect = document.getElementById('level-select');
const resultBox = document.getElementById('result');
const resultLine = document.getElementById('result-line');
const resultGoals = document.getElementById('result-goals');
const resultHash = document.getElementById('result-hash');
const chestsNode = document.getElementById('chests');
const shopNode = document.getElementById('shop');
const passNode = document.getElementById('pass');
const weeklyNode = document.getElementById('weekly');
const adButton = document.getElementById('ad-claim');
const collectionNode = document.getElementById('collection');
const leaderboardNode = document.getElementById('leaderboard');
const leagueNode = document.getElementById('league');
const rivalLine = document.getElementById('rival-line');
const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');

function equippedItem() {
  if (!state.world || !state.world.shop || !state.world.equippedTheme) {
    return null;
  }
  return state.world.shop.find((item) => item.id === state.world.equippedTheme) || null;
}

function themeColor(key) {
  const item = equippedItem();
  return item ? item[key] : '';
}

function shade(hex, amount) {
  const value = String(hex || '').replace('#', '');
  if (!/^[0-9a-f]{6}$/i.test(value)) {
    return hex;
  }
  const parts = [0, 2, 4].map((start) => {
    const channel = parseInt(value.slice(start, start + 2), 16);
    const shifted = amount < 0 ? Math.round(channel * (1 + amount)) : Math.round(channel + (255 - channel) * amount);
    return Math.max(0, Math.min(255, shifted)).toString(16).padStart(2, '0');
  });
  return '#' + parts.join('');
}

const state = {
  world: null,
  level: null,
  session: null,
  result: null,
  selectedStone: null,
  selectedSlot: null,
  animation: null,
  resting: new Set(),
  chestNotice: '',
  leaderboard: null,
  league: null,
  frame: 0,
  project: null,
};

function setStatus(message, kind = '') {
  statusLine.textContent = message;
  statusLine.className = 'status' + (kind ? ' ' + kind : '');
}

function fail(error) {
  console.error(error);
  setStatus(error && error.message ? error.message : String(error), 'error');
}

function idempotencyKey() {
  if (window.crypto && typeof window.crypto.randomUUID === 'function') {
    return window.crypto.randomUUID();
  }
  return 'preview-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2, 10);
}

async function api(path, options = {}) {
  const response = await fetch(path, {
    credentials: 'same-origin',
    cache: 'no-store',
    ...options,
    headers: { accept: 'application/json', ...(options.headers || {}) },
  });
  const text = await response.text();
  let body = null;
  try {
    body = text ? JSON.parse(text) : null;
  } catch {
    body = null;
  }
  if (!response.ok) {
    const message = body && body.error && body.error.message
      ? body.error.message
      : 'Request failed (' + response.status + ').';
    const error = new Error(message);
    error.status = response.status;
    error.body = body;
    throw error;
  }
  return body;
}

function jsonBody(value) {
  return { method: 'POST', headers: { 'content-type': 'application/json', 'idempotency-key': idempotencyKey() }, body: JSON.stringify(value) };
}

function edgeOf(slot) {
  return state.level.edges.find((edge) => edge.slot === slot) || null;
}

function placementOf(slot) {
  const list = state.result ? state.result.placements : state.session ? state.session.placements : [];
  return list.find((placement) => placement.slot === slot) || null;
}

function placements() {
  return state.result ? state.result.placements : state.session ? state.session.placements : [];
}

function remaining(stoneId) {
  if (state.result) {
    return 0;
  }
  const left = state.session && state.session.remaining ? state.session.remaining[stoneId] : 0;
  return typeof left === 'number' ? left : 0;
}

function projectLayout() {
  if (!state.level) {
    return;
  }
  const points = new Map();
  for (const node of state.level.nodes) {
    points.set(node.id, { x: node.x - node.z * 0.85, y: node.z * 0.55 - node.y });
  }
  let minX = Infinity;
  let maxX = -Infinity;
  let minY = Infinity;
  let maxY = -Infinity;
  for (const point of points.values()) {
    minX = Math.min(minX, point.x);
    maxX = Math.max(maxX, point.x);
    minY = Math.min(minY, point.y);
    maxY = Math.max(maxY, point.y);
  }
  const pad = 110;
  const spanX = Math.max(0.001, maxX - minX);
  const spanY = Math.max(0.001, maxY - minY);
  const scale = Math.min((WIDTH - pad * 2) / spanX, (HEIGHT - pad * 2) / spanY, 128);
  const originX = (WIDTH - spanX * scale) / 2 - minX * scale;
  const originY = (HEIGHT - spanY * scale) / 2 - minY * scale - 45;
  state.project = (x, y, z) => ({
    x: originX + (x - z * 0.85) * scale,
    y: originY + (z * 0.55 - y) * scale,
  });
  state.scale = scale;
}

function edgePoints(edge) {
  const from = state.level.nodes.find((node) => node.id === edge.from);
  const to = state.level.nodes.find((node) => node.id === edge.to);
  return { from: state.project(from.x, from.y, from.z), to: state.project(to.x, to.y, to.z) };
}

function drawTrack(a, b, edge) {
  const dx = b.x - a.x;
  const dy = b.y - a.y;
  const length = Math.hypot(dx, dy);
  if (length < 1) {
    return;
  }
  const angle = Math.atan2(dy, dx);
  const width = Math.max(15, Math.min(30, length * 0.34));
  ctx.save();
  ctx.translate((a.x + b.x) / 2, (a.y + b.y) / 2);
  ctx.rotate(angle);
  ctx.fillStyle = 'rgba(37,49,61,.16)';
  ctx.beginPath();
  ctx.roundRect(-length / 2, -width / 2 + 7, length, width, 9);
  ctx.fill();
  if (edge.branch) {
    ctx.fillStyle = '#d6c7f2';
  } else {
    ctx.fillStyle = (state.world && state.world.equippedTheme && themeColor('track')) || COLORS.track;
  }
  ctx.beginPath();
  ctx.roundRect(-length / 2, -width / 2, length, width, 9);
  ctx.fill();
  ctx.strokeStyle = edge.branch ? '#9b82cf' : (themeColor('track') ? shade(themeColor('track'), -0.35) : COLORS.trackDark);
  ctx.lineWidth = 2;
  if (edge.branch) {
    ctx.setLineDash([7, 6]);
  }
  ctx.stroke();
  ctx.setLineDash([]);

  if (edge.gate) {
    ctx.fillStyle = COLORS.gate;
    for (const side of [-1, 1]) {
      ctx.fillRect(-6, side * width / 2 - (side > 0 ? 12 : 0), 12, 12);
    }
    ctx.fillStyle = '#ffe9a8';
    ctx.beginPath();
    ctx.arc(0, 0, 6, 0, Math.PI * 2);
    ctx.fill();
  }
  if (edge.hazard) {
    ctx.strokeStyle = COLORS.hazard;
    ctx.lineWidth = 3;
    ctx.beginPath();
    for (let x = -length / 2 + 8; x < length / 2 - 4; x += 16) {
      ctx.moveTo(x, width / 2 - 10);
      ctx.lineTo(x + 8, -width / 2 + 10);
    }
    ctx.stroke();
  }
  ctx.restore();
}

function drawNode(node) {
  const point = state.project(node.x, node.y, node.z);
  const start = node.kind === 'Start';
  const finish = node.kind === 'Finish';
  ctx.beginPath();
  ctx.ellipse(point.x, point.y + 4, 20, 8, 0, 0, Math.PI * 2);
  ctx.fillStyle = 'rgba(37,49,61,.14)';
  ctx.fill();
  ctx.beginPath();
  ctx.arc(point.x, point.y, start ? 13 : 9, 0, Math.PI * 2);
  ctx.fillStyle = finish ? COLORS.finish : start ? COLORS.start : '#fff4d8';
  ctx.fill();
  ctx.strokeStyle = finish ? '#8c2222' : start ? '#24603f' : '#c9a86a';
  ctx.lineWidth = 3;
  ctx.stroke();
  if (finish) {
    ctx.strokeStyle = '#73201f';
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.moveTo(point.x, point.y);
    ctx.lineTo(point.x, point.y - 26);
    ctx.stroke();
    ctx.fillStyle = '#ffd66b';
    ctx.beginPath();
    ctx.moveTo(point.x, point.y - 26);
    ctx.lineTo(point.x + 20, point.y - 21);
    ctx.lineTo(point.x, point.y - 16);
    ctx.closePath();
    ctx.fill();
  }
}

function drawGem(slot) {
  const edge = edgeOf(slot);
  if (!edge) {
    return;
  }
  const { from, to } = edgePoints(edge);
  const x = from.x * 0.68 + to.x * 0.32;
  const y = from.y * 0.68 + to.y * 0.32 - 2;
  ctx.save();
  ctx.translate(x, y);
  ctx.rotate(Math.PI / 4);
  ctx.fillStyle = '#2fb8a6';
  ctx.strokeStyle = '#146b60';
  ctx.lineWidth = 2;
  ctx.fillRect(-5, -5, 10, 10);
  ctx.strokeRect(-5, -5, 10, 10);
  ctx.restore();
}

function drawStone(slot, placement) {
  const edge = edgeOf(slot);
  if (!edge) {
    return;
  }
  const { from, to } = edgePoints(edge);
  const x = (from.x + to.x) / 2;
  const y = (from.y + to.y) / 2;
  const fall = state.animation ? state.animation.fall.get(slot) || 0 : (state.resting.has(slot) ? 1 : 0);
  const glow = state.animation && state.animation.flash.has(slot);
  const color = COLORS[placement.stoneId] || COLORS.Gold;
  const w = Math.max(22, Math.min(42, state.scale * 0.34));
  const h = w * 0.58;

  ctx.save();
  ctx.translate(x, y - 2);
  ctx.rotate(fall * Math.PI * 0.48);
  ctx.globalAlpha = fall >= 1 ? 0.82 : 1;
  ctx.fillStyle = 'rgba(37,49,61,.2)';
  ctx.beginPath();
  ctx.ellipse(0, h / 2 + 5, w * 0.52, h * 0.28, 0, 0, Math.PI * 2);
  ctx.fill();
  ctx.fillStyle = color;
  ctx.strokeStyle = 'rgba(37,49,61,.55)';
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.roundRect(-w / 2, -h / 2, w, h, 7);
  ctx.fill();
  ctx.stroke();
  if (glow) {
    ctx.strokeStyle = '#fff6c9';
    ctx.lineWidth = 4;
    ctx.beginPath();
    ctx.roundRect(-w / 2 - 3, -h / 2 - 3, w + 6, h + 6, 9);
    ctx.stroke();
  }
  ctx.fillStyle = 'rgba(255,255,255,.85)';
  ctx.font = '800 ' + Math.round(w * 0.42) + 'px "Segoe UI", system-ui, sans-serif';
  ctx.textAlign = 'center';
  ctx.textBaseline = 'middle';
  ctx.fillText((STONES[placement.stoneId] || { emblem: '?' }).emblem, 0, 0);
  ctx.restore();
}

function drawSelection() {
  if (state.selectedSlot === null) {
    return;
  }
  const edge = edgeOf(state.selectedSlot);
  if (!edge) {
    return;
  }
  const { from, to } = edgePoints(edge);
  ctx.save();
  ctx.strokeStyle = '#1464a8';
  ctx.lineWidth = 4;
  ctx.setLineDash([9, 6]);
  ctx.beginPath();
  ctx.moveTo(from.x, from.y);
  ctx.lineTo(to.x, to.y);
  ctx.stroke();
  ctx.restore();
}

function drawScene() {
  ctx.clearRect(0, 0, WIDTH, HEIGHT);
  if (!state.level) {
    return;
  }
  const sky = ctx.createLinearGradient(0, 0, 0, HEIGHT);
  const skyTop = themeColor('skyTop');
  const skyBottom = themeColor('skyBottom');
  if (skyTop && skyBottom) {
    sky.addColorStop(0, skyTop);
    sky.addColorStop(0.55, shade(skyTop, 0.35));
    sky.addColorStop(1, skyBottom);
  } else {
    sky.addColorStop(0, '#ccecff');
    sky.addColorStop(0.55, '#eaf7ff');
    sky.addColorStop(1, '#f9efd2');
  }
  ctx.fillStyle = sky;
  ctx.fillRect(0, 0, WIDTH, HEIGHT);

  ctx.save();
  ctx.globalAlpha = 0.5;
  ctx.fillStyle = themeColor('skyBottom') ? shade(themeColor('skyBottom'), -0.12) : '#bfe0c7';
  ctx.beginPath();
  ctx.ellipse(WIDTH / 2, HEIGHT * 0.78, WIDTH * 0.45, 150, 0, 0, Math.PI * 2);
  ctx.fill();
  ctx.restore();

  for (const edge of state.level.edges) {
    const { from, to } = edgePoints(edge);
    drawTrack(from, to, edge);
  }
  for (const slot of state.level.gemSlots) {
    drawGem(slot);
  }
  for (const node of state.level.nodes) {
    drawNode(node);
  }
  for (const placement of placements()) {
    drawStone(placement.slot, placement);
  }
  drawSelection();
}

function renderChests() {
  if (!chestsNode) {
    return;
  }
  chestsNode.replaceChildren();
  if (!state.world || !state.world.chests) {
    return;
  }
  for (const chest of state.world.chests) {
    const node = document.createElement('div');
    node.className = 'chest' + (chest.opened ? ' opened' : '');
    node.setAttribute('role', 'listitem');
    const stars = document.createElement('span');
    stars.textContent = chest.stars + ' stars';
    const crowns = document.createElement('strong');
    crowns.textContent = '+' + chest.crowns + ' crowns';
    const stateLabel = document.createElement('span');
    stateLabel.textContent = chest.opened ? 'Opened' : 'Locked';
    node.append(stars, crowns, stateLabel);
    chestsNode.append(node);
  }
}

function renderCollection() {
  if (!collectionNode) {
    return;
  }
  collectionNode.replaceChildren();
  if (!state.world || !state.world.collection) {
    return;
  }
  for (const card of state.world.collection) {
    const node = document.createElement('div');
    node.className = 'card' + (card.owned ? ' owned' : '');
    node.setAttribute('role', 'listitem');
    const emblem = document.createElement('span');
    emblem.className = 'emblem';
    emblem.dataset.stone = card.stoneId;
    emblem.textContent = (STONES[card.stoneId] || { emblem: '?' }).emblem;
    const name = document.createElement('strong');
    name.textContent = card.stoneId;
    const stateLabel = document.createElement('span');
    stateLabel.textContent = card.owned ? 'Owned x' + card.count : 'Locked';
    node.append(emblem, name, stateLabel);
    collectionNode.append(node);
  }
}

function renderLeaderboard() {
  if (!leaderboardNode) {
    return;
  }
  leaderboardNode.replaceChildren();
  if (!state.leaderboard) {
    return;
  }
  if (!state.leaderboard.entries.length) {
    const empty = document.createElement('p');
    empty.className = 'hint';
    empty.textContent = 'No committed runs for this level yet.';
    leaderboardNode.append(empty);
    return;
  }
  for (const entry of state.leaderboard.entries) {
    const row = document.createElement('div');
    row.className = 'rank' + (entry.you ? ' you' : '');
    row.setAttribute('role', 'listitem');
    const place = document.createElement('span');
    place.className = 'place';
    place.textContent = '#' + (state.leaderboard.entries.indexOf(entry) + 1);
    const name = document.createElement('span');
    name.textContent = entry.name;
    const score = document.createElement('span');
    score.className = 'score';
    score.textContent = String(entry.score);
    row.append(place, name, score);
    leaderboardNode.append(row);
  }
  const summary = document.createElement('p');
  summary.className = 'hint';
  summary.textContent = 'Your rank: ' + state.leaderboard.yourRank + ' of ' + state.leaderboard.participants + '.';
  leaderboardNode.append(summary);
}

function renderRival() {
  if (!rivalLine) {
    return;
  }
  const level = state.world && state.level
    ? state.world.worlds.flatMap((world) => world.levels).find((item) => item.levelId === state.level.levelId)
    : null;
  const rival = level && level.rival;
  if (!rival) {
    rivalLine.textContent = '';
    return;
  }
  rivalLine.textContent = rival.claimedToday
    ? 'Rival ' + rival.name + ' beaten today (+' + rival.reward + ' crowns).'
    : 'Rival: ' + rival.name + ' - beat ' + rival.score + ' for +' + rival.reward + ' crowns today.';
}

function renderShop() {
  if (!shopNode) {
    return;
  }
  shopNode.replaceChildren();
  if (!state.world || !state.world.shop) {
    return;
  }
  for (const item of state.world.shop) {
    const node = document.createElement('div');
    node.className = 'shop-item' + (item.equipped ? ' equipped' : '');
    node.setAttribute('role', 'listitem');
    node.dataset.theme = item.id;

    const swatch = document.createElement('span');
    swatch.className = 'swatch';
    swatch.dataset.theme = item.id;
    swatch.setAttribute('aria-hidden', 'true');

    const name = document.createElement('strong');
    name.textContent = item.name;

    const meta = document.createElement('span');
    meta.className = 'shop-meta';
    const cost = document.createElement('span');
    cost.textContent = item.owned ? 'Owned' : item.cost + ' crowns';
    meta.append(cost);

    const button = document.createElement('button');
    button.type = 'button';
    button.className = item.equipped ? 'ghost' : 'secondary';
    button.disabled = item.equipped;
    button.textContent = item.equipped ? 'Using' : item.owned ? 'Use' : 'Buy';
    button.setAttribute('aria-label', (item.equipped ? 'Using ' : item.owned ? 'Use ' : 'Buy ') + item.name);
    button.addEventListener('click', () => { void buyTheme(item); });

    node.append(swatch, name, meta, button);
    shopNode.append(node);
  }
}

async function buyTheme(item) {
  if (!state.world || state.animation) {
    return;
  }
  try {
    const response = await api('/api/v1/build/shop/buy', jsonBody({ expectedRevision: 0, itemId: item.id }));
    await refreshWorld();
    refresh();
    setStatus(
      response.crownsSpent > 0
        ? item.name + ' bought for ' + response.crownsSpent + ' crowns. ' + response.crowns + ' left.'
        : item.name + ' equipped.',
      'good');
  } catch (error) {
    fail(error);
  }
}

function renderPass() {
  if (!passNode) {
    return;
  }
  passNode.replaceChildren();
  const pass = state.world && state.world.pass;
  if (!pass) {
    return;
  }
  for (const tier of pass.tiers) {
    const node = document.createElement('div');
    node.className = 'pass-tier' + (tier.claimed ? ' claimed' : '') + (tier.claimable ? ' claimable' : '');
    node.setAttribute('role', 'listitem');
    node.dataset.tier = String(tier.tier);

    const meta = document.createElement('span');
    meta.className = 'tier-meta';
    const title = document.createElement('strong');
    title.textContent = 'Tier ' + tier.tier + (tier.itemName ? ' \u00B7 ' + tier.itemName : '');
    const detail = document.createElement('small');
    detail.textContent = tier.stars + ' stars \u00B7 +' + tier.crowns + ' crowns';
    meta.append(title, detail);

    const button = document.createElement('button');
    button.type = 'button';
    button.className = tier.claimable ? 'primary' : 'ghost';
    button.disabled = !tier.claimable;
    button.textContent = tier.claimed ? 'Claimed' : tier.claimable ? 'Claim' : 'Locked';
    button.setAttribute('aria-label', (tier.claimed ? 'Claimed pass tier ' : 'Claim pass tier ') + tier.tier + (tier.itemName ? ', ' + tier.itemName : ''));
    button.addEventListener('click', () => { void claimPassTier(tier); });

    node.append(meta, button);
    passNode.append(node);
  }
}

async function claimPassTier(tier) {
  try {
    const response = await api('/api/v1/build/pass/claim', jsonBody({ expectedRevision: 0, tier: tier.tier }));
    await refreshWorld();
    refresh();
    setStatus(
      'Pass tier ' + response.tier + ': +' + response.crownsAwarded + ' crowns.' + (response.itemId && response.unlocked ? ' ' + response.itemId + ' unlocked.' : ''),
      'good');
  } catch (error) {
    fail(error);
  }
}

function renderWeekly() {
  if (!weeklyNode) {
    return;
  }
  weeklyNode.replaceChildren();
  const goals = (state.world && state.world.weekly) || [];
  for (const goal of goals) {
    const node = document.createElement('div');
    node.className = 'weekly-goal' + (goal.claimed ? ' claimed' : '') + (goal.claimable ? ' claimable' : '');
    node.setAttribute('role', 'listitem');
    node.dataset.goal = goal.id;

    const meta = document.createElement('span');
    meta.className = 'goal-meta';
    const title = document.createElement('strong');
    title.textContent = goal.title;
    const detail = document.createElement('small');
    detail.textContent = goal.progress + ' / ' + goal.target + ' \u00B7 +' + goal.crowns + ' crowns';
    meta.append(title, detail);

    const button = document.createElement('button');
    button.type = 'button';
    button.className = goal.claimable ? 'primary' : 'ghost';
    button.disabled = !goal.claimable;
    button.textContent = goal.claimed ? 'Claimed' : goal.claimable ? 'Claim' : goal.progress + '/' + goal.target;
    button.setAttribute('aria-label', (goal.claimed ? 'Claimed weekly goal ' : 'Claim weekly goal ') + goal.title);
    button.addEventListener('click', () => { void claimWeeklyGoal(goal); });

    node.append(meta, button);
    weeklyNode.append(node);
  }
}

async function claimWeeklyGoal(goal) {
  try {
    const response = await api('/api/v1/build/goals/claim', jsonBody({ expectedRevision: 0, goalId: goal.id }));
    await refreshWorld();
    refresh();
    setStatus('Weekly goal claimed: +' + response.crownsAwarded + ' crowns.', 'good');
  } catch (error) {
    fail(error);
  }
}

function renderAds() {
  if (!adButton) {
    return;
  }
  const ads = state.world && state.world.ads;
  if (!ads || !ads.enabled) {
    adButton.disabled = true;
    adButton.textContent = 'Rewarded ad';
    return;
  }
  adButton.disabled = !ads.available || Boolean(state.animation);
  adButton.textContent = ads.available
    ? 'Watch ad +' + ads.crowns + ' (' + ads.remaining + ' left)'
    : 'Ad cap reached';
  adButton.setAttribute('aria-label', adButton.textContent);
}

async function watchAd() {
  if (!state.world || state.animation) {
    return;
  }
  try {
    const response = await api('/api/v1/build/ads/claim', jsonBody({ expectedRevision: 0, optIn: true }));
    await refreshWorld();
    refresh();
    setStatus('Rewarded ad: +' + response.crownsAwarded + ' crowns. ' + response.remaining + ' left today.', 'good');
  } catch (error) {
    fail(error);
  }
}

function renderLeague() {
  if (!leagueNode) {
    return;
  }
  leagueNode.replaceChildren();
  if (!state.league) {
    return;
  }
  if (!state.league.entries.length) {
    const empty = document.createElement('p');
    empty.className = 'hint';
    empty.textContent = 'No weekly runs yet this week (' + state.league.week + ').';
    leagueNode.append(empty);
    return;
  }
  for (const entry of state.league.entries) {
    const row = document.createElement('div');
    row.className = 'rank' + (entry.you ? ' you' : '');
    row.setAttribute('role', 'listitem');
    const place = document.createElement('span');
    place.className = 'place';
    place.textContent = '#' + (state.league.entries.indexOf(entry) + 1);
    const name = document.createElement('span');
    name.textContent = entry.name;
    const score = document.createElement('span');
    score.className = 'score';
    score.textContent = entry.stars + '\u2605 \u00B7 ' + entry.topples + 'T \u00B7 ' + entry.gems + 'G';
    row.append(place, name, score);
    leagueNode.append(row);
  }
  const summary = document.createElement('p');
  summary.className = 'hint';
  summary.textContent = 'Week ' + state.league.week + ' \u00B7 your rank: ' + state.league.yourRank + ' of ' + state.league.participants + '.';
  leagueNode.append(summary);
}

async function loadLeague() {
  try {
    state.league = await api('/api/v1/build/league');
    renderLeague();
  } catch (error) {
    console.error(error);
  }
}

async function loadLeaderboard() {
  if (!state.level) {
    return;
  }
  try {
    state.leaderboard = await api('/api/v1/build/leaderboard/' + encodeURIComponent(state.level.levelId));
    renderLeaderboard();
  } catch (error) {
    console.error(error);
  }
}

function renderPalette() {
  palette.replaceChildren();
  const stoneIds = Object.keys(STONES);
  for (const stoneId of stoneIds) {
    const left = state.result ? 0 : remaining(stoneId);
    const canUse = left > 0 || placements().some((placement) => placement.stoneId === stoneId);
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'stone';
    button.dataset.stone = stoneId;
    button.setAttribute('aria-pressed', String(state.selectedStone === stoneId));
    button.disabled = !canUse || Boolean(state.result) || Boolean(state.animation);
    button.setAttribute('aria-disabled', String(button.disabled));

    const emblem = document.createElement('span');
    emblem.className = 'emblem';
    emblem.dataset.stone = stoneId;
    emblem.textContent = STONES[stoneId].emblem;
    const meta = document.createElement('span');
    meta.className = 'meta';
    const name = document.createElement('span');
    name.textContent = stoneId;
    const role = document.createElement('small');
    role.textContent = STONES[stoneId].role;
    meta.append(name, role);
    const count = document.createElement('span');
    count.className = 'count';
    count.textContent = '\u00D7' + left;
    button.append(emblem, meta, count);
    button.addEventListener('click', () => {
      state.selectedStone = stoneId;
      setStatus(stoneId + ' selected. Pick a slot on the board.');
      renderPalette();
      renderSlots();
    });
    palette.append(button);
  }
}

function slotLabel(edge) {
  const tags = [];
  if (edge.gate) tags.push('gate');
  if (edge.hazard) tags.push('hazard');
  if (edge.branch) tags.push('branch');
  return tags.join(' \u00B7 ');
}

function selectSlot(slot) {
  state.selectedSlot = slot;
  const placement = placementOf(slot);
  if (state.selectedStone && !state.result && !state.animation) {
    void placeAt(slot, state.selectedStone);
    return;
  }
  setStatus(placement ? 'Slot ' + slot + ' holds ' + placement.stoneId + '.' : 'Slot ' + slot + ' is empty.');
  renderSlots();
  drawScene();
}

function renderSlots() {
  slots.replaceChildren();
  if (!state.level) {
    return;
  }
  for (const edge of [...state.level.edges].sort((a, b) => a.slot - b.slot)) {
    const placement = placementOf(edge.slot);
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'slot' + (placement ? ' filled' : '') + (edge.hazard ? ' hazard' : '');
    button.setAttribute('aria-pressed', String(state.selectedSlot === edge.slot));
    button.disabled = Boolean(state.animation);
    button.setAttribute('aria-label', 'Slot ' + edge.slot + (placement ? ', ' + placement.stoneId : ', empty') + (edge.gate ? ', gate' : '') + (edge.hazard ? ', hazard' : '') + (edge.branch ? ', branch' : ''));

    const number = document.createElement('strong');
    number.textContent = 'Slot ' + edge.slot;
    const name = document.createElement('span');
    name.className = 'stone-name';
    if (placement) {
      const emblem = document.createElement('span');
      emblem.className = 'emblem';
      emblem.dataset.stone = placement.stoneId;
      emblem.textContent = (STONES[placement.stoneId] || { emblem: '?' }).emblem;
      name.append(emblem, document.createTextNode(placement.stoneId));
    } else {
      name.textContent = 'Empty';
    }
    const tags = slotLabel(edge);
    const badge = document.createElement('span');
    badge.className = 'badge';
    badge.textContent = tags;
    button.append(number, name, badge);
    button.addEventListener('click', () => selectSlot(edge.slot));
    slots.append(button);
  }
}

function renderHud(score = 0, gems = 0, stars = 0) {
  const total = state.level ? state.level.stoneBudget : 0;
  const used = placements().length;
  document.getElementById('hud-score').textContent = String(score);
  document.getElementById('hud-gems').textContent = String(gems);
  document.getElementById('hud-stones').textContent = used + ' / ' + total;
  document.getElementById('hud-crowns').textContent = String(state.world && state.world.crowns ? state.world.crowns : 0);
  const starsLabel = '\u2605'.repeat(stars) + '\u2606'.repeat(3 - stars);
  const starsNode = document.getElementById('hud-stars');
  starsNode.textContent = starsLabel;
  starsNode.setAttribute('aria-label', stars + ' of 3 stars');
  const label = state.level
    ? state.level.displayName + ': ' + used + ' of ' + total + ' stones placed.'
    : 'Build board.';
  canvas.setAttribute('aria-label', label);
}

function renderControls() {
  const commits = Boolean(state.result);
  levelSelect.disabled = Boolean(state.animation) || Boolean(state.session && state.session.placements.length > 0 && !commits);
  toppleButton.disabled = commits || Boolean(state.animation) || placements().length === 0;
  removeButton.disabled = commits || Boolean(state.animation) || !state.selectedSlot || !placementOf(state.selectedSlot);
  replayButton.disabled = !commits || Boolean(state.animation);
  newRunButton.disabled = !commits || Boolean(state.animation);
  const next = nextLevel();
  nextButton.disabled = !commits || Boolean(state.animation) || next === null;
  nextButton.textContent = next ? 'Next: ' + next.displayName : 'Next level';
  const daily = state.world && state.world.daily;
  dailyButton.disabled = !daily || !daily.available || Boolean(state.animation);
  dailyButton.textContent = daily && daily.claimedToday
    ? 'Daily claimed'
    : daily && daily.available
      ? 'Daily +' + daily.nextReward
      : 'Daily';
  renderAds();
}

function renderResult(result) {
  if (!result) {
    resultBox.hidden = true;
    return;
  }
  resultBox.hidden = false;
  const status = result.status === 'toppled' ? 'Toppled' : 'Stalled';
  resultLine.textContent = status + ' \u00B7 score ' + result.score + ' \u00B7 ' + result.gems + ' gem' + (result.gems === 1 ? '' : 's') + ' \u00B7 ' + '\u2605'.repeat(result.stars) + '\u2606'.repeat(3 - result.stars);
  resultGoals.textContent = result.allToppled
    ? 'Every main-path stone toppled. Best stars: ' + result.stars + ' / 3.'
    : result.stalls && result.stalls.length
      ? 'Stopped at ' + result.stalls[0].nodeId + ' (' + result.stalls[0].reason + ').'
      : 'The chain did not finish.';
  if (state.chestNotice) {
    resultGoals.textContent += ' ' + state.chestNotice;
  }
  resultHash.textContent = 'hash ' + result.hash;
}

async function refreshWorld() {
  try {
    state.world = await api('/api/v1/build/world');
    if (state.world && typeof state.world.stars === 'number') {
      progressLine.textContent = state.world.stars + ' of ' + state.world.maxStars + ' stars';
    }
    renderLevelOptions();
    renderChests();
    renderShop();
    renderPass();
    renderWeekly();
    renderCollection();
    renderRival();
    renderControls();
    document.body.dataset.boardTheme = state.world.equippedTheme || '';
    await loadLeague();
    drawScene();
  } catch (error) {
    fail(error);
  }
}

function nextLevel() {
  if (!state.level || !state.world) {
    return null;
  }
  const all = state.world.worlds.flatMap((world) => world.levels);
  const index = all.findIndex((level) => level.levelId === state.level.levelId);
  return index >= 0 && index + 1 < all.length && all[index + 1].unlocked ? all[index + 1] : null;
}

function renderLevelOptions() {
  const previous = state.level ? state.level.levelId : levelSelect.value;
  levelSelect.replaceChildren();
  if (!state.world) {
    return;
  }
  let firstOpen = '';
  for (const world of state.world.worlds) {
    for (const level of world.levels) {
      const option = document.createElement('option');
      option.value = level.levelId;
      const stars = '\u2605'.repeat(level.stars || 0);
      option.textContent = level.displayName + (stars ? ' \u00B7 ' + stars : '') + (level.unlocked ? '' : ' (locked)');
      option.disabled = !level.unlocked;
      if (level.unlocked && !firstOpen) {
        firstOpen = level.levelId;
      }
      levelSelect.append(option);
    }
  }
  const target = [...levelSelect.options].find((option) => option.value === previous && !option.disabled);
  levelSelect.value = target ? previous : firstOpen;
}

async function placeAt(slot, stoneId) {
  if (!state.level || !state.session || state.result || state.animation) {
    return;
  }
  const body = {
    expectedRevision: state.session.revision,
    levelId: state.level.levelId,
    slot,
    stoneId,
    orientation: 'forward',
  };
  try {
    state.session = await api('/api/v1/build/place', jsonBody(body));
    state.selectedSlot = slot;
    setStatus('Placed ' + stoneId + ' on slot ' + slot + '.', 'good');
    refresh();
  } catch (error) {
    if (error.status === 409) {
      await refreshSession();
      setStatus(error.message + ' The board was refreshed.', 'error');
      return;
    }
    fail(error);
  }
}

async function removeAt() {
  if (!state.session || state.result || state.animation || state.selectedSlot === null) {
    return;
  }
  try {
    state.session = await api('/api/v1/build/place', jsonBody({
      expectedRevision: state.session.revision,
      levelId: state.level.levelId,
      slot: state.selectedSlot,
      remove: true,
    }));
    setStatus('Removed the stone from slot ' + state.selectedSlot + '.', 'good');
    refresh();
  } catch (error) {
    if (error.status === 409) {
      await refreshSession();
    }
    fail(error);
  }
}

function eventFalls(event) {
  return event.effect.startsWith('ability:') || event.effect === 'fire-fall';
}

function startAnimation(result) {
  state.resting = new Set();
  state.animation = {
    result,
    startedAt: 0,
    duration: 0,
    applied: new Set(),
    fallen: new Set(),
    fall: new Map(),
    flash: new Set(),
    score: 0,
    gems: 0,
  };
  const events = result.events || [];
  const end = events.reduce((latest, event) => Math.max(latest, event.timeMs), 0) + 600;
  state.animation.duration = Math.max(600, end);
  state.animation.startedAt = performance.now();
  state.animation.events = events;
  if (reduceMotion.matches) {
    finishAnimation();
    return;
  }
  state.animation.startedAt = performance.now();
  requestAnimationFrame(tickAnimation);
}

function applyEvents(elapsed) {
  const animation = state.animation;
  if (!animation) {
    return;
  }
  const events = animation.events;
  for (let index = 0; index < events.length; index++) {
    if (animation.applied.has(index)) {
      continue;
    }
    const event = events[index];
    if (elapsed < event.timeMs) {
      continue;
    }
    animation.applied.add(index);
    animation.score += event.scoreDelta;
    if (event.effect === 'ability:Gem' || event.effect === 'mystery-gem') {
      animation.gems += 1;
    }
    if (eventFalls(event) && state.level.gemSlots.includes(event.slot)) {
      animation.gems += 1;
    }
    if (eventFalls(event)) {
      animation.fallen.add(event.slot);
      animation.fall.set(event.slot, 0);
      animation.flash.delete(event.slot);
    } else if (event.effect === 'chain-replay' || event.effect === 'fire-ignite' || event.effect === 'mystery-score' || event.effect === 'mystery-gem' || event.effect === 'shield-absorb' || event.effect === 'key-unlock') {
      animation.flash.add(event.slot);
    }
  }
  for (const slot of animation.fallen) {
    const born = animation.fall.get(slot) || 0;
    if (born < 1) {
      animation.fall.set(slot, Math.min(1, born + 0.12));
    }
  }
  renderHud(animation.score, animation.gems, 0);
}

function tickAnimation(now) {
  if (!state.animation) {
    return;
  }
  const elapsed = now - state.animation.startedAt;
  applyEvents(elapsed);
  drawScene();
  if (elapsed < state.animation.duration) {
    requestAnimationFrame(tickAnimation);
  } else {
    finishAnimation();
  }
}

function finishAnimation() {
  const animation = state.animation;
  if (!animation) {
    return;
  }
  const result = animation.result;
  state.resting = new Set(animation.fallen);
  state.animation = null;
  renderHud(result.score, result.gems, result.stars);
  drawScene();
  renderControls();
  setStatus(result.status === 'toppled' ? 'Toppled! Score ' + result.score + ', ' + result.stars + ' stars.' : 'The chain stalled. Try a Wild, Key or Shield.', result.status === 'toppled' ? 'good' : 'error');
}

async function topple() {
  if (!state.session || state.result || state.animation) {
    return;
  }
  try {
    const response = await api('/api/v1/build/topple', jsonBody({
      expectedRevision: state.session.revision,
      levelId: state.level.levelId,
    }));
    state.result = response.result;
    state.session = null;
    state.selectedStone = null;
    state.selectedSlot = null;
    const notices = [];
    if (response.chestsOpened && response.chestsOpened.length) {
      notices.push('Star chest: +' + response.crownsAwarded + ' crowns.');
    }
    if (response.newStones && response.newStones.length) {
      notices.push('New stones: ' + response.newStones.join(', ') + '.');
    }
    if (response.collectionBonusCrowns) {
      notices.push('Collection complete: +' + response.collectionBonusCrowns + ' crowns.');
    }
    if (response.rivalWon) {
      notices.push('Rival beaten: +' + response.rivalReward + ' crowns.');
    }
    state.chestNotice = notices.join(' ');
    renderResult(response.result);
    await refreshWorld();
    await loadLeaderboard();
    renderPalette();
    renderSlots();
    renderControls();
    renderHud(0, 0, 0);
    drawScene();
    setStatus('Toppling\u2026', 'good');
    startAnimation(response.result);
  } catch (error) {
    fail(error);
  }
}

function replay() {
  if (!state.result) {
    return;
  }
  state.animation = null;
  state.resting = new Set();
  state.selectedStone = null;
  state.selectedSlot = null;
  renderHud(0, 0, 0);
  renderControls();
  renderResult(state.result);
  setStatus('Replaying the server timeline\u2026');
  startAnimation(state.result);
}

async function refreshSession() {
  if (!state.level) {
    return;
  }
  try {
    state.session = await api('/api/v1/build/session/' + encodeURIComponent(state.level.levelId));
    refresh();
  } catch (error) {
    fail(error);
  }
}

function refresh() {
  renderPalette();
  renderSlots();
  renderControls();
  renderResult(state.result);
  renderHud(state.result ? state.result.score : 0, state.result ? state.result.gems : 0, state.result ? state.result.stars : 0);
  drawScene();
}

async function loadLevel(levelId) {
  if (!levelId) {
    return;
  }
  state.result = null;
  state.animation = null;
  state.resting = new Set();
  state.chestNotice = '';
  state.selectedStone = null;
  state.selectedSlot = null;
  state.level = await api('/api/v1/build/levels/' + encodeURIComponent(levelId));
  state.session = await api('/api/v1/build/session/' + encodeURIComponent(levelId));
  projectLayout();
  refresh();
  renderRival();
  await loadLeaderboard();
  await loadLeague();
  if (state.session.placements.length > 0) {
    setStatus('Resumed your build at revision ' + state.session.revision + '.');
  } else {
    setStatus('Pick a stone, then a slot. ' + state.level.displayName + ' grants ' + state.level.stoneBudget + ' stones.');
  }
}

async function newRun() {
  state.result = null;
  state.animation = null;
  state.resting = new Set();
  state.chestNotice = '';
  state.selectedStone = null;
  state.selectedSlot = null;
  await refreshSession();
  setStatus('New run. Pick a stone, then a slot.');
}

canvas.addEventListener('click', (event) => {
  if (!state.level || !state.project) {
    return;
  }
  const rect = canvas.getBoundingClientRect();
  const scaleX = WIDTH / rect.width;
  const scaleY = HEIGHT / rect.height;
  const x = (event.clientX - rect.left) * scaleX;
  const y = (event.clientY - rect.top) * scaleY;
  let best = null;
  let bestDistance = 42;
  for (const edge of state.level.edges) {
    const { from, to } = edgePoints(edge);
    const mx = (from.x + to.x) / 2;
    const my = (from.y + to.y) / 2;
    const distance = Math.hypot(x - mx, y - my);
    if (distance < bestDistance) {
      bestDistance = distance;
      best = edge.slot;
    }
  }
  if (best !== null) {
    selectSlot(best);
  }
});

async function claimDaily() {
  try {
    const response = await api('/api/v1/build/daily/claim', jsonBody({ expectedRevision: 0 }));
    await refreshWorld();
    setStatus('Daily chest: +' + response.crownsAwarded + ' crowns. Streak ' + response.streak + '.', 'good');
  } catch (error) {
    fail(error);
  }
}

removeButton.addEventListener('click', () => { void removeAt(); });
toppleButton.addEventListener('click', () => { void topple(); });
replayButton.addEventListener('click', replay);
newRunButton.addEventListener('click', () => { void newRun(); });
nextButton.addEventListener('click', () => {
  const next = nextLevel();
  if (next) {
    void loadLevel(next.levelId).catch(fail);
  }
});
dailyButton.addEventListener('click', () => { void claimDaily(); });
adButton.addEventListener('click', () => { void watchAd(); });
levelSelect.addEventListener('change', () => {
  void loadLevel(levelSelect.value).catch(fail);
});
reduceMotion.addEventListener('change', (event) => {
  if (event.matches && state.animation) {
    finishAnimation();
  }
});

(async function boot() {
  try {
    const dpr = Math.min(2, window.devicePixelRatio || 1);
    canvas.width = WIDTH * dpr;
    canvas.height = HEIGHT * dpr;
    ctx.scale(dpr, dpr);
    state.world = await api('/api/v1/build/world');
    if (typeof state.world.stars === 'number') {
      progressLine.textContent = state.world.stars + ' of ' + state.world.maxStars + ' stars';
    }
    renderLevelOptions();
    renderChests();
    renderShop();
    renderPass();
    renderWeekly();
    renderCollection();
    document.body.dataset.boardTheme = state.world.equippedTheme || '';
    const first = state.world.worlds[0] && state.world.worlds[0].levels[0];
    if (!first) {
      setStatus('No build levels are installed.', 'error');
      return;
    }
    levelSelect.value = first.levelId;
    await loadLevel(first.levelId);
  } catch (error) {
    fail(error);
  }
})();
