// Dev sandbox panel, served only by a server started with --dev (run-dev-server.cmd).
// It edits a draft of the dev config, shows the exact odds the server computes for that draft,
// simulates the draft with the real rules, and applies it to the sandbox. The real game config and
// player are never touched from here. On-screen TOPPLE lengths come from the game's own cue builder
// and visual theme, so they are what the game will actually play.

import { buildToppleScript } from '/js/presentation/cues.js';
import { componentNames } from '/js/presentation/effects.js';
import { FALLBACK_THEME_SOURCE, normalizeTheme } from '/js/presentation/theme.js';

const THEME_URL = '/visual/theme.default.json';
const TIMEOUT_MS = 20000;
// The incentive simulation plays up to 5,000 cycles x 5 strategies with the real rules on the server.
const INCENTIVE_TIMEOUT_MS = 180000;
const ANALYZE_DELAY_MS = 250;
const RARITIES = ['Common', 'Uncommon', 'Rare', 'Epic'];

const byId = (id) => document.getElementById(id);
const ui = {
  hudTurns: byId('hud-turns'),
  hudSequence: byId('hud-sequence'),
  hudWallet: byId('hud-wallet'),
  configFile: byId('config-file'),
  fileBanner: byId('file-banner'),
  fileBannerText: byId('file-banner-text'),
  loadFile: byId('load-file'),
  draftBadge: byId('draft-badge'),
  oddsNote: byId('odds-note'),
  stoneTable: byId('stone-table'),
  outcomeTable: byId('outcome-table'),
  expectedTable: byId('expected-table'),
  turnEconomy: byId('turn-economy'),
  lengthTable: byId('length-table'),
  lengthNote: byId('length-note'),
  comboOdds: byId('combo-odds'),
  comboTable: byId('combo-table'),
  comboNote: byId('combo-note'),
  levelOdds: byId('level-odds'),
  levelTable: byId('level-table'),
  levelNote: byId('level-note'),
  paramGroups: byId('param-groups'),
  issues: byId('issues'),
  apply: byId('apply'),
  discard: byId('discard'),
  loadProduction: byId('load-production'),
  rawJson: byId('raw-json'),
  useJson: byId('use-json'),
  simTopples: byId('sim-topples'),
  simStones: byId('sim-stones'),
  simSeed: byId('sim-seed'),
  simLevel: byId('sim-level'),
  runSim: byId('run-sim'),
  simResults: byId('sim-results'),
  incentiveCycles: byId('incentive-cycles'),
  incentiveSeed: byId('incentive-seed'),
  incentiveLevel: byId('incentive-level'),
  runIncentive: byId('run-incentive'),
  incentiveResults: byId('incentive-results'),
  playerSummary: byId('player-summary'),
  refill: byId('refill'),
  placeCount: byId('place-count'),
  placeMany: byId('place-many'),
  resetPlayer: byId('reset-player'),
  progressShortcuts: byId('progress-shortcuts'),
  chargeAmount: byId('charge-amount'),
  grantCharge: byId('grant-charge'),
  setLevelValue: byId('set-level-value'),
  setLevel: byId('set-level'),
  legacyItem: byId('legacy-item'),
  giveLegacy: byId('give-legacy'),
  newTarget: byId('new-target'),
  status: byId('status'),
};

const state = {
  server: null, // last GET /api/v1/dev/state
  running: null, // config the sandbox plays with
  draft: null, // edited copy of the config
  analysis: null, // server analysis of the draft (last valid one)
  issues: [],
  draftValid: true,
  busy: false,
  analyzeTimer: 0,
  analyzeSeq: 0,
  timing: null, // browser-side animation timing from the visual theme
};

// ---- Helpers ---------------------------------------------------------------------------------

// With --auth dev-users (ADR-0013) the panel acts on the player this tab chose on the game page.
function devUserHeader() {
  try {
    const name = sessionStorage.getItem('dominoRush.devUser');
    return typeof name === 'string' && /^[a-z0-9_-]{1,32}$/.test(name) ? { 'X-Dev-User': name } : {};
  } catch {
    return {};
  }
}

async function call(method, path, body, timeoutMs = TIMEOUT_MS) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  const headers = { Accept: 'application/json', ...devUserHeader() };
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }
  let response;
  try {
    response = await fetch(path, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
      cache: 'no-store',
      credentials: 'same-origin',
      signal: controller.signal,
    });
  } catch (error) {
    clearTimeout(timer);
    throw new Error(error && error.name === 'AbortError'
      ? 'The dev server did not answer in time.'
      : 'The dev server is unreachable. Is run-dev-server still running?');
  }
  try {
    let data = null;
    try {
      data = await response.json();
    } catch {
      data = null;
    }
    if (!response.ok) {
      const error = (data && data.error) || {};
      const failure = new Error(error.message || `HTTP ${response.status}`);
      failure.status = response.status;
      failure.details = error.details || null;
      throw failure;
    }
    return data;
  } finally {
    clearTimeout(timer);
  }
}

function el(tag, props = {}, children = []) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (value === undefined || value === null) {
      continue;
    }
    if (key === 'text') {
      node.textContent = value;
    } else if (key in node) {
      node[key] = value;
    } else {
      node.setAttribute(key, value);
    }
  }
  for (const child of [].concat(children)) {
    if (child !== null && child !== undefined && child !== false) {
      node.append(child instanceof Node ? child : document.createTextNode(String(child)));
    }
  }
  return node;
}

const td = (text, className) => el('td', { className, text });

function table(target, headers, rows, caption) {
  const head = el('thead', {}, el('tr', {}, headers.map((h) => {
    const header = typeof h === 'string' ? { label: h } : h;
    return el('th', { className: header.num ? 'num' : undefined, title: header.title, text: header.label });
  })));
  const label = caption || captionFor(target);
  const cap = el('caption', { className: 'visually-hidden', text: label });
  target.replaceChildren(cap, head, el('tbody', {}, rows));
}

/** Every table needs a caption; the section heading is the name of the table it holds. */
function captionFor(target) {
  const section = target.closest('section');
  const heading = section && section.querySelector('h2, h3');
  const text = heading ? heading.textContent.replace(/\s+/g, ' ').trim() : '';
  return text || 'Dev sandbox table';
}

const clone = (value) => JSON.parse(JSON.stringify(value));
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
const isDirty = () => state.draft !== null && state.running !== null && !same(state.draft, state.running);

/** Phase 4 content: levels, Charge, Perfect targets or Legacy items. */
const hasProgression = (config) => Boolean(config && (config.perfectTopple || config.legacy
  || (config.progression && (config.progression.charge || (config.progression.levels || []).length > 0))));

function getPath(source, path) {
  return path.split('.').reduce((node, key) => (node === null || node === undefined ? undefined : node[key]), source);
}

function setPath(target, path, value) {
  const keys = path.split('.');
  let node = target;
  for (let i = 0; i < keys.length - 1; i += 1) {
    node = node[keys[i]];
  }
  node[keys[keys.length - 1]] = value;
}

/** "$.stones[0].weight" (schema) and "stones[0].weight" (rules) both become "stones.0.weight". */
const normalizePath = (path) => String(path).replace(/^\$\.?/, '').replace(/\[(\d+)\]/g, '.$1');

function formatNumber(value, digits = 2) {
  return Number.isFinite(value)
    ? Number(value.toFixed(digits)).toLocaleString('en-US', { maximumFractionDigits: digits })
    : '-';
}

function pct(p) {
  if (!Number.isFinite(p)) {
    return '-';
  }
  // Sums of exact fractions can land a hair below 1 in floating point.
  if (p >= 1 - 1e-15) {
    return '100%';
  }
  if (p > 0.9999) {
    return '>99.99%';
  }
  const value = p * 100;
  return `${value === 0 ? '0' : value < 0.1 ? value.toFixed(3) : value < 10 ? value.toFixed(2) : value.toFixed(1)}%`;
}

const oneIn = (p) => (p > 0 ? `1 in ${formatNumber(1 / p, p > 0.5 ? 2 : 1)}` : '-');

function formatSeconds(total) {
  const s = Math.round(total);
  if (!Number.isFinite(s)) {
    return '-';
  }
  if (s < 60) {
    return `${s} s`;
  }
  const days = Math.floor(s / 86400);
  const hours = Math.floor((s % 86400) / 3600);
  const minutes = Math.floor((s % 3600) / 60);
  const seconds = s % 60;
  return [days && `${days} d`, hours && `${hours} h`, minutes && `${minutes} min`, seconds && !days && `${seconds} s`]
    .filter(Boolean).join(' ');
}

const formatMs = (ms) => (ms >= 1000 ? `${formatNumber(ms / 1000, 2)} s` : `${Math.round(ms)} ms`);

function rewardName(type) {
  const types = (state.draft && state.draft.rewardTypes) || (state.running && state.running.rewardTypes) || [];
  const found = types.find((t) => t.id === type);
  return found ? found.displayName : type;
}

const formatRewards = (list) => list.map((r) => `${formatNumber(r.amount)} ${rewardName(r.rewardType)}`).join(' + ');

function stoneToken(stoneId) {
  const stone = state.draft && (state.draft.stones || []).find((s) => s.id === stoneId);
  return stone ? stone.visualToken : '';
}

const dot = (stoneId) => el('span', { className: `dev-dot ${stoneToken(stoneId)}`, 'aria-hidden': 'true' });

function setStatus(text) {
  ui.status.textContent = text;
}

function readNumber(input) {
  const text = input.value.trim();
  return text === '' ? null : Number(text);
}

// ---- Server state ------------------------------------------------------------------------------

async function loadState({ keepDraft = false } = {}) {
  const server = await call('GET', '/api/v1/dev/state');
  const draftWasClean = !isDirty();
  state.server = server;
  state.running = server.config;
  ui.configFile.textContent = server.configFile;
  renderPlayer(server.player);
  renderShortcuts();
  renderFileBanner(server);
  if (!keepDraft || state.draft === null || draftWasClean) {
    state.draft = clone(server.config);
    state.analysis = server.analysis;
    state.issues = [];
    state.draftValid = true;
    renderForm();
    syncRawJson(true);
    renderIssues();
  }
  renderAnalysis();
  updateButtons();
}

function renderPlayer(player) {
  const wallet = player.turnWallet;
  const balances = player.wallet.map((b) => `${formatNumber(b.amount, 0)} ${rewardName(b.rewardType)}`).join(' / ');
  ui.hudTurns.textContent = `${wallet.current} / ${wallet.capacity}`;
  ui.hudSequence.textContent = `${player.sequenceLength} stone${player.sequenceLength === 1 ? '' : 's'}`;
  ui.hudWallet.textContent = balances;
  const next = wallet.nextTurnAt ? `next turn at ${new Date(wallet.nextTurnAt).toLocaleTimeString()}` : 'turn wallet full';
  ui.playerSummary.textContent = `Dev player: ${wallet.current} of ${wallet.capacity} turns (${next}, one turn every `
    + `${formatSeconds(wallet.regenerationIntervalSeconds)}), sequence of ${player.sequenceLength} stones, wallet ${balances}, `
    + `${player.toppleCount} topple(s) since the last restart. Config '${player.configVersion}', revision ${player.revision}.`
    + progressionText(player.progression);
}

