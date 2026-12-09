// Visual lab: a presentation-only page to review every stone preset and effect of the visual theme,
// including stone types the game does not enable yet. It never imports the API client: stones,
// ledgers and counters here are synthetic and local to this page.

import { Director, formatAmount } from './presentation/director.js';
import { CueKind, buildToppleScript, deepFreeze } from './presentation/cues.js';
import { componentNames } from './presentation/effects.js';
import { FALLBACK_THEME_SOURCE, normalizeTheme } from './presentation/theme.js';
import { REQUIRED_STONE_TOKENS } from './shared/vocabulary.js';
import { Canvas2DRenderer } from './render/canvas2d-renderer.js';
import { assertRenderer } from './render/contract.js';
import { WebAudioSound } from './render/webaudio-sound.js';

const byId = (id) => document.getElementById(id);
const ui = {
  canvas: byId('lab-track'),
  overlay: byId('lab-overlay'),
  caption: byId('lab-caption'),
  coins: byId('lab-coins'),
  gems: byId('lab-gems'),
  coinsItem: byId('lab-coins-item'),
  gemsItem: byId('lab-gems-item'),
  stats: byId('lab-stats'),
  types: byId('lab-types'),
  quality: byId('lab-quality'),
  sound: byId('lab-sound'),
  reduced: byId('lab-reduced'),
  step: byId('lab-step'),
  stepSmall: byId('lab-step-small'),
  stepLarge: byId('lab-step-large'),
  time: byId('lab-time'),
  view: byId('lab-view'),
  env: byId('lab-env'),
};

// A token without a preset shows the generated fallback look used for future stone types.
const GALLERY = [...REQUIRED_STONE_TOKENS, 'stone-legacy', 'stone-attack', 'stone-shield', 'stone-prism'];
const DEMO = ['stone-gold', 'stone-gold', 'stone-gold', 'stone-lightning', 'stone-chain', 'stone-gem', 'stone-fire', 'stone-mystery', 'stone-wild', 'stone-freeze', 'stone-magnet'];
// Scripted reviews and screenshots: lab.html?view=showcase&env=frozen-kingdom&quality=high&demo=attack&at=900
const params = new URLSearchParams(window.location.search);

const sound = new WebAudioSound();
let director = null;
let renderer = null;
let views = [];
let serial = 0;
let clock = 0;
let last = 0;
let stepping = false;
let frameHandle = 0;
let playing = null;

function mode() {
  const checked = document.querySelector('input[name="lab-mode"]:checked');
  return checked ? checked.value : 'Normal';
}

function stoneView(token, position) {
  serial += 1;
  return {
    instanceId: `lab_${serial}`,
    definitionId: token.replace(/^stone-/, ''),
    position,
    placedAt: '',
    rarity: 'Common',
    visualToken: token,
    isMystery: token === 'stone-mystery',
    guaranteedRewards: [],
  };
}

function setStones(tokens, caption) {
  if (playing) {
    playing.skip();
  }
  director.finishTopple();
  views = tokens.map((token, i) => stoneView(token, i));
  director.showSequence(views);
  applyView(true);
  ui.caption.textContent = caption;
}

/**
 * Camera for reviews. First person is the game's building view; Showcase turns the row a quarter
 * so the modelled stones show their front, end and top faces; Side is the TOPPLE framing.
 */
function applyView(immediate = false) {
  if (!director || director.phase !== 'building') {
    return;
  }
  const camera = director.camera;
  const n = Math.max(1, director.scene.stones.length);
  if (ui.view.value === 'showcase') {
    const last = director.scene.stoneX(n - 1);
    const span = Math.min(last - director.scene.stoneX(0), Number(params.get('span')) || 7.5);
    camera.setTarget({ focusX: last - span / 2, focusY: 0.5, focusZ: 0, distance: 3 + span * 0.55, yawDeg: 28, elevationDeg: 13, fovDeg: 34, roll: 0 }, immediate);
  } else if (ui.view.value === 'side') {
    camera.frameRange(Math.max(0, n - 12), n - 1, immediate);
  } else {
    camera.frameBuilding(director.scene.stones.length, immediate);
  }
}

function setEnvironment(id) {
  if (renderer && typeof renderer.setEnvironment === 'function') {
    renderer.setEnvironment(id);
  }
  if (stepping) {
    draw();
  }
}