/** Phase 4 part of the dev player summary. */
function progressionText(p) {
  if (!p) {
    return '';
  }
  const parts = [`Level ${p.level}`, `${formatNumber(p.charge, 0)} Charge (lifetime ${formatNumber(p.lifetimeCharge, 0)})`];
  if (p.multiplierBonusBasisPoints > 0 || p.multiplierMaxBonusBasisPoints > 0) {
    parts.push(`multiplier x${(1 + p.multiplierBonusBasisPoints / 10000).toFixed(2)}`);
  }
  if (p.perfectTarget) {
    parts.push(`Perfect target "${p.perfectTarget.description}" (${p.perfectClaims} claimed)`);
  }
  if (p.inventory.length > 0) {
    parts.push(`Legacy ${p.inventory.map((i) => `${i.displayName} ${i.rank}/${i.maxRank}${i.equipped ? ' (equipped)' : ''}`).join(', ')}`);
  }
  if (p.frozenBank.length > 0) {
    parts.push(`Freeze bank ${formatRewards(p.frozenBank)}`);
  }
  return ` ${parts.join(', ')}.`;
}

/** The progression shortcuts work on the applied (running) config: its levels and Legacy items. */
function renderShortcuts() {
  const running = state.running || {};
  ui.progressShortcuts.hidden = !hasProgression(running);
  const items = (running.legacy && running.legacy.items) || [];
  const selected = ui.legacyItem.value;
  ui.legacyItem.replaceChildren(...items.map((item) => el('option', { value: item.id, text: item.displayName || item.id, selected: item.id === selected })));
  const progression = running.progression || {};
  const levels = (progression.levels || []).map((l) => l.level);
  ui.setLevelValue.min = String(progression.startingLevel || 1);
  // Endless levels (ADR-0015): any level above the start can be tested.
  if (progression.levelCurve) {
    ui.setLevelValue.removeAttribute('max');
  } else {
    ui.setLevelValue.max = String(Math.max(progression.startingLevel || 1, ...levels));
  }
}

function renderFileBanner(server) {
  const issues = server.fileIssues || [];
  let text = '';
  if (server.fileStatus === 'ChangedOnDisk') {
    text = issues.length
      ? `The config file was edited on disk and has ${issues.length} problem(s), first: ${normalizePath(issues[0].path)} ${issues[0].message}`
      : 'The config file was edited on disk after the server loaded it. Load it into the editor, then Apply.';
  } else if (server.fileStatus === 'Missing') {
    text = 'The config file is missing on disk. Apply writes it again; a restart creates it from production values.';
  } else if (server.fileStatus === 'Unreadable') {
    text = 'The config file could not be read right now.';
  }
  ui.fileBanner.hidden = text === '';
  ui.fileBannerText.textContent = text;
  ui.loadFile.hidden = !(server.fileStatus === 'ChangedOnDisk' && server.fileConfig);
}

// ---- Draft and analysis ----------------------------------------------------------------------

function draftChanged() {
  syncRawJson();
  ui.draftBadge.hidden = !isDirty();
  updateButtons();
  clearTimeout(state.analyzeTimer);
  state.analyzeTimer = setTimeout(analyzeDraft, ANALYZE_DELAY_MS);
}

async function analyzeDraft() {
  const sequence = ++state.analyzeSeq;
  try {
    const result = await call('POST', '/api/v1/dev/analyze', { config: state.draft });
    if (sequence !== state.analyzeSeq) {
      return; // a newer draft is already on its way
    }
    state.issues = result.issues || [];
    state.draftValid = result.isValid;
    if (result.analysis) {
      state.analysis = result.analysis;
    }
    renderIssues();
    renderAnalysis();
    updateButtons();
  } catch (error) {
    if (sequence === state.analyzeSeq) {
      setStatus(`Analysis failed: ${error.message}`);
    }
  }
}

function syncRawJson(force = false) {
  if (state.draft && (force || document.activeElement !== ui.rawJson)) {
    ui.rawJson.value = JSON.stringify(state.draft, null, 2);
  }
}

function replaceDraft(config, message) {
  state.draft = clone(config);
  renderForm();
  draftChanged();
  setStatus(message);
}

function renderIssues() {
  ui.issues.replaceChildren(...state.issues.map((issue) => el('li', { text: `${normalizePath(issue.path) || 'config'}: ${issue.message}` })));
  for (const input of ui.paramGroups.querySelectorAll('[data-path], [data-issue-path]')) {
    const path = input.dataset.issuePath || input.dataset.path;
    const issue = state.issues.find((i) => {
      const p = normalizePath(i.path);
      return p === path || p.startsWith(`${path}.`);
    });
    input.classList.toggle('invalid', Boolean(issue));
    input.title = issue ? issue.message : input.dataset.baseTitle || '';
  }
}

function updateButtons() {
  const dirty = isDirty();
  ui.apply.disabled = state.busy || !dirty || !state.draftValid;
  ui.discard.disabled = state.busy || !dirty;
  ui.loadProduction.disabled = state.busy || !state.server;
  ui.useJson.disabled = state.busy;
  ui.runSim.disabled = state.busy || !state.draftValid;
  ui.runIncentive.disabled = state.busy || !state.draftValid;
  for (const button of [ui.refill, ui.placeMany, ui.resetPlayer, ui.grantCharge, ui.setLevel, ui.newTarget]) {
    button.disabled = state.busy || !state.server;
  }
  ui.giveLegacy.disabled = state.busy || !state.server || ui.legacyItem.options.length === 0;
}

// ---- Odds tables -------------------------------------------------------------------------------

function renderAnalysis() {
  ui.draftBadge.hidden = !isDirty();
  const analysis = state.analysis;
  if (!analysis) {
    return;
  }
  const eligible = analysis.stones.filter((s) => s.eligible);
  ui.oddsNote.classList.toggle('dev-warning', !state.draftValid);
  ui.oddsNote.textContent = state.draftValid
    ? `${isDirty() ? 'Draft values, not applied yet.' : 'Applied values.'} At level ${analysis.playerLevel} each PLACE draws one of `
      + `${eligible.length} stone type(s); chance = weight / ${analysis.totalEligibleWeight} (sum of the weights that can be drawn).`
    : 'The draft has errors (see Parameters); the tables still show the last valid values.';
  renderStoneTable(analysis);
  renderOutcomeTable(analysis);
  renderExpected(analysis);
  renderTurns(analysis);
  renderLengths(analysis);
  renderCombos(analysis);
  renderLevels(analysis);
  updateLiveCells(state.draftValid ? analysis : null);
}

function renderStoneTable(analysis) {
  const rows = analysis.stones.map((s) => {
    const definition = (state.draft.stones || []).find((d) => d.id === s.id);
    const wild = definition && definition.abilityId === 'WildMatch' ? ['counts as any type in combos'] : [];
    const gives = s.mysteryPoolId
      ? [...(s.guaranteedRewards.length ? [formatRewards(s.guaranteedRewards)] : []), 'Mystery surprise', ...wild].join(' + ')
      : [formatRewards(s.guaranteedRewards), ...wild].filter(Boolean).join(' + ');
    return el('tr', { className: s.eligible ? undefined : 'muted', title: s.ineligibleReason || undefined }, [
      el('td', { className: 'nowrap' }, [dot(s.id), s.displayName]),
      td(String(s.weight), 'num'),
      td(s.eligible ? pct(s.probability) : s.ineligibleReason, 'num'),
      el('td', { className: 'meter-cell' }, el('meter', { min: 0, max: 1, value: s.probability })),
      td(s.eligible ? oneIn(s.probability) : '-', 'num'),
      td(gives),
    ]);
  });
  table(ui.stoneTable, ['Stone', { label: 'Weight', num: true }, { label: 'Chance', num: true }, '', { label: 'Odds', num: true }, 'Gives'], rows);
}

function averageText(outcome) {
  const totals = new Map();
  for (const reward of outcome.guaranteed) {
    totals.set(reward.rewardType, (totals.get(reward.rewardType) || 0) + reward.amount);
  }
  if (outcome.bonus) {
    totals.set(outcome.bonus.rewardType, (totals.get(outcome.bonus.rewardType) || 0) + outcome.bonus.average);
  }
  return Array.from(totals, ([type, amount]) => `${formatNumber(amount)} ${rewardName(type)}`).join(' + ');
}

function renderOutcomeTable(analysis) {
  const rows = analysis.placeOutcomes.map((o) => {
    const stone = analysis.stones.find((s) => s.id === o.stoneId);
    const name = stone ? stone.displayName : o.stoneId;
    const parts = o.guaranteed.length ? [formatRewards(o.guaranteed)] : [];
    if (o.bonus) {
      const range = o.bonus.minimum === o.bonus.maximum ? `${o.bonus.minimum}` : `${o.bonus.minimum}-${o.bonus.maximum}`;
      parts.push(`${range} ${rewardName(o.bonus.rewardType)}`);
    }
    return el('tr', {}, [
      el('td', {}, [dot(o.stoneId), o.mysteryOutcomeId ? `${name}: ${o.mysteryOutcomeId}` : name]),
      td(pct(o.probability), 'num'),
      td(oneIn(o.probability), 'num'),
      td(parts.join(' + ')),
      td(averageText(o)),
    ]);
  });
  const total = analysis.placeOutcomes.reduce((sum, o) => sum + o.probability, 0);
  rows.push(el('tr', { className: 'muted' }, [td('All results'), td(pct(total), 'num'), td(''), td(''), td('')]));
  table(ui.outcomeTable, ['Result', { label: 'Chance', num: true }, { label: 'Odds', num: true }, 'You get', 'Average'], rows);
}

function renderExpected(analysis) {
  const turns = analysis.turns;
  const rows = analysis.expectedPerPlace.map((e) => el('tr', {}, [
    td(rewardName(e.rewardType)),
    td(formatNumber(e.guaranteed, 3), 'num'),
    td(formatNumber(e.bonus, 3), 'num'),
    td(formatNumber(e.total, 3), 'num'),
    td(formatNumber(e.total * turns.startingCapacity, 1), 'num'),
    td(formatNumber(e.total * turns.turnsPerHour, 1), 'num'),
    td(formatNumber(e.total * turns.turnsPerDay, 0), 'num'),
  ]));
  table(ui.expectedTable, [
    'Reward',
    { label: 'Fixed per PLACE', num: true },
    { label: 'Mystery per PLACE', num: true },
    { label: 'Total per PLACE', num: true },
    { label: `Full wallet (${turns.startingCapacity} turns)`, num: true },
    { label: 'Per hour', num: true, title: 'Turns regenerated in one hour, all placed and toppled' },
    { label: 'Per day', num: true, title: 'Turns regenerated in one day, all placed and toppled' },
  ], rows);
}

function renderTurns(analysis) {
  const t = analysis.turns;
  ui.turnEconomy.textContent = `One new turn (= one stone) every ${formatSeconds(t.regenerationIntervalSeconds)}: `
    + `${formatNumber(t.turnsPerHour)} turns per hour, ${formatNumber(t.turnsPerDay, 0)} per day. A fresh player starts with `
    + `${t.startingTurns} of ${t.startingCapacity} turns; refilling ${t.startingCapacity} turns from empty takes `
    + `${formatSeconds(t.secondsToRefillFromEmpty)}. Capacity ceiling for upgrades: ${t.maxCapacity === null ? 'unlimited' : t.maxCapacity}.`;
}

/** A run shaped like the server timeline (fall every interval, reward rewardDelay later) for timing only. */
function syntheticRun(row, animation) {
  const stones = [];
  const ledger = [];
  const events = [];
  for (let i = 0; i < row.length; i += 1) {
    const instanceId = `timing.${i}`;
    const entryId = `timing-entry.${i}`;
    const atMs = i * row.stoneIntervalMs;
    stones.push({ instanceId, definitionId: 'Timing', position: i, rarity: 'Common', visualToken: 'stone-gold', isMystery: false, guaranteedRewards: [] });
    ledger.push({ entryId, rewardType: 'Coins', amount: 1, sourceType: 'Stone', sourceId: instanceId, ruleId: 'timing', isGuaranteed: true });
    events.push({ sequence: events.length, atMs, kind: 'StoneFall', stoneInstanceId: instanceId, position: i });
    events.push({ sequence: events.length, atMs: atMs + animation.rewardDelayMs, kind: 'Reward', stoneInstanceId: instanceId, position: i, entryId, rewardType: 'Coins', amount: 1 });
  }
  return {
    runId: 'dev-timing',
    stones,
    ledger,
    timeline: { timelineVersion: 1, normalDurationMs: row.timelineNormalMs, stoneIntervalMs: row.stoneIntervalMs, fallDurationMs: animation.fallDurationMs, events },
    wallet: [],
  };
}

function screenDurations(row, animation) {
  if (!state.timing) {
    return null;
  }
  try {
    const run = syntheticRun(row, animation);
    const options = (mode) => ({ mode, fastSpeedFactor: animation.fastSpeedFactor, timing: state.timing });
    return {
      normal: buildToppleScript(run, options('Normal')).durationMs,
      fast: buildToppleScript(run, options('Fast')).durationMs,
    };
  } catch (error) {
    console.warn('Could not time a synthetic run.', error);
    return null;
  }
}

function renderLengths(analysis) {
  const eligible = analysis.stones.filter((s) => s.eligible);
  const headers = [
    { label: 'Stones', num: true },
    'Qualifying',
    ...analysis.expectedPerPlace.map((e) => ({ label: `Avg ${rewardName(e.rewardType)}`, num: true })),
    ...eligible.map((s) => ({ label: `1+ ${s.displayName}`, num: true, title: `Chance that the sequence holds at least one ${s.displayName}` })),
    { label: 'Turn time', num: true, title: 'Time to regenerate this many turns from empty' },
    { label: 'Stone gap', num: true, title: 'Server stone interval: clamp(normalTargetDurationMs / stones, min, max)' },
    { label: 'Server timeline', num: true },
    { label: 'On screen Normal', num: true, title: 'Measured with the game cue builder and the visual theme' },
    { label: 'On screen Fast', num: true },
  ];
  const rows = analysis.lengths.map((row) => {
    const screen = screenDurations(row, analysis.animation);
    return el('tr', { className: row.length === analysis.minimumQualifyingLength ? 'highlight' : undefined }, [
      td(String(row.length), 'num'),
      td(row.isQualifying ? 'yes' : 'no'),
      ...row.expected.map((e) => td(formatNumber(e.total, 1), 'num')),
      ...eligible.map((s) => {
        const chance = row.atLeastOne.find((c) => c.stoneId === s.id);
        return td(pct(chance ? chance.probability : 0), 'num');
      }),
      td(formatSeconds(row.regenerationSeconds), 'num'),
      td(`${row.stoneIntervalMs} ms`, 'num'),
      td(formatMs(row.timelineNormalMs), 'num'),
      td(screen ? formatMs(screen.normal) : '-', 'num'),
      td(screen ? formatMs(screen.fast) : '-', 'num'),
    ]);
  });
  table(ui.lengthTable, headers, rows);
  const t = state.timing;
  const comboNote = (analysis.comboRules || []).length > 0 ? ' Average rewards here exclude combos; see the combo table below.' : '';
  ui.lengthNote.textContent = t
    ? `On screen = the game's own cue builder with the visual theme: camera reveal ${t.revealMs} ms + falls and reveals + finale `
      + `${t.finaleMs} ms (Mystery suspense can add up to ${t.suspenseBudgetMs} ms of slow motion). Skip shows the summary at once. `
      + `The highlighted row is the minimum qualifying length.${comboNote}`
    : `The visual theme could not be loaded, so on-screen lengths are not shown.${comboNote}`;
}

const averagesText = (list) => (list || [])
  .filter((r) => r.average > 0)
  .map((r) => `${formatNumber(r.average, r.average < 1 ? 2 : 1)} ${rewardName(r.rewardType)}`)
  .join(' + ') || '-';

function comboRuleText(combo) {
  if (combo.family === 'Interaction') {
    const ordered = combo.ordered !== false;
    return `${(combo.pattern || []).join(ordered ? ' \u2192 ' : ' + ')}${ordered ? '' : ' (any order)'} next to each other`;
  }
  return combo.family === 'Streak' ? `${combo.stoneId} in a row` : `${combo.stoneId} anywhere in the sequence`;
}

function comboPaysText(combo) {
  return combo.family === 'Interaction'
    ? formatRewards(combo.rewards || [])
    : (combo.tiers || []).map((tier) => `${tier.threshold}: ${formatRewards(tier.rewards)}`).join(', ');
}

function wildStone() {
  return (state.draft.stones || []).find((s) => s.abilityId === 'WildMatch' && s.enabled);
}

const REACTION_NAMES = { FireBurst: 'Fire burst', LightningStrike: 'Lightning strike', ChainReplay: 'Chain replay', MagnetPull: 'Magnet pull' };

function reactionRuleText(ability) {
  const r = ability.reaction || {};
  const targets = (r.eligibleStoneIds || []).join('/') || 'stones with base rewards';
  switch (ability.id) {
    case 'FireBurst': return `burns ${targets} within ${r.radius} on each side for ${r.minPercent}-${r.maxPercent}% of their base rewards`;
    case 'LightningStrike': return `strikes the ${r.targets} nearest ${targets} within ${r.radius} for +${r.percent}% of their base rewards`;
    case 'MagnetPull': return `copies ${r.percent}% of what ${targets} within ${r.radius} on each side grant when they fall (Mystery included)`;
    default: return `replays the ${r.targets} stones before it; a replayed Fire, Lightning, Chain or Magnet fires again`;
  }
}

function renderCombos(analysis) {
  const rules = analysis.comboRules || [];
  const outlook = analysis.comboOutlook || [];
  const reactionAbilities = (state.draft.abilities || []).filter((a) => a.reaction
    && (state.draft.stones || []).some((s) => s.enabled && s.abilityId === a.id));
  ui.comboOdds.hidden = rules.length === 0 && reactionAbilities.length === 0;
  if (ui.comboOdds.hidden) {
    return;
  }
  const headers = [
    'Combo or reaction', 'Family', 'Rule', 'Pays (count: reward)',
    ...outlook.map((o) => ({
      label: `${o.length} stones`,
      num: true,
      title: `Share of ${o.topples} sampled ${o.length}-stone topples with it; x = average times per TOPPLE (seed ${o.seed})`,
    })),
  ];
  const rows = rules.map((rule) => el('tr', {}, [
    td(rule.displayName || rule.id),
    td(rule.family),
    td(comboRuleText(rule)),
    td(comboPaysText(rule)),
    ...outlook.map((o) => {
      const chance = o.combos.find((c) => c.comboId === rule.id);
      return td(chance && chance.toppleShare > 0 ? `${pct(chance.toppleShare)} (${formatNumber(chance.averagePerTopple, 2)}x)` : '-', 'num');
    }),
  ]));
  if (rules.length > 0) {
    rows.push(el('tr', { className: 'highlight' }, [
      td('All combos: average reward per TOPPLE'), td(''), td(''), td(''),
      ...outlook.map((o) => td(averagesText(o.averageComboRewards), 'num')),
    ]));
  }
  for (const ability of reactionAbilities) {
    rows.push(el('tr', {}, [
      td(REACTION_NAMES[ability.id] || ability.id),
      td('Reaction'),
      td(reactionRuleText(ability)),
      td('per firing; x = firings per TOPPLE'),
      ...outlook.map((o) => {
        const stats = (o.reactions || []).find((r) => r.abilityId === ability.id);
        return td(stats && stats.toppleShare > 0 ? `${pct(stats.toppleShare)} (${formatNumber(stats.firingsPerTopple, 2)}x)` : '-', 'num');
      }),
    ]));
  }
  if (reactionAbilities.length > 0) {
    rows.push(el('tr', { className: 'highlight' }, [
      td('All reactions: average reward per TOPPLE'), td(''), td(''), td(''),
      ...outlook.map((o) => td(averagesText(o.averageReactionRewards), 'num')),
    ]));
    rows.push(el('tr', { className: 'muted' }, [
      td('Topples stopped early by a safety cap'), td(''), td(''), td(''),
      ...outlook.map((o) => td(pct(o.safetyLimitShare || 0), 'num')),
    ]));
  }
  table(ui.comboTable, headers, rows);
  const wild = wildStone();
  ui.comboNote.textContent = 'Combos and reactions depend on the order of the stones, so these chances are measured with the real rules on sampled '
    + 'sequences (fixed seed) instead of being computed exactly; use the simulation below for more topples. A combo is a guaranteed reward: '
    + 'it is known when the stones are placed and shown in the game preview. Each Collection and Streak pays its highest tier reached.'
    + (wild ? ` ${wild.displayName || wild.id} counts as the stone type that gives the most combo value (for Streaks and Interactions, never for Collections).` : '')
    + (reactionAbilities.length > 0
      ? ' Reactions run after the combos, in queue order: a stone fires when it falls, and again when a Chain replays it (one level deeper). '
        + 'Fire strength is drawn at TOPPLE; Lightning and Chain are known when the stones are placed. '
        + 'Magnet copies a fixed reward exactly; its copy of a Mystery reveal is drawn at TOPPLE.'
      : '');
}

/** Phase 4: the draw at each level (unlocks renormalise the weights) and the Perfect targets a player of that level can get. */
function renderLevels(analysis) {
  const levels = analysis.levels || [];
  const draft = state.draft || {};
  const progression = draft.progression || {};
  ui.levelOdds.hidden = levels.length === 0 || !((progression.levels || []).length > 0 || draft.perfectTopple);
  if (ui.levelOdds.hidden) {
    return;
  }
  const stoneIds = [];
  for (const level of levels) {
    for (const stone of level.stones) {
      if (!stoneIds.includes(stone.stoneId)) {
        stoneIds.push(stone.stoneId);
      }
    }
  }
  let previous = [];
  const rows = levels.map((level, i) => {
    const ids = level.stones.map((s) => s.stoneId);
    const added = ids.filter((id) => !previous.includes(id));
    previous = ids;
    return el('tr', { className: level.level === analysis.playerLevel ? 'highlight' : undefined }, [
      td(String(level.level), 'num'),
      td(i === 0 ? 'start' : formatNumber(level.lifetimeCharge, 0), 'num'),
      td(i === 0 ? `${ids.length} stone type(s)` : added.join(', ') || '-'),
      ...stoneIds.map((id) => {
        const chance = level.stones.find((s) => s.stoneId === id);
        return td(chance ? pct(chance.probability) : 'locked', chance ? 'num' : 'num muted');
      }),
      td(level.perfectTargets.join(', ') || 'none'),
    ]);
  });
  table(ui.levelTable, [
    { label: 'Level', num: true },
    { label: 'Lifetime Charge', num: true, title: 'Lifetime Charge that reaches the level' },
    'New stones',
    ...stoneIds.map((id) => ({ label: id, num: true, title: `Chance that one PLACE draws ${id} at this level` })),
    'Possible Perfect targets',
  ], rows);
  const wild = ((draft.legacy && draft.legacy.items) || []).filter((item) => item.effect && item.effect.kind === 'DrawWeight');
  ui.levelNote.textContent = 'The level follows lifetime Charge and changes only at a TOPPLE, so every stone of a sequence is drawn at one level. '
    + 'Stones above the level are never drawn; the chances of the others are their weight / the sum of the drawable weights. '
    + 'A Perfect target is only drawn from templates whose stones the player can draw, so it is always reachable. '
    + `The highlighted row is the level of the tables above (${analysis.playerLevel}).`
    + (wild.length > 0 ? ` An equipped ${wild.map((item) => item.displayName || item.id).join(' or ')} adds draw weight on top of these chances.` : '');
}