/** Plays one of the theme's event effect lists (for example the attack and shield cues) on a stone. */
function playEvent(listName, token) {
  const list = director.theme.events[listName];
  const target = [...views].reverse().find((v) => v.visualToken === token) || views[views.length - 1];
  if (!list || list.length === 0 || !target) {
    return;
  }
  const entity = director.scene.stones[target.position];
  if (!entity) {
    return;
  }
  serial += 1;
  director.fill(entity, 1, `lab|${listName}|${serial}`);
  director.effects.play(list, director.ctx);
  requestFrame();
}

function previewWallet() {
  return ['Coins', 'Gems'].map((rewardType) => ({ rewardType, amount: director.wallet.value(rewardType) }));
}

/** Synthetic run in the shape of the TOPPLE response, timed like the server's TimelineBuilder. */
function syntheticRun(stones) {
  const runId = `lab_run_${serial += 1}`;
  const n = stones.length;
  const interval = Math.max(8, Math.min(450, Math.floor(4500 / n)));
  const ledger = [];
  const events = [];
  stones.forEach((stone, i) => {
    const fallAt = i * interval;
    events.push({ atMs: fallAt, kind: 'StoneFall', stoneInstanceId: stone.instanceId, position: i });
    const mystery = stone.isMystery;
    const gem = stone.visualToken === 'stone-gem';
    const rewardType = gem ? 'Gems' : 'Coins';
    const amount = mystery ? 25 : gem ? 1 : 10;
    const entryId = `${runId}:${String(i).padStart(4, '0')}`;
    ledger.push({ entryId, rewardType, amount, sourceType: mystery ? 'Mystery' : 'Stone', sourceId: stone.instanceId, ruleId: 'lab', isGuaranteed: !mystery });
    events.push({ atMs: fallAt + 220, kind: mystery ? 'MysteryReveal' : 'Reward', stoneInstanceId: stone.instanceId, position: i, entryId, rewardType, amount, outcomeId: mystery ? 'lab' : null });
  });
  const lastFall = (n - 1) * interval;
  events.push({ atMs: lastFall + 900, kind: 'Summary' });
  events.sort((a, b) => a.atMs - b.atMs);
  events.forEach((event, i) => {
    event.sequence = i;
  });
  const totals = [];
  for (const entry of ledger) {
    const total = totals.find((t) => t.rewardType === entry.rewardType);
    if (total) {
      total.amount += entry.amount;
    } else {
      totals.push({ rewardType: entry.rewardType, amount: entry.amount });
    }
  }
  const walletAfter = previewWallet().map((b) => ({ rewardType: b.rewardType, amount: b.amount + (totals.find((t) => t.rewardType === b.rewardType)?.amount || 0) }));
  return {
    runId,
    stones,
    ledger,
    ledgerSummary: { totals },
    timeline: { timelineVersion: 1, normalDurationMs: lastFall + 900, stoneIntervalMs: interval, fallDurationMs: 300, events },
    wallet: walletAfter,
  };
}

async function play(script) {
  playing = director.playScript(script, { grants: true, walletStart: previewWallet() });
  ui.caption.textContent = `${script.mode} presentation of ${script.stoneCount} synthetic stones (${formatAmount(script.durationMs)} ms).`;
  await playing.done;
  playing = null;
}

function topple() {
  if (views.length === 0) {
    return;
  }
  const run = syntheticRun(views);
  play(buildToppleScript(run, { mode: mode(), fastSpeedFactor: 0.4, timing: director.theme.timing }));
}

/** Adds the Combo and Chain cues that Phase 2 and 3 timelines will produce to a normal script. */
function comboAndChain() {
  setStones(DEMO, 'Combo and chain reaction preview (cue kinds reserved for Phase 2 and 3 timelines).');
  const script = buildToppleScript(syntheticRun(views), { mode: mode(), fastSpeedFactor: 0.4, timing: director.theme.timing });
  if (script.speed === 0) {
    play(script);
    return;
  }
  const at = (position, offset) => script.falls[position].atMs + Math.round(offset * script.speed);
  const extra = [
    { kind: CueKind.ComboBonus, atMs: at(2, 260), positions: [0, 1, 2], label: 'STREAK x3', amounts: [{ rewardType: 'Coins', amount: 15 }] },
    { kind: CueKind.ChainReaction, atMs: at(4, 260), sourcePosition: 4, targetPositions: [3], depth: 1 },
    { kind: CueKind.ChainReaction, atMs: at(4, 520), sourcePosition: 3, targetPositions: [2, 1], depth: 2 },
    { kind: CueKind.ChainReaction, atMs: at(4, 780), sourcePosition: 1, targetPositions: [0], depth: 3 },
  ];
  const cues = [...script.cues, ...extra].sort((a, b) => a.atMs - b.atMs);
  play(deepFreeze({ ...script, cues }));
}