function updateLiveCells(analysis) {
  (state.draft.stones || []).forEach((stone, i) => {
    const cell = byId(`chance-${i}`);
    const odds = analysis && analysis.stones.find((s) => s.id === stone.id);
    if (cell) {
      cell.textContent = odds ? (odds.eligible ? pct(odds.probability) : odds.ineligibleReason) : '-';
    }
  });
  (state.draft.mysteryPools || []).forEach((pool, p) => (pool.outcomes || []).forEach((outcome, o) => {
    const odds = analysis && analysis.mysteryOutcomes.find((m) => m.poolId === pool.id && m.outcomeId === outcome.id);
    const share = byId(`share-${p}-${o}`);
    const perPlace = byId(`place-${p}-${o}`);
    if (share) {
      share.textContent = odds ? pct(odds.shareOfPool) : '-';
    }
    if (perPlace) {
      perPlace.textContent = odds ? pct(odds.probabilityPerPlace) : '-';
    }
  }));
  const hint = byId('interval-hint');
  if (hint) {
    hint.textContent = intervalHint(state.draft.turns && state.draft.turns.regenerationIntervalSeconds);
  }
}

// ---- Parameter form ----------------------------------------------------------------------------

const production = (path) => getPath(state.server && state.server.production, path);

function productionStone(id) {
  const stones = production('stones') || [];
  return stones.find((s) => s.id === id) || null;
}

function numberInput(path, value, options = {}) {
  const input = el('input', {
    type: 'number',
    className: options.narrow ? 'dev-input narrow' : 'dev-input',
    step: String(options.step ?? 1),
    value: value === null || value === undefined ? '' : String(value),
  });
  if (options.min !== undefined) {
    input.min = String(options.min);
  }
  if (options.max !== undefined) {
    input.max = String(options.max);
  }
  input.dataset.path = path;
  input.dataset.kind = options.kind || 'int';
  if (options.label) {
    input.setAttribute('aria-label', options.label);
  }
  if (options.title) {
    input.title = options.title;
    input.dataset.baseTitle = options.title;
  }
  return input;
}

function numberField(label, path, description, options = {}) {
  const prod = production(path);
  const hint = `${description}${prod === undefined ? '' : ` Production: ${prod}.`}`;
  return el('label', { className: 'dev-field' }, [
    el('span', { text: label }),
    numberInput(path, getPath(state.draft, path), { ...options, label }),
    el('span', { className: 'dev-hint', text: hint }),
  ]);
}

function group(title, children) {
  return el('section', { className: 'dev-group' }, [el('h3', { text: title }), ...children]);
}

function intervalHint(seconds) {
  const prod = production('turns.regenerationIntervalSeconds');
  const now = Number.isFinite(seconds) && seconds > 0
    ? `= ${seconds} s per turn, ${formatNumber(3600 / seconds)} turns per hour.`
    : 'Must be at least 1 second.';
  return `${now}${prod ? ` Production: ${formatSeconds(prod)}.` : ''}`;
}

function intervalInput(id, value, label) {
  const input = el('input', { type: 'number', className: 'dev-input narrow', id, min: '0', step: '1', value: String(value) });
  input.dataset.composite = 'interval';
  input.dataset.issuePath = 'turns.regenerationIntervalSeconds';
  input.setAttribute('aria-label', label);
  return input;
}

function turnsGroup() {
  const seconds = state.draft.turns.regenerationIntervalSeconds;
  const valid = Number.isFinite(seconds);
  return group('Turns: how often you get a stone', [
    el('div', { className: 'dev-fields' }, [
      el('div', { className: 'dev-field' }, [
        el('span', { text: 'Time for one turn (one PLACE)' }),
        el('div', { className: 'dev-pair' }, [
          intervalInput('interval-minutes', valid ? Math.floor(seconds / 60) : '', 'Minutes per turn'), 'min',
          intervalInput('interval-seconds', valid ? seconds % 60 : '', 'Seconds per turn'), 's',
        ]),
        el('span', { className: 'dev-hint', id: 'interval-hint', text: intervalHint(seconds) }),
      ]),
      numberField('Starting turns', 'turns.startingTurns', 'Turns of a fresh player (the dev player after Apply or Restart).', { min: 0 }),
      numberField('Starting capacity', 'turns.startingCapacity', 'Most turns the wallet holds; regeneration stops when full.', { min: 1 }),
      numberField('Max capacity', 'turns.maxCapacity', 'Ceiling for capacity upgrades bought with Charge; leave empty for no ceiling.', { min: 1 }),
    ]),
  ]);
}

function stonesGroup() {
  const rows = state.draft.stones.map((stone, i) => {
    const prod = productionStone(stone.id);
    const enabled = el('input', { type: 'checkbox', checked: Boolean(stone.enabled) });
    enabled.dataset.path = `stones.${i}.enabled`;
    enabled.dataset.kind = 'bool';
    enabled.setAttribute('aria-label', `${stone.id} can be drawn`);
    const rarity = el('select', { className: 'dev-input narrow' }, RARITIES.map((r) => el('option', { value: r, text: r, selected: r === stone.rarity })));
    rarity.dataset.path = `stones.${i}.rarity`;
    rarity.dataset.kind = 'string';
    rarity.setAttribute('aria-label', `${stone.id} rarity`);
    const rewards = (stone.baseRewards || []).length
      ? el('div', { className: 'dev-pair' }, stone.baseRewards.flatMap((reward, j) => {
        const prodReward = prod && (prod.baseRewards || []).find((r) => r.rewardType === reward.rewardType);
        return [numberInput(`stones.${i}.baseRewards.${j}.amount`, reward.amount, {
          min: 1,
          narrow: true,
          label: `${stone.id} ${reward.rewardType} per stone`,
          title: prodReward ? `Production: ${prodReward.amount}` : 'Not in production',
        }), rewardName(reward.rewardType)];
      }))
      : '-';
    return el('tr', {}, [
      el('td', {}, enabled),
      el('td', {}, [dot(stone.id), stone.displayName || stone.id]),
      el('td', {}, numberInput(`stones.${i}.weight`, stone.weight, {
        min: 1, narrow: true, label: `${stone.id} weight`, title: prod ? `Production: ${prod.weight}` : 'Not in production',
      })),
      el('td', { className: 'num', id: `chance-${i}`, text: '-' }),
      el('td', {}, rarity),
      el('td', {}, numberInput(`stones.${i}.unlockLevel`, stone.unlockLevel, {
        min: 1, narrow: true, label: `${stone.id} unlock level`, title: prod ? `Production: ${prod.unlockLevel}` : 'Not in production',
      })),
      el('td', {}, rewards),
      td(stone.mysteryPoolId || '-'),
    ]);
  });
  const stonesTable = el('table', { className: 'dev-table' });
  table(stonesTable, ['Can draw', 'Stone', 'Weight', { label: 'Chance', num: true }, 'Rarity', 'Unlock level', 'Fixed reward per stone', 'Mystery pool'], rows);
  return group('Stones: chance to draw each stone', [
    el('div', { className: 'dev-scroll' }, stonesTable),
    el('p', {
      className: 'dev-hint',
      text: 'Chance = weight / sum of the weights of stones that can be drawn. A weight must be at least 1; untick "Can draw" '
        + 'to remove a stone. Tip: raise the Mystery weight to watch many Mystery reveals. Hover a field for its production value.',
    }),
  ]);
}

function mysteryGroup(p) {
  const pool = state.draft.mysteryPools[p];
  const rows = (pool.outcomes || []).map((outcome, o) => {
    const base = `mysteryPools.${p}.outcomes.${o}`;
    const prodPool = (production('mysteryPools') || []).find((x) => x.id === pool.id);
    const prod = prodPool && (prodPool.outcomes || []).find((x) => x.id === outcome.id);
    const title = (key) => (prod ? `Production: ${prod[key]}` : 'Not in production');
    return el('tr', {}, [
      td(outcome.id),
      td(rewardName(outcome.rewardType)),
      el('td', {}, numberInput(`${base}.weight`, outcome.weight, { min: 1, narrow: true, label: `${outcome.id} weight`, title: title('weight') })),
      el('td', {}, numberInput(`${base}.minimumValue`, outcome.minimumValue, { min: 1, narrow: true, label: `${outcome.id} minimum`, title: title('minimumValue') })),
      el('td', {}, numberInput(`${base}.maximumValue`, outcome.maximumValue, { min: 1, narrow: true, label: `${outcome.id} maximum`, title: title('maximumValue') })),
      el('td', { className: 'num', id: `share-${p}-${o}`, text: '-' }),
      el('td', { className: 'num', id: `place-${p}-${o}`, text: '-' }),
    ]);
  });
  const outcomesTable = el('table', { className: 'dev-table' });
  table(outcomesTable, ['Outcome', 'Reward', 'Weight', 'Minimum', 'Maximum', { label: 'Share of reveals', num: true }, { label: 'Chance per PLACE', num: true }], rows);
  return group(`Mystery pool "${pool.displayName || pool.id}": what a Mystery stone reveals at TOPPLE`, [
    el('div', { className: 'dev-scroll' }, outcomesTable),
    el('p', {
      className: 'dev-hint',
      text: 'Mystery is always positive: minimum and maximum must be at least 1, and the amount is uniform between them.',
    }),
  ]);
}

function rewardInputs(path, rewards, productionRewards, label) {
  return (rewards || []).flatMap((reward, r) => {
    const prod = (productionRewards || []).find((x) => x.rewardType === reward.rewardType);
    return [numberInput(`${path}.${r}.amount`, reward.amount, {
      min: 1,
      narrow: true,
      label: `${label} ${reward.rewardType}`,
      title: prod ? `Production: ${prod.amount}` : 'Not in production',
    }), rewardName(reward.rewardType)];
  });
}

function combosGroup() {
  const productionCombos = production('combos') || [];
  const rows = state.draft.combos.map((combo, i) => {
    const prod = productionCombos.find((c) => c.id === combo.id);
    const title = (value) => (prod ? `Production: ${value}` : 'Not in production');
    let pays;
    if (combo.family === 'Interaction') {
      pays = el('div', { className: 'dev-pair' }, rewardInputs(`combos.${i}.rewards`, combo.rewards, prod && prod.rewards, combo.id));
    } else {
      pays = el('div', {}, (combo.tiers || []).map((tier, t) => {
        const prodTier = prod && (prod.tiers || [])[t];
        return el('div', { className: 'dev-pair' }, [
          numberInput(`combos.${i}.tiers.${t}.threshold`, tier.threshold, {
            min: 2, narrow: true, label: `${combo.id} tier ${t + 1} count`, title: title(prodTier ? prodTier.threshold : 'no such tier'),
          }),
          combo.family === 'Streak' ? 'in a row \u2192' : 'stones \u2192',
          ...rewardInputs(`combos.${i}.tiers.${t}.rewards`, tier.rewards, prodTier && prodTier.rewards, `${combo.id} tier ${t + 1}`),
        ]);
      }));
    }
    let ordered = '-';
    if (combo.family === 'Interaction') {
      ordered = el('input', { type: 'checkbox', checked: combo.ordered !== false });
      ordered.dataset.path = `combos.${i}.ordered`;
      ordered.dataset.kind = 'bool';
      ordered.setAttribute('aria-label', `${combo.id} only in this order`);
    }
    return el('tr', {}, [
      td(combo.displayName || combo.id),
      td(combo.family),
      td(comboRuleText(combo)),
      el('td', {}, ordered),
      el('td', {}, numberInput(`combos.${i}.priority`, combo.priority, {
        min: 0, narrow: true, label: `${combo.id} priority`, title: title(prod ? prod.priority : '-'),
      })),
      el('td', {}, pays),
    ]);
  });
  const combosTable = el('table', { className: 'dev-table' });
  table(combosTable, ['Combo', 'Family', 'Rule', 'In this order only', 'Priority', 'Pays'], rows);
  const weights = (state.draft.rewardTypes || []).map((type, k) => numberField(
    `${type.displayName || type.id} value`,
    `rewardTypes.${k}.valueWeight`,
    'Worth of one unit when a Wild picks the most valuable combos (default 1).',
    { min: 1 },
  ));
  return group('Combos: bonus rewards for stone patterns', [
    el('div', { className: 'dev-scroll' }, combosTable),
    el('div', { className: 'dev-fields' }, weights),
    el('p', {
      className: 'dev-hint',
      text: 'Tier counts must grow (a Streak tier is at most 20 in a row) and every reward must be at least 1. Priority (lower first) '
        + 'only breaks ties when a Wild could complete two combos of equal value. Rename, add or remove combos in the JSON editor below.',
    }),
  ]);
}

const REACTION_FIELDS = {
  FireBurst: [['radius', 'Radius', 1, 5], ['minPercent', 'Min %', 1, 1000], ['maxPercent', 'Max %', 1, 1000]],
  LightningStrike: [['radius', 'Range', 1, 5], ['targets', 'Targets', 1, 5], ['percent', 'Bonus %', 1, 1000]],
  ChainReplay: [['targets', 'Replays', 1, 3]],
  MagnetPull: [['radius', 'Radius', 1, 5], ['percent', 'Copy %', 1, 1000]],
};

function reactionsGroup() {
  const prodAbilities = production('abilities') || [];
  const rows = state.draft.abilities.map((ability, i) => ({ ability, i })).filter((x) => x.ability.reaction).map(({ ability, i }) => {
    const prod = prodAbilities.find((a) => a.id === ability.id);
    const fields = (REACTION_FIELDS[ability.id] || []).flatMap(([key, label, min, max]) => {
      const prodValue = prod && prod.reaction ? prod.reaction[key] : undefined;
      return [label, numberInput(`abilities.${i}.reaction.${key}`, ability.reaction[key], {
        min, max, narrow: true, label: `${ability.id} ${label}`, title: prodValue === undefined ? 'Not in production' : `Production: ${prodValue}`,
      })];
    });
    const stones = (state.draft.stones || []).filter((s) => s.abilityId === ability.id).map((s) => s.displayName || s.id).join(', ') || 'no stone';
    return el('tr', {}, [
      td(REACTION_NAMES[ability.id] || ability.id),
      td(stones),
      el('td', {}, el('div', { className: 'dev-pair' }, fields)),
      td((ability.reaction.eligibleStoneIds || []).join(', ') || (ability.id === 'ChainReplay' ? 'the stones before it' : 'every stone with base rewards')),
    ]);
  });
  const reactionTable = el('table', { className: 'dev-table' });
  table(reactionTable, ['Reaction', 'Stone', 'Parameters', 'Targets'], rows);
  const magnet = rows.length > 0 && state.draft.abilities.some((a) => a.id === 'MagnetPull' && a.reaction);
  return group(magnet ? 'Chain reactions: Fire, Lightning, Chain and Magnet' : 'Chain reactions: Fire, Lightning and Chain', [
    el('div', { className: 'dev-scroll' }, reactionTable),
    el('p', {
      className: 'dev-hint',
      text: 'Fire burns its neighbours for a share of their base rewards; its strength is drawn between Min % and Max % at TOPPLE. '
        + 'Lightning strikes the nearest eligible stones for Bonus % of their base rewards. Chain replays up to 3 stones before it; '
        + 'a replayed Fire, Lightning or Chain fires again one level deeper, up to the caps below. Change the targets in the JSON editor.'
        + (magnet ? ' Magnet copies Copy % of what each eligible neighbour within its radius grants on its own fall (a Mystery reveal included), nearest and left first.' : ''),
    }),
  ]);
}

/** Header-less inputs for a list of reward amounts (Freeze, Perfect reward). */
function amountsPair(path, rewards, productionRewards, label) {
  return el('div', { className: 'dev-pair' }, rewardInputs(path, rewards, productionRewards, label));
}

function progressionGroup() {
  const p = state.draft.progression;
  const children = [];
  if (Array.isArray(p.levels) && p.levels.length > 0) {
    const rows = p.levels.map((level, i) => {
      const unlocks = (state.draft.stones || []).filter((s) => s.enabled && s.unlockLevel === level.level).map((s) => s.displayName || s.id);
      const prod = (production('progression.levels') || []).find((l) => l.level === level.level);
      return el('tr', {}, [
        td(String(level.level), 'num'),
        el('td', {}, numberInput(`progression.levels.${i}.lifetimeCharge`, level.lifetimeCharge, {
          min: 1, narrow: true, label: `Lifetime Charge for level ${level.level}`, title: prod ? `Production: ${prod.lifetimeCharge}` : 'Not in production',
        })),
        td(unlocks.join(', ') || '-'),
      ]);
    });
    const levelTable = el('table', { className: 'dev-table' });
    table(levelTable, [{ label: 'Level', num: true }, 'Lifetime Charge to reach it', 'Unlocks (stone unlock level)'], rows);
    children.push(el('div', { className: 'dev-scroll' }, levelTable));
  }
  if (p.levelCurve) {
    children.push(curveLevelTable(p));
  }
  const fields = [];
  if (p.levelCurve) {
    fields.push(
      numberField('Level curve: first step (Charge)', 'progression.levelCurve.stepCharge', 'Lifetime Charge from the last listed level to the next one; levels never end.', { min: 1 }),
      numberField('Level curve: step increase (Charge)', 'progression.levelCurve.stepIncrease', 'Each further level needs this much more Charge than the one before.', { min: 0 }),
    );
  }
  if (p.charge) {
    fields.push(
      numberField('Completion Charge', 'progression.charge.completion', 'Every qualifying TOPPLE earns at least this.', { min: 1 }),
      numberField('Length factor', 'progression.charge.lengthFactor', 'Length score = floor(sqrt(factor\u00b2 x stones)): long sequences earn more, but slower and slower.', { min: 0 }),
      numberField('Chain depth cap', 'progression.charge.chainDepthCap', 'Charge for the deepest reaction level, at most this.', { min: 0 }),
      numberField('Charge cap per TOPPLE', 'progression.charge.capPerTopple', 'Most Charge the formula gives one TOPPLE (Perfect and Legacy surplus come on top).', { min: 1 }),
      ...(p.charge.comboTierPoints || []).map((_, t) => numberField(`Combo tier ${t + 1} points`, `progression.charge.comboTierPoints.${t}`,
        `Charge per paid combo at tier ${t + 1} (Interactions count as tier 1).`, { min: 0 })),
    );
  }
  if (p.capacityUpgrade) {
    fields.push(
      numberField('Upgrade step (turns)', 'progression.capacityUpgrade.step', 'Capacity one upgrade adds, up to Max capacity; the new room fills by regeneration only.', { min: 1 }),
      numberField('First upgrade cost', 'progression.capacityUpgrade.baseCost', 'Charge the first upgrade costs.', { min: 1 }),
      numberField('Cost increase', 'progression.capacityUpgrade.costIncrease', 'Each further upgrade costs this much more Charge.', { min: 0 }),
    );
  }
  if (p.multiplier) {
    fields.push(
      numberField('Multiplier step (basis points)', 'progression.multiplier.stepBasisPoints', '100 = +1%. Added after a qualifying TOPPLE with at least one paid combo.', { min: 1 }),
      numberField('Multiplier cap (basis points)', 'progression.multiplier.maxBonusBasisPoints', '5000 = x1.5 at the starting level. Applies only to the eligible reward types (edit them in the JSON).', { min: 1, max: 10000 }),
      numberField('Cap rise per level (basis points)', 'progression.multiplier.maxBonusPerLevelBasisPoints', '100 = the cap rises by 1% per level above the start.', { min: 0, max: 10000 }),
    );
  }
  if (p.levelUp) {
    (p.levelUp.rewards || []).forEach((reward, i) => {
      fields.push(
        numberField(`Level-up ${reward.rewardType}: base`, `progression.levelUp.rewards.${i}.baseAmount`, `Reaching level L pays base + per level x (L - 1) ${reward.rewardType}, once.`, { min: 0 }),
        numberField(`Level-up ${reward.rewardType}: per level`, `progression.levelUp.rewards.${i}.amountPerLevel`, 'How much more every further level pays.', { min: 0 }),
      );
    });
  }
  if (p.stoneTiers) {
    fields.push(
      numberField('Levels per stone tier', 'progression.stoneTiers.levelsPerTier', 'Stones reach the next tier every this many levels, without end.', { min: 1 }),
      numberField('Tier bonus (basis points)', 'progression.stoneTiers.bonusBasisPointsPerTier', '1000 = every tier above 1 adds 10% of the sequence\'s own eligible rewards at every TOPPLE.', { min: 1, max: 10000 }),
    );
  }
  children.push(el('div', { className: 'dev-fields' }, fields));
  children.push(el('p', {
    className: 'dev-hint',
    text: 'Charge of a qualifying TOPPLE = min(cap, completion + length score + combo tier points + min(chain depth, chain depth cap)). '
      + 'A shorter TOPPLE earns no Charge. Levels need rising lifetime Charge and go up by one; a stone with a higher unlock level is never drawn.',
  }));
  return group('Progression: levels, Charge, capacity upgrades and Topple Multiplier', children);
}

const CURVE_PREVIEW_LEVELS = 20;

/** The endless levels after the listed ones (ADR-0015), with what each pays and the stone tier it reaches (ADR-0019). */
function curveLevelTable(p) {
  const listed = p.levels || [];
  const baseLevel = listed.length > 0 ? Math.max(...listed.map((l) => l.level)) : (p.startingLevel || 1);
  const baseCharge = listed.length > 0 ? Math.max(...listed.map((l) => l.lifetimeCharge)) : 0;
  const step = Number(p.levelCurve.stepCharge) || 0;
  const increase = Number(p.levelCurve.stepIncrease) || 0;
  const tiers = p.stoneTiers;
  const tierAt = (level) => (tiers ? 1 + Math.floor((level - 1) / Math.max(1, tiers.levelsPerTier)) : 1);
  const rows = [];
  for (let k = 1; k <= CURVE_PREVIEW_LEVELS; k += 1) {
    const level = baseLevel + k;
    const charge = baseCharge + k * step + (k * (k - 1) / 2) * increase;
    const rewards = ((p.levelUp && p.levelUp.rewards) || [])
      .map((r) => `${r.baseAmount + r.amountPerLevel * (level - 1)} ${r.rewardType}`)
      .join(', ');
    const tier = tierAt(level);
    const unlocks = (state.draft.stones || []).filter((s) => s.enabled && s.unlockLevel === level).map((s) => s.displayName || s.id);
    rows.push(el('tr', {}, [
      td(String(level), 'num'),
      td(String(charge), 'num'),
      td(rewards || '-'),
      td(tier > tierAt(level - 1) ? `Tier ${tier} (+${((tier - 1) * tiers.bonusBasisPointsPerTier) / 100}%)` : String(tier)),
      td(unlocks.join(', ') || '-'),
    ]));
  }
  const curveTable = el('table', { className: 'dev-table' });
  table(curveTable, [{ label: 'Level', num: true }, { label: 'Lifetime Charge', num: true }, 'Level-up reward', 'Stone tier', 'Unlocks'], rows);
  return el('div', {}, [
    el('p', { className: 'dev-hint', text: `Levels never end: the next ${CURVE_PREVIEW_LEVELS} levels of the curve.` }),
    el('div', { className: 'dev-scroll' }, curveTable),
  ]);
}