function longSequence() {
  const tokens = Array.from({ length: 500 }, (_, i) => GALLERY[(i * 7) % REQUIRED_STONE_TOKENS.length]);
  setStones(tokens, '500 stones: only visible stones are drawn and effects stay inside the particle budget.');
  topple();
}

function buildTypeButtons() {
  const theme = director.theme;
  for (const token of GALLERY) {
    const preset = theme.presets[token];
    const card = document.createElement('div');
    card.className = 'lab-type';
    const title = document.createElement('strong');
    title.textContent = preset ? preset.label : `${token} (fallback)`;
    const place = document.createElement('button');
    place.type = 'button';
    place.textContent = 'Place';
    place.addEventListener('click', () => {
      if (playing) {
        return;
      }
      const view = stoneView(token, views.length);
      views = [...views, view];
      director.placeStone(view, { mode: mode(), fastSpeedFactor: 0.4 });
      if (ui.view.value !== 'first') {
        applyView();
      }
      requestFrame();
    });
    const power = document.createElement('button');
    power.type = 'button';
    power.textContent = 'Power';
    power.addEventListener('click', () => {
      const target = [...views].reverse().find((v) => v.visualToken === token);
      if (target) {
        director.previewEffect(target.position, 'power');
        requestFrame();
      }
    });
    card.append(title, place, power);
    if (preset && preset.suspense.length > 0) {
      const suspense = document.createElement('button');
      suspense.type = 'button';
      suspense.textContent = 'Suspense';
      suspense.addEventListener('click', () => {
        const target = [...views].reverse().find((v) => v.visualToken === token);
        if (target) {
          director.previewEffect(target.position, 'suspense');
          requestFrame();
        }
      });
      card.append(suspense);
    }
    ui.types.append(card);
  }
}

function updateHud() {
  ui.coins.textContent = formatAmount(director.wallet.value('Coins'));
  ui.gems.textContent = formatAmount(director.wallet.value('Gems'));
  ui.stats.textContent = `${director.effects.particles.count} / ${director.effects.particles.capacity}`;
  ui.time.textContent = stepping ? `Step clock at ${formatAmount(Math.round(clock))} ms` : '';
}

function draw() {
  renderer.render(director.update(clock));
  updateHud();
}

function loop(now) {
  frameHandle = 0;
  if (stepping) {
    return;
  }
  clock += last ? Math.min(100, now - last) : 16;
  last = now;
  draw();
  frameHandle = requestAnimationFrame(loop);
}

function requestFrame() {
  if (!frameHandle && !stepping) {
    last = 0;
    frameHandle = requestAnimationFrame(loop);
  }
}

/** Advances the presentation by a fixed amount of time, independent of the display refresh. */
function step(ms) {
  let remaining = ms;
  while (remaining > 0) {
    const delta = Math.min(50, remaining);
    clock += delta;
    remaining -= delta;
    if (remaining > 0) {
      director.update(clock);
    }
  }
  draw();
}

function setStepping(on) {
  stepping = on;
  ui.step.checked = on;
  ui.stepSmall.disabled = !on;
  ui.stepLarge.disabled = !on;
  if (!on) {
    requestFrame();
  } else {
    draw();
  }
}

async function loadTheme() {
  try {
    const response = await fetch('/visual/theme.default.json', { cache: 'no-cache', credentials: 'same-origin' });
    const { theme, issues } = normalizeTheme(await response.json(), componentNames());
    if (issues.length > 0) {
      console.warn('Visual theme issues:', issues);
    }
    return theme;
  } catch (error) {
    console.warn('Visual theme unavailable; using the built-in look.', error);
    return normalizeTheme(FALLBACK_THEME_SOURCE, componentNames()).theme;
  }
}

function anchors() {
  const point = (element) => {
    const rect = element.getBoundingClientRect();
    return { x: rect.left + Math.min(rect.width, 40) / 2, y: rect.top + rect.height / 2 };
  };
  return { Coins: point(ui.coins), Gems: point(ui.gems) };
}

function resize() {
  renderer.resize();
  director.setViewport(renderer.size.width, renderer.size.height);
  applyView(true);
  if (stepping) {
    draw();
  }
}

function fillEnvironments() {
  const ids = Object.keys(director.theme.environments || { meadow: null });
  ui.env.replaceChildren(...ids.map((id) => {
    const option = document.createElement('option');
    option.value = id;
    option.textContent = id.replace(/-/g, ' ');
    return option;
  }));
}