const TARGET_KIND_TEXT = { CountAtLeast: 'at least N of the stone', Adjacent: 'N of the stone in a row', DistinctTypes: 'N different stone types' };

function perfectGroup() {
  const perfect = state.draft.perfectTopple;
  const prod = production('perfectTopple') || {};
  const rows = (perfect.targets || []).map((target, i) => {
    const prodTarget = (prod.targets || []).find((t) => t.id === target.id);
    const title = (key) => (prodTarget && prodTarget[key] !== undefined ? `Production: ${prodTarget[key]}` : 'Not in production');
    return el('tr', {}, [
      td(target.displayName || target.id),
      td(TARGET_KIND_TEXT[target.kind] || target.kind),
      td(target.stoneId || '-'),
      el('td', {}, numberInput(`perfectTopple.targets.${i}.count`, target.count, { min: 1, narrow: true, label: `${target.id} count`, title: title('count') })),
      el('td', {}, numberInput(`perfectTopple.targets.${i}.minLength`, target.minLength, { min: 1, narrow: true, label: `${target.id} minimum stones`, title: title('minLength') })),
      el('td', {}, numberInput(`perfectTopple.targets.${i}.weight`, target.weight, { min: 1, narrow: true, label: `${target.id} weight`, title: title('weight') })),
    ]);
  });
  const targetTable = el('table', { className: 'dev-table' });
  table(targetTable, ['Target', 'Kind', 'Stone', 'N', 'Minimum stones', 'Weight'], rows);
  return group('Perfect Topple: targets and reward', [
    el('div', { className: 'dev-fields' }, [
      el('div', { className: 'dev-field' }, [
        el('span', { text: 'Reward of a claimed target' }),
        amountsPair('perfectTopple.rewards', perfect.rewards, prod.rewards, 'Perfect reward'),
        el('span', { className: 'dev-hint', text: 'Paid once, at the qualifying TOPPLE that meets the target; then a new target is drawn.' }),
      ]),
      numberField('Perfect Charge', 'perfectTopple.charge', 'Charge on top of the TOPPLE\'s own Charge (0 for none).', { min: 0 }),
    ]),
    el('div', { className: 'dev-scroll' }, targetTable),
    el('p', {
      className: 'dev-hint',
      text: 'A target is drawn by weight only from templates whose stones the player can draw at the level (see the table by level); '
        + 'the minimum stones never go below the qualifying length. An empty minimum means the qualifying length. '
        + 'Add, rename or remove templates in the JSON editor; the validator rejects a template that could never be met.',
    }),
  ]);
}

const LEGACY_FIELDS = {
  RewardBonus: [['percentPerRank', '% per rank', 1], ['capPerRank', 'Cap per rank', 1]],
  ReactionBoost: [['percentPerRank', '+% per rank', 1]],
  DrawWeight: [['weightPerRank', 'Weight per rank', 1]],
  ReplayBoost: [['targetsPerRank', 'Replays per rank', 1]],
  LuckyBonus: [['chancePercentPerRank', 'Chance % per rank', 1]],
};

function legacyEffectText(effect) {
  switch (effect.kind) {
    case 'RewardBonus': return `+% of the TOPPLE's ${effect.rewardType}, capped per rank`;
    case 'ReactionBoost': return `stronger ${effect.abilityId}`;
    case 'DrawWeight': return `more ${effect.stoneId} draws`;
    case 'ReplayBoost': return `${effect.abilityId} replays more stones`;
    case 'LuckyBonus': return `chance of an extra ${effect.mysteryPoolId} reveal`;
    default: return effect.kind;
  }
}

function legacyGroup() {
  const legacy = state.draft.legacy;
  const prod = production('legacy') || {};
  const rows = (legacy.items || []).map((item, i) => {
    const prodItem = (prod.items || []).find((x) => x.id === item.id);
    const effect = item.effect || {};
    const params = (LEGACY_FIELDS[effect.kind] || []).flatMap(([key, label, min]) => {
      const prodValue = prodItem && prodItem.effect ? prodItem.effect[key] : undefined;
      return [label, numberInput(`legacy.items.${i}.effect.${key}`, effect[key], {
        min, narrow: true, label: `${item.id} ${label}`, title: prodValue === undefined ? 'Not in production' : `Production: ${prodValue}`,
      })];
    });
    const poolIndex = (legacy.pool || []).findIndex((entry) => entry.itemId === item.id);
    const prodPool = (prod.pool || []).find((entry) => entry.itemId === item.id);
    return el('tr', {}, [
      td(item.displayName || item.id),
      td(item.rarity),
      td(legacyEffectText(effect)),
      el('td', {}, numberInput(`legacy.items.${i}.maxRank`, item.maxRank, {
        min: 1, max: 10, narrow: true, label: `${item.id} highest rank`, title: prodItem ? `Production: ${prodItem.maxRank}` : 'Not in production',
      })),
      el('td', {}, el('div', { className: 'dev-pair' }, params)),
      el('td', {}, poolIndex < 0 ? 'not in the pool' : numberInput(`legacy.pool.${poolIndex}.weight`, legacy.pool[poolIndex].weight, {
        min: 1, narrow: true, label: `${item.id} drop weight`, title: prodPool ? `Production: ${prodPool.weight}` : 'Not in production',
      })),
    ]);
  });
  const itemTable = el('table', { className: 'dev-table' });
  table(itemTable, ['Item', 'Rarity', 'Effect', 'Highest rank', 'Per rank', 'Drop weight'], rows);
  return group('Legacy items and loadout', [
    el('div', { className: 'dev-fields' }, [
      numberField('Loadout slots', 'legacy.slots', 'Items active at once (at most 5); the first PLACE locks them into the sequence.', { min: 1, max: 5 }),
      numberField('Surplus Charge', 'legacy.surplusCharge', 'Charge instead of an item that is already at its highest rank (no infinite stacking).', { min: 1 }),
    ]),
    el('div', { className: 'dev-scroll' }, itemTable),
    el('p', {
      className: 'dev-hint',
      text: 'A Legacy stone reveals one item at a qualifying TOPPLE, drawn by drop weight (always a positive result). Every effect is capped: '
        + 'Reward bonus pays % of the TOPPLE\'s rewards up to the cap, boosts stay within the reaction limits, Lucky adds a chance of one extra '
        + 'positive Mystery reveal. Rename items or change effect kinds in the JSON editor.',
    }),
  ]);
}

function freezeGroup() {
  const prodAbilities = production('abilities') || [];
  const blocks = state.draft.abilities.map((ability, i) => ({ ability, i })).filter((x) => x.ability.freeze).map(({ ability, i }) => {
    const prod = prodAbilities.find((a) => a.id === ability.id);
    const prodFreeze = (prod && prod.freeze) || {};
    return el('div', { className: 'dev-fields' }, [
      el('div', { className: 'dev-field' }, [
        el('span', { text: `${ability.id}: banked per stone` }),
        amountsPair(`abilities.${i}.freeze.rewards`, ability.freeze.rewards, prodFreeze.rewards, `${ability.id} per stone`),
        el('span', { className: 'dev-hint', text: 'Each Freeze stone of a qualifying TOPPLE banks this for the next qualifying TOPPLE.' }),
      ]),
      el('div', { className: 'dev-field' }, [
        el('span', { text: `${ability.id}: bank cap` }),
        amountsPair(`abilities.${i}.freeze.bankCap`, ability.freeze.bankCap, prodFreeze.bankCap, `${ability.id} bank cap`),
        el('span', { className: 'dev-hint', text: 'The bank never holds more than this (no infinite stacking).' }),
      ]),
    ]);
  });
  return group('Freeze stones: bonus kept for the next qualifying TOPPLE', blocks);
}

function sequenceGroup() {
  return group('Sequence and safety caps', [
    el('div', { className: 'dev-fields' }, [
      numberField('Starting level', 'progression.startingLevel', 'Level of a new player; stones with a higher unlock level are not drawn until lifetime Charge reaches their level.', { min: 1 }),
      numberField('Minimum qualifying length', 'sequence.minimumQualifyingLength', 'From this length a TOPPLE counts as qualifying (Charge and Perfect Topple, Phase 4).', { min: 1 }),
      numberField('Sequence safety bound', 'sequence.maxTechnicalLength', 'Technical guardrail, not a gameplay cap: PLACE is refused only at this engine maximum (at most 10000).', { min: 1, max: 10000 }),
      numberField('Max activation depth', 'caps.maxActivationDepth', 'Deepest reaction level (each Chain replay adds one); deeper firings are skipped.', { min: 1 }),
      numberField('Max ability executions', 'caps.maxAbilityExecutions', 'Per TOPPLE, own activations plus reaction effects; must allow one per stone of a maximum-length sequence, at most 100,000. Reactions beyond it stop early.', { min: 1, max: 100000 }),
      numberField('Max reward events', 'caps.maxRewardEvents', 'Per TOPPLE; must cover every base and combo reward of a maximum-length sequence plus the progression bonuses. Reactions beyond it stop early.', { min: 1 }),
    ]),
  ]);
}

function animationGroup() {
  const t = state.timing;
  return group('TOPPLE animation pacing (server timeline)', [
    el('div', { className: 'dev-fields' }, [
      numberField('Normal target length (ms)', 'animation.normalTargetDurationMs', 'Normal mode aims for this fall length: stone gap = this / stones, clamped to the gaps below.', { min: 1, max: 60000, step: 100 }),
      numberField('Min stone gap (ms)', 'animation.minStoneIntervalMs', 'Fastest gap between two falling stones (long sequences).', { min: 1, max: 5000 }),
      numberField('Max stone gap (ms)', 'animation.maxStoneIntervalMs', 'Slowest gap between two falling stones (short sequences).', { min: 1, max: 5000, step: 10 }),
      numberField('Fall duration (ms)', 'animation.fallDurationMs', 'How long one stone takes to fall over.', { min: 1, max: 5000, step: 10 }),
      numberField('Reward delay (ms)', 'animation.rewardDelayMs', 'From a stone\'s fall to its reward pop or Mystery reveal.', { min: 0, max: 5000, step: 10 }),
      numberField('Summary delay (ms)', 'animation.summaryDelayMs', 'Pause after the last reveal in the server timeline.', { min: 0, max: 5000, step: 50 }),
      numberField('Combo delay (ms)', 'animation.comboDelayMs', 'From the reward of the stone that completes a combo to the combo banner and its rewards.', { min: 0, max: 5000, step: 10 }),
      numberField('Reaction step (ms)', 'animation.reactionStepMs', 'From what sets a reaction off (its stone\'s reward, or the Chain replay that re-activated it) to the reaction and its rewards.', { min: 0, max: 2000, step: 10 }),
      ...(hasProgression(state.draft)
        ? [numberField('Bonus stage (ms)', 'animation.bonusStageMs', 'After the falls, each progression bonus (Freeze bank, Legacy, Perfect, multiplier) gets one banner of this length.', { min: 0, max: 2000, step: 10 })]
        : []),
      numberField('Fast speed factor', 'animation.fastSpeedFactor', 'Fast plays everything at this fraction of Normal (more than 0, at most 0.4).', { kind: 'number', min: 0.05, max: 0.4, step: 0.05 }),
    ]),
    el('p', {
      className: 'dev-hint',
      text: t
        ? `Browser-side timing comes from the visual theme (src/DominoRush.Server/wwwroot/visual/theme.default.json; reload the game after editing): `
          + `camera reveal ${t.revealMs} ms, push ${t.pushMs} ms, Mystery suspense ${t.suspenseMs} ms, finale ${t.finaleMs} ms, `
          + `PLACE entrance ${t.placeEntryMs} ms. Preview every effect in the visual lab.`
        : 'Browser-side timing comes from the visual theme (src/DominoRush.Server/wwwroot/visual/theme.default.json).',
    }),
  ]);
}