/** Applies URL parameters for scripted reviews; `at` freezes the step clock at that many milliseconds. */
function applyParams() {
  const pick = (select, value) => {
    if (value && [...select.options].some((o) => o.value === value)) {
      select.value = value;
      return true;
    }
    return false;
  };
  if (pick(ui.quality, params.get('quality'))) {
    director.setQuality(ui.quality.value);
    renderer.setQuality(director.quality);
    resize();
  }
  if (pick(ui.env, params.get('env'))) {
    setEnvironment(ui.env.value);
  }
  if (params.get('reduced') === '1') {
    ui.reduced.checked = true;
    director.setReducedMotion(true);
  }
  pick(ui.view, params.get('view'));
  const at = Number(params.get('at'));
  if (Number.isFinite(at) && at > 0) {
    setStepping(true);
  }
  applyView(true);
  const demo = params.get('demo');
  if (demo === 'attack') {
    playEvent('attackCharge', 'stone-attack');
  } else if (demo === 'shield') {
    playEvent('shieldGain', 'stone-shield');
  } else if (demo === 'powers') {
    views.forEach((v) => director.previewEffect(v.position, 'power'));
  } else if (demo === 'topple') {
    topple();
  }
  if (Number.isFinite(at) && at > 0) {
    step(at);
  }
}

async function start() {
  const theme = await loadTheme();
  director = new Director({ theme, sound, canvasRect: () => ui.canvas.getBoundingClientRect(), anchors });
  director.onFlightArrived = (type) => {
    const item = type === 'Coins' ? ui.coinsItem : ui.gemsItem;
    item.classList.remove('bump');
    void item.offsetWidth;
    item.classList.add('bump');
  };
  renderer = assertRenderer(new Canvas2DRenderer());
  renderer.attach({ world: ui.canvas, overlay: ui.overlay });
  director.setQuality(ui.quality.value);
  renderer.setQuality(director.quality);
  fillEnvironments();
  resize();
  buildTypeButtons();
  setStones(GALLERY, 'All stone presets of the visual theme. The last one has no preset and shows the generated fallback.');
  applyParams();
  requestFrame();
}

byId('lab-gallery').addEventListener('click', () => setStones(GALLERY, 'All stone presets of the visual theme.'));
byId('lab-topple').addEventListener('click', () => {
  if (!playing) {
    topple();
  }
});
byId('lab-combo').addEventListener('click', () => {
  if (!playing) {
    comboAndChain();
  }
});
byId('lab-long').addEventListener('click', () => {
  if (!playing) {
    longSequence();
  }
});
ui.quality.addEventListener('change', () => {
  director.setQuality(ui.quality.value);
  renderer.setQuality(director.quality);
  resize();
});
ui.view.addEventListener('change', () => {
  applyView();
  requestFrame();
});
ui.env.addEventListener('change', () => {
  setEnvironment(ui.env.value);
  requestFrame();
});
byId('lab-attack').addEventListener('click', () => playEvent('attackCharge', 'stone-attack'));
byId('lab-shield').addEventListener('click', () => playEvent('shieldGain', 'stone-shield'));
ui.sound.addEventListener('change', () => {
  ui.sound.checked = sound.setEnabled(ui.sound.checked);
});
ui.reduced.addEventListener('change', () => director.setReducedMotion(ui.reduced.checked));
ui.step.addEventListener('change', () => setStepping(ui.step.checked));
ui.stepSmall.addEventListener('click', () => step(50));
ui.stepLarge.addEventListener('click', () => step(250));
window.addEventListener('resize', () => {
  if (renderer) {
    resize();
  }
});

// Scripted reviews (and screenshots) drive the lab through this hook with a deterministic clock.
window.dominoLab = {
  ready: start().then(() => true),
  setStepping,
  step,
  topple,
  comboAndChain,
  longSequence,
  gallery: () => setStones(GALLERY, 'All stone presets of the visual theme.'),
  setView: (value) => {
    ui.view.value = value;
    applyView(true);
  },
  setEnvironment: (id) => {
    ui.env.value = id;
    setEnvironment(id);
  },
  playEvent,
  setMode: (value) => {
    const input = document.querySelector(`input[name="lab-mode"][value="${value}"]`);
    if (input) {
      input.checked = true;
    }
  },
  previewEffect: (position, list) => director.previewEffect(position, list),
  stats: () => ({ ...director.stats, presented: director.stats.presented.size, particles: director.effects.particles.count, phase: director.phase }),
};