function renderForm() {
  const draft = state.draft;
  const groups = [];
  if (draft.turns) {
    groups.push(turnsGroup());
  }
  if (Array.isArray(draft.stones)) {
    groups.push(stonesGroup());
  }
  (draft.mysteryPools || []).forEach((_, p) => groups.push(mysteryGroup(p)));
  if (Array.isArray(draft.combos) && draft.combos.length > 0) {
    groups.push(combosGroup());
  }
  if ((draft.abilities || []).some((a) => a.reaction)) {
    groups.push(reactionsGroup());
  }
  if ((draft.abilities || []).some((a) => a.freeze)) {
    groups.push(freezeGroup());
  }
  if (draft.progression && (draft.progression.levels || draft.progression.charge || draft.progression.capacityUpgrade || draft.progression.multiplier)) {
    groups.push(progressionGroup());
  }
  if (draft.perfectTopple) {
    groups.push(perfectGroup());
  }
  if (draft.legacy) {
    groups.push(legacyGroup());
  }
  if (draft.sequence && draft.caps && draft.progression) {
    groups.push(sequenceGroup());
  }
  if (draft.animation) {
    groups.push(animationGroup());
  }
  ui.paramGroups.replaceChildren(...groups);
  renderIssues();
  updateLiveCells(state.draftValid ? state.analysis : null);
}

function onParamInput(event) {
  const target = event.target;
  if (!(target instanceof HTMLInputElement || target instanceof HTMLSelectElement)) {
    return;
  }
  if (target.dataset.composite === 'interval') {
    const minutes = readNumber(byId('interval-minutes'));
    const seconds = readNumber(byId('interval-seconds'));
    state.draft.turns.regenerationIntervalSeconds = minutes === null && seconds === null
      ? null
      : Math.round((minutes || 0) * 60 + (seconds || 0));
  } else if (target.dataset.path) {
    const kind = target.dataset.kind;
    const value = kind === 'bool' ? target.checked : kind === 'string' ? target.value : readNumber(target);
    setPath(state.draft, target.dataset.path, value);
  } else {
    return;
  }
  draftChanged();
}

// ---- Apply, simulation and player shortcuts ----------------------------------------------------

async function withBusy(message, action) {
  if (state.busy) {
    return;
  }
  state.busy = true;
  updateButtons();
  setStatus(message);
  try {
    await action();
  } finally {
    state.busy = false;
    updateButtons();
  }
}

async function recoverFromConflict(message) {
  await loadState({ keepDraft: true });
  setStatus(message);
}

function apply() {
  return withBusy('Applying...', async () => {
    try {
      await call('PUT', '/api/v1/dev/config', { expectedRevision: state.server.player.revision, config: state.draft });
      await loadState();
      setStatus('Applied: the dev config file was saved and the dev player restarted with these values. Open the game to play with them.');
    } catch (error) {
      if (error.status === 409) {
        await recoverFromConflict('The dev player changed meanwhile (the game tab?); your draft is kept. Press Apply again.');
      } else if (error.status === 400 && error.details && Array.isArray(error.details.issues)) {
        state.issues = error.details.issues;
        state.draftValid = false;
        renderIssues();
        setStatus('Not applied: the draft has errors.');
      } else {
        setStatus(`Apply failed: ${error.message}`);
      }
    }
  });
}

function renderSimulation(result) {
  const stonesTable = el('table', { className: 'dev-table' });
  table(stonesTable, ['Stone', { label: 'Drawn', num: true }, { label: 'Observed', num: true }, { label: 'Configured', num: true }, { label: 'Difference', num: true }],
    result.stones.map((s) => el('tr', {}, [
      el('td', {}, [dot(s.stoneId), s.stoneId]),
      td(s.count.toLocaleString('en-US'), 'num'),
      td(pct(s.observed), 'num'),
      td(pct(s.expected), 'num'),
      td(`${formatNumber((s.observed - s.expected) * 100, 2)} pt`, 'num'),
    ])));

  const mysteryTable = el('table', { className: 'dev-table' });
  table(mysteryTable, ['Mystery outcome', 'Reward', { label: 'Revealed', num: true }, { label: 'Observed share', num: true }, { label: 'Configured share', num: true }, { label: 'Min / avg / max seen', num: true }],
    result.mysteryOutcomes.map((m) => el('tr', {}, [
      td(m.outcomeId),
      td(rewardName(m.rewardType)),
      td(m.count.toLocaleString('en-US'), 'num'),
      td(pct(m.observedShare), 'num'),
      td(pct(m.expectedShare), 'num'),
      td(m.count ? `${m.minimumSeen} / ${formatNumber(m.averageSeen)} / ${m.maximumSeen}` : '-', 'num'),
    ])));

  const comboAverages = result.comboRewardsPerTopple || [];
  const reactionAverages = result.reactionRewardsPerTopple || [];
  const hasCombos = (result.combos || []).length > 0;
  const hasReactions = (result.reactions || []).length > 0;
  const averageOf = (list, type) => {
    const found = list.find((r) => r.rewardType === type);
    return found ? found.average : 0;
  };
  const extras = hasCombos || hasReactions;
  const rewardsTable = el('table', { className: 'dev-table' });
  table(rewardsTable, ['Reward per TOPPLE', { label: 'Average', num: true },
    ...(hasCombos ? [{ label: 'From combos', num: true, title: 'Part of the average paid by combos' }] : []),
    ...(hasReactions ? [{ label: 'From reactions', num: true, title: 'Part of the average paid by Fire, Lightning and Chain' }] : []),
    { label: extras ? 'Expected without combos and reactions' : 'Expected', num: true, title: 'Exact expectation of the stone and Mystery rewards' },
    { label: 'Min', num: true }, { label: 'P10', num: true }, { label: 'Median', num: true }, { label: 'P90', num: true }, { label: 'Max', num: true }],
  result.rewardsPerTopple.map((r) => el('tr', {}, [
    td(rewardName(r.rewardType)),
    td(formatNumber(r.average), 'num'),
    ...(hasCombos ? [td(formatNumber(averageOf(comboAverages, r.rewardType)), 'num')] : []),
    ...(hasReactions ? [td(formatNumber(averageOf(reactionAverages, r.rewardType)), 'num')] : []),
    td(formatNumber(r.expectedAverage), 'num'),
    td(String(r.minimum), 'num'),
    td(String(r.p10), 'num'),
    td(String(r.median), 'num'),
    td(String(r.p90), 'num'),
    td(String(r.maximum), 'num'),
  ])));

  const comboBlock = [];
  if (hasReactions) {
    const reactionTable = el('table', { className: 'dev-table' });
    table(reactionTable, ['Reaction', { label: 'Topples with it', num: true }, { label: 'Firings per TOPPLE', num: true },
      { label: 'Effects per TOPPLE', num: true, title: 'Burns, strikes or replays executed' }, { label: 'Pays per TOPPLE (avg)', num: true }],
    result.reactions.map((r) => el('tr', {}, [
      td(REACTION_NAMES[r.abilityId] || r.abilityId),
      td(pct(r.toppleShare), 'num'),
      td(formatNumber(r.firingsPerTopple, 2), 'num'),
      td(formatNumber(r.effectsPerTopple, 2), 'num'),
      td(averagesText(r.averageRewards), 'num'),
    ])));
    comboBlock.push(el('h3', { text: 'Chain reactions per TOPPLE' }), reactionTable, el('p', {
      className: 'dev-note',
      text: `Deepest reaction: ${result.maxReactionDepth} (1 = a stone firing on its own fall; deeper levels come from Chain replays). `
        + `Topples stopped early by a safety cap: ${result.safetyLimitTopples} of ${result.topples}; nothing already granted is lost.`,
    }));
  }
  if (hasCombos) {
    const comboTable = el('table', { className: 'dev-table' });
    table(comboTable, ['Combo', 'Family', { label: 'Topples with it', num: true }, { label: 'Times per TOPPLE', num: true }, { label: 'Pays per TOPPLE (avg)', num: true }],
      result.combos.map((c) => el('tr', {}, [
        td(c.displayName),
        td(c.family),
        td(pct(c.toppleShare), 'num'),
        td(formatNumber(c.averagePerTopple, 2), 'num'),
        td(averagesText(c.averageRewards), 'num'),
      ])));
    comboBlock.push(el('h3', { text: 'Combos per TOPPLE' }), comboTable);
    const wilds = result.wilds;
    if (wilds && wilds.wildStones > 0) {
      const as = wilds.countedAs.map((c) => `${c.stoneId} ${c.count.toLocaleString('en-US')}`).join(', ') || 'none';
      comboBlock.push(el('p', {
        className: 'dev-note',
        text: `Wild stones drawn: ${wilds.wildStones.toLocaleString('en-US')}. Counted as a stone type: ${wilds.matched.toLocaleString('en-US')} (${as}); `
          + 'the others could not add combo value and counted as nothing.',
      }));
    }
  }

  const summary = `${result.topples.toLocaleString('en-US')} topples x ${result.stonesPerTopple} stones = `
    + `${result.stonesPlaced.toLocaleString('en-US')} stones, seed ${result.seed}. Qualifying topples: ${result.qualifyingTopples}.`
    + `${result.safetyLimitReached ? ' A safety cap was reached in at least one topple.' : ''}`
    + ' P10 / P90: 10% of the topples gave less / more than this.';
  const progressionBlock = [];
  const pr = result.progression;
  if (pr) {
    progressionBlock.push(el('h3', { text: `Progression per TOPPLE (a new level-${pr.level} player each time)` }), el('p', {
      className: 'dev-note',
      text: `Charge: average ${formatNumber(pr.chargePerTopple, 2)}, min ${pr.minCharge}, median ${pr.medianCharge}, max ${pr.maxCharge}. `
        + `Perfect target met: ${pct(pr.perfectClaimShare)} of topples. Multiplier step earned: ${pct(pr.multiplierStepShare)} of topples. `
        + `Legacy items revealed per TOPPLE: ${formatNumber(pr.legacyDropsPerTopple, 3)}. `
        + `Freeze bank kept per TOPPLE (after its cap): ${averagesText(pr.frozenBanked) || 'nothing'}. `
        + 'These are single TOPPLEs of a new player (no multiplier, Legacy loadout or Freeze bank yet); the incentive simulation below plays whole careers.',
    }));
  }
  ui.simResults.replaceChildren(
    el('p', { className: 'dev-note', text: summary }),
    el('div', { className: 'dev-columns' }, [
      el('div', {}, [el('h3', { text: 'Stones drawn' }), stonesTable]),
      el('div', {}, [el('h3', { text: 'Mystery reveals' }), mysteryTable]),
    ]),
    el('h3', { text: 'Rewards per TOPPLE' }),
    rewardsTable,
    ...comboBlock,
    ...progressionBlock,
  );
}

function runSimulation() {
  return withBusy('Simulating with the real PLACE draw and TOPPLE resolver...', async () => {
    try {
      const started = performance.now();
      const response = await call('POST', '/api/v1/dev/simulate', {
        config: state.draft,
        topples: readNumber(ui.simTopples),
        stonesPerTopple: readNumber(ui.simStones),
        seed: readNumber(ui.simSeed),
        level: readNumber(ui.simLevel),
      });
      if (!response.isValid) {
        state.issues = response.issues;
        state.draftValid = false;
        renderIssues();
        setStatus('Fix the draft first: it has errors.');
        return;
      }
      renderSimulation(response.result);
      setStatus(`Simulated ${response.result.stonesPlaced.toLocaleString('en-US')} stones in ${Math.round(performance.now() - started)} ms.`);
    } catch (error) {
      setStatus(`Simulation failed: ${error.message}`);
    }
  });
}

function describePlaced(result) {
  const counts = result.placedStones.map((c) => `${c.count} ${c.stoneId}`).join(', ');
  const reasons = {
    NoTurnsAvailable: ' Stopped: no turns left (Refill turns first).',
    SequenceFull: ' Stopped: the sequence reached its maximum length.',
  };
  const reason = result.stoppedBy ? reasons[result.stoppedBy] || ` Stopped: ${result.stoppedBy}.` : '';
  return `Placed ${result.placed} of ${result.requested} stones (${counts}).${reason} Open the game and press TOPPLE to watch it.`;
}

// Metrics of the incentive simulation, in report order; `winner` names the metric in result.winners.
const INCENTIVE_ROWS = [
  { key: 'topples', label: 'TOPPLEs', digits: 2 },
  { key: 'qualifyingTopples', label: 'Qualifying TOPPLEs', digits: 2 },
  { key: 'charge', label: 'Charge', digits: 1, winner: 'Charge' },
  { key: 'levelsGained', label: 'Levels gained', digits: 2 },
  { key: 'coins', label: 'Coins', digits: 1, winner: 'Coins' },
  { key: 'gems', label: 'Gems', digits: 2, winner: 'Gems' },
  { key: 'value', label: 'Value (all rewards at their value weight)', digits: 1, winner: 'Value' },
  { key: 'progressionCoins', label: 'Coins from Freeze, Legacy, Perfect and multiplier', digits: 1 },
  { key: 'perfectClaims', label: 'Perfect Topples claimed', digits: 3, winner: 'PerfectClaims' },
  { key: 'multiplierGainBasisPoints', label: 'Multiplier gained (basis points)', digits: 0, winner: 'MultiplierGain' },
  { key: 'legacyDrops', label: 'Legacy items revealed', digits: 3, winner: 'LegacyDrops' },
  { key: 'surplusCharge', label: 'Legacy surplus Charge', digits: 2 },
  { key: 'frozenBankLeft', label: 'Freeze bank left at the end', digits: 1 },
  { key: 'bestRunValue', label: 'Best single TOPPLE (average value)', digits: 1, winner: 'BestRunValue' },
  { key: 'maxRunValue', label: 'Best TOPPLE seen (value)', digits: 0 },
  { key: 'topTierCombos', label: 'Top-tier combos', digits: 3, winner: 'TopTierCombos' },
  { key: 'deepChainShare', label: 'Cycles with a chain 3+ deep', percent: true, winner: 'DeepChainShare' },
  { key: 'maxReactionDepth', label: 'Deepest chain', digits: 0 },
];

function renderIncentive(result) {
  const strategies = result.strategies;
  const rows = INCENTIVE_ROWS.map((row) => {
    const winner = row.winner ? result.winners.find((w) => w.metric === row.winner) : null;
    return el('tr', {}, [
      td(row.label),
      ...strategies.map((s) => {
        const value = s[row.key];
        const text = row.percent ? pct(value) : formatNumber(value, row.digits);
        const best = winner && winner.strategyId === s.strategyId;
        return el('td', { className: best ? 'num best' : 'num', title: best ? 'Best strategy for this metric' : undefined }, best ? el('strong', { text: `${text} \u2605` }) : text);
      }),
    ]);
  });
  const metricsTable = el('table', { className: 'dev-table' });
  table(metricsTable, ['Per cycle of 100 stones', ...strategies.map((s) => ({ label: s.label, num: true }))], rows);
  const a = result.acceptance;
  const check = (ok, text) => el('li', { className: ok ? 'pass' : 'fail', text: `${ok ? 'PASS' : 'FAIL'}: ${text}` });
  ui.incentiveResults.replaceChildren(
    el('p', {
      className: 'dev-note',
      text: `Config '${result.configVersion}', ${result.cycles.toLocaleString('en-US')} cycles per strategy, seed ${result.seed}, `
        + `players start at level ${result.level}. Averages per cycle of ${result.stonesPerCycle} placed stones; \u2605 marks the best strategy of a metric.`,
    }),
    el('div', { className: 'dev-scroll' }, metricsTable),
    el('h3', { text: `Acceptance (spec 13.6): ${a.passed ? 'PASS' : 'FAIL'}` }),
    el('ul', { className: 'dev-checks' }, [
      check(a.spamNotBestForCharge, 'spam below the qualifying length is not the best way to earn Charge'),
      check(a.noSingleWinner, 'no single strategy wins every metric'),
      check(a.longWinsRarePotential, 'the longest sequences win the rare potential (best single TOPPLE, top-tier combos)'),
      check(a.mediumWinsProgression, 'a medium strategy wins Charge and Perfect claims (frequent progression)'),
    ]),
  );
}

function runIncentive() {
  return withBusy('Running the incentive simulation with the real rules (this can take a while)...', async () => {
    try {
      const started = performance.now();
      const response = await call('POST', '/api/v1/dev/incentive', {
        config: state.draft,
        cycles: readNumber(ui.incentiveCycles),
        seed: readNumber(ui.incentiveSeed),
        level: readNumber(ui.incentiveLevel),
      }, INCENTIVE_TIMEOUT_MS);
      if (!response.isValid) {
        state.issues = response.issues;
        state.draftValid = false;
        renderIssues();
        setStatus('Fix the draft first: it has errors.');
        return;
      }
      renderIncentive(response.result);
      setStatus(`Incentive simulation: ${response.result.cycles.toLocaleString('en-US')} cycles x ${response.result.strategies.length} strategies `
        + `in ${formatMs(performance.now() - started)}; acceptance ${response.result.acceptance.passed ? 'PASS' : 'FAIL'}.`);
    } catch (error) {
      setStatus(`Incentive simulation failed: ${error.message}`);
    }
  });
}

function playerAction(message, path, body, describe) {
  return withBusy(message, async () => {
    try {
      const result = await call('POST', path, { expectedRevision: state.server.player.revision, ...body });
      state.server.player = result.player || result;
      renderPlayer(state.server.player);
      setStatus(describe(result));
    } catch (error) {
      if (error.status === 409) {
        await recoverFromConflict('The dev player changed meanwhile (the game tab?). The view is refreshed; try again.');
      } else {
        setStatus(error.message);
      }
    }
  });
}

// ---- Wiring ------------------------------------------------------------------------------------

ui.paramGroups.addEventListener('input', onParamInput);
ui.paramGroups.addEventListener('change', onParamInput);
ui.apply.addEventListener('click', apply);
ui.discard.addEventListener('click', () => replaceDraft(state.running, 'Draft discarded: back to the applied values.'));
ui.loadProduction.addEventListener('click', () => {
  const values = clone(state.server.production);
  values.configVersion = state.running.configVersion;
  replaceDraft(values, `Production values (${state.server.productionVersion}) loaded into the draft. Apply to play with them.`);
});
ui.loadFile.addEventListener('click', () => {
  if (state.server && state.server.fileConfig) {
    replaceDraft(state.server.fileConfig, 'The file on disk was loaded into the draft. Apply to play with it.');
  }
});
ui.useJson.addEventListener('click', () => {
  let parsed;
  try {
    parsed = JSON.parse(ui.rawJson.value);
  } catch (error) {
    setStatus(`The JSON does not parse: ${error.message}`);
    return;
  }
  if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
    setStatus('The JSON must be one config object.');
    return;
  }
  replaceDraft(parsed, 'The JSON is now the draft; the odds update in a moment.');
});
ui.runSim.addEventListener('click', runSimulation);
ui.refill.addEventListener('click', () => playerAction('Refilling turns...', '/api/v1/dev/player/refill', {},
  (player) => `Turns refilled: ${player.turnWallet.current} / ${player.turnWallet.capacity}.`));
ui.placeMany.addEventListener('click', () => playerAction('Placing stones with the real PLACE rule...', '/api/v1/dev/player/place-many',
  { count: readNumber(ui.placeCount) }, describePlaced));
ui.resetPlayer.addEventListener('click', () => playerAction('Restarting the dev player...', '/api/v1/dev/player/reset', {},
  (player) => `The dev player restarted with the applied values: ${player.turnWallet.current} / ${player.turnWallet.capacity} turns, empty sequence.`));
ui.runIncentive.addEventListener('click', runIncentive);
ui.grantCharge.addEventListener('click', () => playerAction('Granting Charge...', '/api/v1/dev/player/grant-charge',
  { amount: readNumber(ui.chargeAmount) },
  (player) => `Charge granted: ${player.progression.charge} Charge (lifetime ${player.progression.lifetimeCharge}), level ${player.progression.level}.`));
ui.setLevel.addEventListener('click', () => playerAction('Setting the level...', '/api/v1/dev/player/set-level',
  { level: readNumber(ui.setLevelValue) },
  (player) => `Level set to ${player.progression.level}; the next PLACE draws with its unlocks. A TOPPLE raises it again to what lifetime Charge reaches.`));
ui.giveLegacy.addEventListener('click', () => playerAction('Giving a Legacy item...', '/api/v1/dev/player/give-legacy',
  { itemId: ui.legacyItem.value },
  (player) => {
    const item = player.progression.inventory.find((i) => i.itemId === ui.legacyItem.value);
    return item ? `${item.displayName} is now rank ${item.rank}/${item.maxRank}. Equip it in the game while the sequence is empty.` : 'Legacy item given.';
  }));
ui.newTarget.addEventListener('click', () => playerAction('Drawing a new Perfect target...', '/api/v1/dev/player/new-perfect-target', {},
  (player) => (player.progression.perfectTarget ? `New Perfect target: ${player.progression.perfectTarget.description}.` : 'No Perfect target is possible at this level.')));

// Coming back from the game tab: show its turns, sequence and wallet without losing the draft.
document.addEventListener('visibilitychange', () => {
  if (!document.hidden && !state.busy && state.server) {
    loadState({ keepDraft: true }).catch((error) => setStatus(`Could not refresh: ${error.message}`));
  }
});

async function loadTiming() {
  try {
    const response = await fetch(THEME_URL, { cache: 'no-cache', credentials: 'same-origin' });
    if (!response.ok) {
      throw new Error(`HTTP ${response.status}`);
    }
    return normalizeTheme(await response.json(), componentNames()).theme.timing;
  } catch {
    return normalizeTheme(FALLBACK_THEME_SOURCE, componentNames()).theme.timing;
  }
}

async function start() {
  updateButtons();
  state.timing = await loadTiming();
  try {
    await loadState();
    setStatus('Ready. Change a value to see the odds move; Apply to play with it.');
  } catch (error) {
    setStatus(`Could not load the dev sandbox: ${error.message}`);
  }
}

start();
