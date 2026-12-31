// Browser presentation specs. Executed by the spec runner (VIS-03) in the approved browser, headless
// and offline, against TOPPLE responses produced by the real server code (/specs/fixtures.json).
// Every spec drives the presentation with a deterministic clock; none depends on display timing.

import { CueKind, PresentationError, buildPlaceCue, buildToppleScript, deepFreeze, speedFor } from '/js/presentation/cues.js';
import { Director, formatHudAmount } from '/js/presentation/director.js';
import { componentNames } from '/js/presentation/effects.js';
import { normalizeTheme, presetFor } from '/js/presentation/theme.js';
import { QualityController } from '/js/presentation/quality.js';
import { PSEUDO_LOCALE, applyTranslations, isRtl, normalizeLocale, setLocale, t, tn } from '/js/i18n.js';
import { contactAngle } from '/js/presentation/scene.js';
import { Canvas2DRenderer } from '/js/render/canvas2d-renderer.js';
import { assertRenderer, missingVocabulary, supportsEnvironments } from '/js/render/contract.js';
import { Scenery } from '/js/render/scenery.js';
import {
  drawClosedTile, drawOpenTile, gridLayout, hitTest, stripLayout, tileRect, visibleTiles,
} from '/js/render/sequence-strip.js';
import { depthOf, distanceOf, project } from '/js/shared/projection.js';
import { QUALITY_TIERS, REQUIRED_STONE_TOKENS } from '/js/shared/vocabulary.js';
import { ApiError, submitWithRetry } from '/js/api.js';
import { startLine } from '/js/line/line-mode.js';
import { AutoPlace } from '/js/ui/auto-place.js';
import { SequencePanel } from '/js/ui/sequence-panel.js';
import { RecordingRenderer } from './recording-renderer.js';

const FRAME_MS = 16;
const MODES = ['Normal', 'Fast', 'Skip'];
const results = [];

class SpecFailure extends Error {}

function check(condition, message) {
  if (!condition) {
    throw new SpecFailure(message);
  }
}

function equal(expected, actual, what) {
  if (expected !== actual) {
    throw new SpecFailure(`${what}: expected <${expected}> but was <${actual}>`);
  }
}

function throwsPresentationError(action, what) {
  try {
    action();
  } catch (error) {
    if (error instanceof PresentationError) {
      return;
    }
    throw new SpecFailure(`${what}: expected PresentationError but got ${error && error.name}: ${error && error.message}`);
  }
  throw new SpecFailure(`${what}: expected PresentationError but nothing was thrown`);
}

function spec(id, title, body) {
  const started = performance.now();
  try {
    body();
    results.push({ id, title, passed: true, message: '', ms: Math.round(performance.now() - started) });
  } catch (error) {
    const message = error instanceof SpecFailure ? error.message : `${error && error.name}: ${error && error.message}\n${error && error.stack}`;
    results.push({ id, title, passed: false, message, ms: Math.round(performance.now() - started) });
  }
}

function amountOf(wallet, type) {
  const entry = (wallet || []).find((b) => b.rewardType === type);
  return entry ? entry.amount : 0;
}

function soundRecorder() {
  const played = [];
  return { played, play: (name) => played.push(name) };
}

/** A scheduler driven by the spec: `advance(ms)` runs every task due by then, in time order. */
function manualClock() {
  let now = 0;
  let nextId = 0;
  const tasks = new Map();
  return {
    schedule: (fn, ms) => {
      nextId += 1;
      tasks.set(nextId, { fn, at: now + ms });
      return nextId;
    },
    cancel: (id) => tasks.delete(id),
    advance(ms) {
      const end = now + ms;
      for (;;) {
        let due = null;
        for (const [id, task] of tasks) {
          if (task.at <= end && (due === null || task.at < due[1].at)) {
            due = [id, task];
          }
        }
        if (due === null) {
          break;
        }
        tasks.delete(due[0]);
        now = due[1].at;
        due[1].fn();
      }
      now = end;
    },
    get pending() {
      return tasks.size;
    },
  };
}

function newDirector(theme, options = {}) {
  const director = new Director({
    theme,
    sound: options.sound || null,
    canvasRect: () => ({ left: 0, top: 0 }),
    anchors: () => ({ Coins: { x: 400, y: 8 }, Gems: { x: 520, y: 8 } }),
    reducedMotion: options.reducedMotion === true,
  });
  director.setViewport(960, 320);
  if (options.quality) {
    director.setQuality(options.quality);
  }
  return director;
}

/** Steps the presentation until it finishes; `onFrame(now)` runs after every frame. */
function runToEnd(director, start, onFrame) {
  let now = start;
  const limit = start + 120000;
  while (director.playing && now < limit) {
    now += FRAME_MS;
    director.update(now);
    if (onFrame) {
      onFrame(now);
    }
  }
  check(!director.playing, 'the presentation finished within two minutes of presentation time');
  return now;
}

function timing(theme) {
  return theme.timing;
}

/** Sends one intent through submitWithRetry against scripted answers, without waiting between attempts. */
async function collectRetries(answers) {
  const sent = [];
  const api = {
    submit: (intent) => {
      sent.push(intent);
      const answer = answers[sent.length - 1];
      return answer instanceof Error ? Promise.reject(answer) : Promise.resolve(answer);
    },
  };
  try {
    return { sent, result: await submitWithRetry(api, { key: 'k' }, () => Promise.resolve()) };
  } catch (error) {
    return { sent, error };
  }
}

async function main() {
  const fixtures = await (await fetch('/specs/fixtures.json', { cache: 'no-store' })).json();
  const rawTheme = await (await fetch('/visual/theme.default.json', { cache: 'no-store' })).json();
  const indexHtml = await (await fetch('/index.html', { cache: 'no-store' })).text();
  const { theme, issues } = normalizeTheme(rawTheme, componentNames());
  const fixture = (name) => fixtures.runs.find((f) => f.name === name);
  const runs = fixtures.runs;

  spec('JS-THEME-01', 'The shipped theme is valid, complete and references only registered effect components', () => {
    equal(0, issues.length, `theme issues: ${issues.join('; ')}`);
    const known = new Set(componentNames());
    for (const token of REQUIRED_STONE_TOKENS) {
      check(theme.presets[token] !== undefined, `preset for ${token}`);
    }
    const lists = [];
    for (const [token, preset] of Object.entries(theme.presets)) {
      for (const list of ['idle', 'place', 'power', 'suspense']) {
        lists.push(...preset[list].map((s) => [`${token}.${list}`, s.component]));
      }
    }
    for (const [name, list] of Object.entries(theme.events)) {
      lists.push(...list.map((s) => [`events.${name}`, s.component]));
    }
    for (const [where, component] of lists) {
      check(known.has(component), `${where} uses unknown component ${component}`);
    }
    check(Object.isFrozen(theme) && Object.isFrozen(theme.presets['stone-gold'].power), 'the normalized theme is frozen');
  });

  spec('JS-HUD-01', 'HUD amounts stay short enough for four pills: exact below a million, compact above', () => {
    equal('999,999', formatHudAmount(999_999), 'a six-digit amount stays exact');
    equal('1M', formatHudAmount(1_000_000), 'a round million drops the fraction');
    equal('1.2M', formatHudAmount(1_234_567), 'a fractional million keeps one digit');
    equal('123M', formatHudAmount(123_456_789), 'three digits drop the fraction');
    equal('1.2B', formatHudAmount(1_234_567_890), 'billions use their own suffix');
  });

  spec('JS-THEME-02', 'Unknown stone types get a distinguishable fallback; invalid theme values are clamped or dropped', () => {
    const a = presetFor(theme, 'stone-future-a', false);
    const b = presetFor(theme, 'stone-future-b', false);
    const mystery = presetFor(theme, 'stone-future-c', true);
    check(a.material.base !== b.material.base, 'two unknown types look different');
    check(a.material.base !== theme.presets.default.material.base, 'an unknown type is tinted');
    equal('question', mystery.symbol.shape, 'an unknown Mystery type keeps the question mark');
    const broken = normalizeTheme({
      quality: { low: { maxParticles: 999999 } },
      presets: { 'stone-x': { material: { base: 'red' }, power: [{ component: 'teleport' }, { component: 'burst', count: -5 }] } },
    }, componentNames());
    check(broken.issues.some((i) => i.includes('clamped')), 'out-of-range numbers are clamped');
    check(broken.issues.some((i) => i.includes("unknown component 'teleport'")), 'unknown components are dropped');
    check(broken.issues.some((i) => i.includes('material.base')), 'invalid colors are replaced');
    equal(1, broken.theme.presets['stone-x'].power.length, 'only the valid effect remains');
    equal(0, broken.theme.presets['stone-x'].power[0].count, 'the negative count is clamped to 0');
    check(broken.theme.presets.default !== undefined, 'a default preset always exists');
  });

  spec('I18N-01', 'Localization foundation: tags normalize, {vars} interpolate, plurals select, pseudo marks text, RTL flips dir, and application is text-only', () => {
    equal('en', normalizeLocale('EN-us'), 'a tag normalizes to its base');
    equal('en', normalizeLocale('xx'), 'an unknown locale falls back to English');
    equal(PSEUDO_LOCALE, normalizeLocale('en-X-Pseudo'), 'the pseudo locale is recognized');
    equal('You are offline', t('offline.title'), 'a catalogue string');
    equal('5 stones', t('topple.stones.other', { count: 5 }), 'interpolation');
    equal('1 stone', tn('topple.stones', 1), 'singular plural form');
    equal('3 stones', tn('topple.stones', 3), 'other plural form');
    equal('missing.key', t('missing.key'), 'a missing key is visible, not a crash');
    equal('[!! You are offline !!]', t('offline.title', {}, PSEUDO_LOCALE), 'pseudo wraps every string');
    check(isRtl('ar-EG') && !isRtl('en'), 'RTL detection');
    const lang = document.documentElement.lang;
    equal('ar', setLocale('ar'), 'a supported RTL locale applies');
    equal('rtl', document.documentElement.dir, 'dir becomes rtl');
    setLocale('en');
    equal('ltr', document.documentElement.dir, 'and back to ltr');
    setLocale(lang || 'en');
    const host = document.createElement('div');
    host.innerHTML = '<p data-i18n="offline.title"><img alt="x"></p><p id="plain">keep</p>';
    equal(1, applyTranslations(host), 'one tagged node');
    equal('You are offline', host.firstChild.textContent, 'the translation is applied as text');
    equal(0, host.firstChild.children.length, 'markup inside the node is replaced, never kept');
    equal('keep', host.querySelector('#plain').textContent, 'untagged content is untouched');
  });
  spec('JS-THEME-03', 'Unknown theme sections and text keys are reported and dropped, so dead configuration never ships', () => {
    const dead = normalizeTheme({ text: { topple: 'TOPPLE!', replay: 'REPLAY' }, replay: 'x' }, componentNames());
    check(dead.issues.some((i) => i.includes('unknown theme section')), 'an unknown section is reported');
    check(dead.issues.some((i) => i.includes('text.replay')), 'an unknown text key is reported');
    equal(undefined, dead.theme.text.replay, 'the unknown text key is dropped');
    equal('TOPPLE!', dead.theme.text.topple, 'known text keys are kept');
  });

  spec('JS-CUE-01', 'Building a script is pure: deterministic, frozen output, input never mutated', () => {
    for (const f of runs) {
      const before = JSON.stringify(f.run);
      const frozen = deepFreeze(structuredClone(f.run));
      for (const mode of MODES) {
        const a = buildToppleScript(frozen, { mode, fastSpeedFactor: 0.4, timing: timing(theme) });
        const b = buildToppleScript(frozen, { mode, fastSpeedFactor: 0.4, timing: timing(theme) });
        equal(JSON.stringify(a), JSON.stringify(b), `${f.name} ${mode}: deterministic`);
        check(Object.isFrozen(a) && Object.isFrozen(a.cues) && (a.cues.length === 0 || Object.isFrozen(a.cues[0])), `${f.name} ${mode}: frozen`);
      }
      equal(before, JSON.stringify(f.run), `${f.name}: input unchanged`);
    }
  });

  spec('JS-CUE-02', 'Every committed ledger entry is presented exactly once with its committed type and amount, in every mode', () => {
    for (const f of runs) {
      const ledger = new Map(f.run.ledger.map((e) => [e.entryId, e]));
      for (const mode of MODES) {
        const script = buildToppleScript(f.run, { mode, fastSpeedFactor: 0.4, timing: timing(theme) });
        equal(ledger.size, script.rewards.length, `${f.name} ${mode}: presented rewards`);
        const seen = new Set();
        for (const reward of script.rewards) {
          const entry = ledger.get(reward.entryId);
          check(entry !== undefined, `${f.name} ${mode}: ${reward.entryId} is in the ledger`);
          check(!seen.has(reward.entryId), `${f.name} ${mode}: ${reward.entryId} presented once`);
          seen.add(reward.entryId);
          equal(entry.rewardType, reward.rewardType, `${f.name} ${mode}: type of ${reward.entryId}`);
          equal(entry.amount, reward.amount, `${f.name} ${mode}: amount of ${reward.entryId}`);
          check(reward.amount > 0, 'presented amounts are positive');
        }
        const rewardCues = script.cues.filter((c) => c.kind === CueKind.Reward || c.kind === CueKind.MysteryReveal);
        equal(mode === 'Skip' ? 0 : ledger.size, rewardCues.length, `${f.name} ${mode}: timed reward cues`);
        equal(new Set(rewardCues.map((c) => c.entryId)).size, rewardCues.length, `${f.name} ${mode}: no reward cue repeats`);
        const committed = JSON.stringify([...f.run.ledgerSummary.totals].sort((x, y) => (x.rewardType < y.rewardType ? -1 : 1)));
        equal(committed, JSON.stringify(script.totals), `${f.name} ${mode}: totals equal the committed totals`);
        for (const cue of rewardCues.filter((c) => c.kind === CueKind.MysteryReveal)) {
          check(cue.amount > 0, 'Mystery reveals are strictly positive');
        }
      }
    }
  });

  spec('JS-CUE-03', 'Fast takes at most 40% of Normal; Normal stays near the 3-6 s target; Skip has no timed cues', () => {
    for (const f of runs) {
      const normal = buildToppleScript(f.run, { mode: 'Normal', fastSpeedFactor: 0.4, timing: timing(theme) });
      const fast = buildToppleScript(f.run, { mode: 'Fast', fastSpeedFactor: 0.4, timing: timing(theme) });
      const skip = buildToppleScript(f.run, { mode: 'Skip', fastSpeedFactor: 0.4, timing: timing(theme) });
      check(fast.durationMs <= normal.durationMs * 0.4 + 4, `${f.name}: Fast ${fast.durationMs} ms vs Normal ${normal.durationMs} ms`);
      check(normal.durationMs <= 2800, `${f.name}: Normal ${normal.durationMs} ms`);
      check(fast.durationMs <= Math.round(2800 * 0.4) + 4, `${f.name}: Fast ${fast.durationMs} ms`);
      equal(0, skip.cues.length, `${f.name}: Skip cues`);
      const order = normal.cues.map((c) => c.atMs);
      check(order.every((t, i) => i === 0 || t >= order[i - 1]), `${f.name}: cues are time ordered`);
    }
    equal(0, speedFor('Skip', 0.4), 'Skip speed');
    equal(0.4, speedFor('Fast', 0.9), 'Fast never exceeds 40%');
  });

  spec('JS-CUE-04', 'A run whose timeline disagrees with its ledger is refused instead of being presented', () => {
    const base = fixture('mixed').run;
    const mutate = (edit) => {
      const copy = structuredClone(base);
      edit(copy);
      return copy;
    };
    const options = { mode: 'Normal', fastSpeedFactor: 0.4, timing: timing(theme) };
    const rewardEvent = (run) => run.timeline.events.find((e) => e.kind === 'Reward');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { rewardEvent(r).amount += 1; }), options), 'inflated timeline amount');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { rewardEvent(r).entryId = 'forged:0001'; }), options), 'entry missing from the ledger');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events.push({ ...rewardEvent(r), atMs: 99999 }); }), options), 'entry presented twice');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events = r.timeline.events.filter((e) => e !== rewardEvent(r)); }), options), 'entry never presented');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.ledger[0].amount = 0; }), options), 'non-positive ledger amount');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.ledgerSummary.totals[0].amount += 5; }), options), 'totals differ from the ledger');
    const mystery = base.timeline.events.find((e) => e.kind === 'MysteryReveal');
    if (mystery) {
      throwsPresentationError(() => buildToppleScript(mutate((r) => {
        const event = r.timeline.events.find((e) => e.entryId === mystery.entryId);
        event.amount = -event.amount;
      }), options), 'negative Mystery reveal');
    }
    throwsPresentationError(() => buildToppleScript(base, { ...options, mode: 'Turbo' }), 'unknown mode');
  });

  spec('JS-CUE-05', 'Unknown future timeline kinds are reported and ignored, never fatal', () => {
    const run = structuredClone(fixture('mixed').run);
    run.timeline.events.push({ sequence: 999, atMs: 10, kind: 'SplitterBranch', stoneInstanceId: null, position: null });
    const script = buildToppleScript(run, { mode: 'Normal', fastSpeedFactor: 0.4, timing: timing(theme) });
    equal('SplitterBranch', script.ignoredKinds.join(','), 'ignored kinds');
    equal(run.ledger.length, script.rewards.length, 'rewards still presented');
  });

  spec('JS-CUE-06', 'Combos are announced once at their anchor stone with exactly their committed grants; forged combos are refused', () => {
    const f = fixture('combo');
    const options = (mode) => ({ mode, fastSpeedFactor: 0.4, timing: timing(theme) });
    const sourceOf = new Map(f.run.ledger.map((e) => [e.entryId, e.sourceType]));
    check(f.run.combos.length > 0, 'the combo fixture has combos');
    for (const mode of MODES) {
      const script = buildToppleScript(f.run, options(mode));
      equal(f.run.combos.length, script.combos.length, `${mode}: every combo is listed`);
      const cues = script.cues.filter((c) => c.kind === CueKind.ComboBonus);
      equal(mode === 'Skip' ? 0 : f.run.combos.length, cues.length, `${mode}: one banner per combo`);
      const finale = script.cues.find((c) => c.kind === CueKind.Finale);
      for (const cue of cues) {
        const combo = f.run.combos.find((c) => c.achievementId === cue.achievementId);
        check(combo !== undefined, `${mode}: ${cue.achievementId} is a committed combo`);
        equal(combo.anchorPosition, cue.position, `${mode}: ${cue.achievementId} anchor`);
        equal(JSON.stringify(combo.positions), JSON.stringify(cue.positions), `${mode}: ${cue.achievementId} stones`);
        const grants = script.cues.filter((c) => c.kind === CueKind.Reward && sourceOf.get(c.entryId) === 'Combo' && c.position === cue.position);
        check(grants.length > 0 && grants.every((g) => g.atMs === cue.atMs), `${mode}: ${cue.achievementId} grants arrive with its banner`);
        check(finale.atMs > cue.atMs, `${mode}: the finale follows ${cue.achievementId}`);
      }
    }
    const mutate = (edit) => {
      const copy = structuredClone(f.run);
      edit(copy);
      return copy;
    };
    const bonus = (run) => run.timeline.events.find((e) => e.kind === 'ComboBonus');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.combos[0].rewards[0].amount += 1; }), options('Normal')), 'banner amount differs from the grants');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { bonus(r).outcomeId = 'forged@0'; }), options('Normal')), 'unknown combo');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events.push({ ...bonus(r), atMs: 99999 }); }), options('Normal')), 'combo announced twice');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events = r.timeline.events.filter((e) => e.kind !== 'ComboBonus'); }), options('Normal')), 'combo never announced');
  });

  spec('JS-CUE-07', 'Every committed reaction firing is shown once, its grants landing on its targets with it; forged firings are refused; a stone\'s power stays with its own activation', () => {
    const f = fixture('reaction');
    const options = (mode) => ({ mode, fastSpeedFactor: 0.4, timing: timing(theme) });
    const firings = f.run.reactions;
    const keyOf = (instanceId, depth, abilityId, targets) => `${instanceId}|${depth}|${abilityId}|${targets.join(',')}`;
    const ruleOf = (event) => `reaction:${String(event).padStart(4, '0')}`;
    check(firings.some((r) => r.depth >= 3), 'the reaction fixture chains three levels deep');
    for (const mode of MODES) {
      const script = buildToppleScript(f.run, options(mode));
      equal(firings.length, script.reactions.length, `${mode}: every firing is listed`);
      const cues = script.cues.filter((c) => c.kind === CueKind.ChainReaction);
      equal(mode === 'Skip' ? 0 : firings.length, cues.length, `${mode}: one cue per firing`);
      if (mode === 'Skip') {
        continue;
      }
      const grantCue = new Map(script.cues.filter((c) => c.kind === CueKind.Reward).map((c) => [c.entryId, c]));
      const finale = script.cues.find((c) => c.kind === CueKind.Finale);
      for (const burst of firings) {
        const times = new Set();
        burst.events.forEach((event, k) => {
          const grants = f.run.ledger.filter((e) => e.sourceType === 'Reaction' && e.ruleId === ruleOf(event));
          check(grants.length > 0, `${mode}: effect ${event} of firing ${burst.index} granted something`);
          for (const grant of grants) {
            const cue = grantCue.get(grant.entryId);
            equal(burst.targetPositions[k], cue.position, `${mode}: ${grant.entryId} lands on its target`);
            times.add(cue.atMs);
          }
        });
        equal(1, times.size, `${mode}: the grants of firing ${burst.index} arrive together`);
        const [time] = times;
        const key = keyOf(burst.sourceStoneId, burst.depth, burst.abilityId, burst.targetPositions);
        check(cues.some((c) => c.atMs === time && keyOf(c.instanceId, c.depth, c.abilityId, c.targetPositions) === key), `${mode}: firing ${burst.index} is shown with its grants`);
        check(finale.atMs > time, `${mode}: the finale follows firing ${burst.index}`);
      }
    }
    // A stone's power is its own activation: never before it starts to fall, never moved by a grant from elsewhere.
    const ownSources = new Set(['Stone', 'Mystery']);
    for (const g of runs) {
      const sourceOf = new Map(g.run.ledger.map((e) => [e.entryId, e.sourceType]));
      for (const mode of ['Normal', 'Fast']) {
        const script = buildToppleScript(g.run, options(mode));
        const ownAt = new Map();
        for (const c of script.cues) {
          if ((c.kind === CueKind.Reward || c.kind === CueKind.MysteryReveal) && ownSources.has(sourceOf.get(c.entryId))) {
            ownAt.set(c.position, Math.min(ownAt.has(c.position) ? ownAt.get(c.position) : Infinity, c.atMs));
          }
        }
        for (const power of script.cues.filter((c) => c.kind === CueKind.StonePower)) {
          const where = `${g.name} ${mode}: the power of #${power.position + 1}`;
          check(power.atMs >= script.falls[power.position].atMs, `${where} plays after its fall starts`);
          if (ownAt.has(power.position)) {
            equal(ownAt.get(power.position), power.atMs, `${where} plays with its own reward`);
          }
        }
      }
    }
    const mutate = (edit) => {
      const copy = structuredClone(f.run);
      edit(copy);
      return copy;
    };
    const firing = (run) => run.timeline.events.find((e) => e.kind === 'ChainReaction');
    const unreached = (run) => {
      const event = firing(run);
      return run.stones.map((s) => s.position).find((p) => p !== event.position && !event.targetPositions.includes(p));
    };
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events.push({ ...firing(r), atMs: 99999 }); }), options('Normal')), 'firing shown twice');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { firing(r).targetPositions = [unreached(r)]; }), options('Normal')), 'firing at a stone it never reached');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { firing(r).depth += 1; }), options('Normal')), 'forged depth');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { firing(r).targetPositions = [firing(r).position]; }), options('Normal')), 'a stone reacting on itself');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events = r.timeline.events.filter((e) => e.kind !== 'ChainReaction'); }), options('Normal')), 'firings never shown');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.reactions = []; }), options('Normal')), 'firings that were never committed');
  });

  spec('JS-DIR-01', 'The displayed wallet ends exactly on the committed wallet in every mode and after a skip at any moment', () => {
    for (const f of runs) {
      const types = [...new Set([...f.walletBefore, ...f.run.wallet].map((b) => b.rewardType))];
      const plans = [...MODES.map((mode) => ({ mode, skipAfter: -1 })), ...[0, 5, 37, 120].map((frames) => ({ mode: 'Normal', skipAfter: frames }))];
      for (const plan of plans) {
        const director = newDirector(theme);
        const handle = director.playTopple(f.run, { mode: plan.mode, fastSpeedFactor: 0.4, grants: true, walletStart: f.walletBefore });
        if (plan.skipAfter === 0) {
          handle.skip();
        }
        let frames = 0;
        const last = new Map(types.map((t) => [t, amountOf(f.walletBefore, t)]));
        runToEnd(director, 0, () => {
          frames += 1;
          for (const type of types) {
            const value = director.wallet.value(type);
            check(value >= last.get(type), `${f.name} ${plan.mode}: ${type} never decreases`);
            check(value <= amountOf(f.run.wallet, type), `${f.name} ${plan.mode}: ${type} never exceeds the committed wallet`);
            last.set(type, value);
          }
          if (frames === plan.skipAfter) {
            handle.skip();
          }
        });
        check(!director.wallet.revealing, `${f.name} ${plan.mode}: reveal finished`);
        for (const type of types) {
          equal(amountOf(f.run.wallet, type), director.wallet.value(type), `${f.name} ${plan.mode} skip@${plan.skipAfter}: final ${type}`);
        }
      }
    }
  });

  spec('JS-DIR-02', 'A saved replay never changes the displayed wallet', () => {
    const f = fixture('mixed');
    for (const mode of MODES) {
      const director = newDirector(theme);
      director.wallet.set(f.run.wallet);
      director.playTopple(f.run, { mode, fastSpeedFactor: 0.4, grants: false });
      runToEnd(director, 0, () => {
        check(!director.wallet.revealing, `${mode}: a replay never reveals`);
        for (const b of f.run.wallet) {
          equal(b.amount, director.wallet.value(b.rewardType), `${mode}: ${b.rewardType} during the replay`);
        }
      });
      equal(0, director.effects.activeFlights, `${mode}: no reward flights for a replay`);
    }
  });

  spec('JS-DIR-03', 'Presenting a run never mutates it, and every reward cue fires exactly once', () => {
    for (const f of runs) {
      const original = JSON.stringify(f.run);
      const frozen = deepFreeze(structuredClone(f.run));
      for (const mode of ['Normal', 'Fast']) {
        const director = newDirector(theme);
        const fired = new Map();
        director.onCue = (cue) => {
          if (cue.entryId && (cue.kind === CueKind.Reward || cue.kind === CueKind.MysteryReveal)) {
            fired.set(cue.entryId, (fired.get(cue.entryId) || 0) + 1);
          }
        };
        director.playTopple(frozen, { mode, fastSpeedFactor: 0.4, grants: true, walletStart: f.walletBefore });
        runToEnd(director, 0);
        equal(f.run.ledger.length, fired.size, `${f.name} ${mode}: reward cues`);
        check([...fired.values()].every((n) => n === 1), `${f.name} ${mode}: each reward cue fired once`);
        equal(f.run.ledger.length, director.stats.presented.size, `${f.name} ${mode}: presented entries`);
      }
      equal(original, JSON.stringify(frozen), `${f.name}: unchanged after presentation`);
    }
  });

  spec('JS-DIR-04', 'A 500-stone TOPPLE stays inside every budget on every quality tier and always completes', () => {
    const f = fixture('long');
    equal(500, f.run.stones.length, 'long fixture size');
    for (const tier of QUALITY_TIERS) {
      const director = newDirector(theme, { quality: tier });
      const q = theme.quality[tier];
      director.playTopple(f.run, { mode: 'Normal', fastSpeedFactor: 0.4, grants: true, walletStart: f.walletBefore });
      let maxVisible = 0;
      runToEnd(director, 0, () => {
        const fx = director.effects;
        check(fx.particles.count <= fx.particles.capacity, `${tier}: particles within capacity`);
        check(fx.activeFlights <= q.maxFlyingIcons, `${tier}: flights within budget`);
        check(fx.popups.activeCount <= q.maxPopups, `${tier}: popups within budget`);
        maxVisible = Math.max(maxVisible, director.frame.last - director.frame.first + 1);
      });
      equal(q.maxParticles, director.effects.particles.capacity, `${tier}: pool capacity`);
      check(director.stats.slowmoMs <= theme.timing.suspenseBudgetMs + FRAME_MS, `${tier}: slow motion ${director.stats.slowmoMs} ms within budget`);
      check(maxVisible <= theme.camera.maxVisibleStones + 12, `${tier}: at most ${maxVisible} stones drawn at once`);
      equal(500, director.stats.presented.size, `${tier}: every reward presented`);
      check(director.stats.powerLite > 0, `${tier}: dense moments degrade to lite effects`);
    }
  });


  spec('JS-TIME-02', 'A huge TOPPLE presentation is capped at 2.8 s Normal and 1.12 s Fast, preserving order', () => {
    const f = fixture('long');
    const stones = [...f.run.stones];
    for (let i = stones.length; i < 2000; i += 1) {
      stones.push({ ...f.run.stones[i % f.run.stones.length], instanceId: `extra-${i}`, position: i });
    }
    const run = { ...f.run, stones, timeline: { ...f.run.timeline, stoneIntervalMs: 100 } };
    const normal = buildToppleScript(run, { mode: 'Normal', fastSpeedFactor: 0.4, timing: timing(theme) });
    const fast = buildToppleScript(run, { mode: 'Fast', fastSpeedFactor: 0.4, timing: timing(theme) });
    equal(2000, normal.falls.length, 'every stone has a fall');
    check(normal.durationMs <= 2800, `Normal ${normal.durationMs} ms is capped`);
    check(fast.durationMs <= Math.round(2800 * 0.4) + 4, `Fast ${fast.durationMs} ms is capped`);
    check(normal.cues.length >= 2000, 'every cue is still present');
    check(normal.cues.every((c, i) => i === 0 || c.atMs >= normal.cues[i - 1].atMs), 'cues stay ordered');
    equal(0, buildToppleScript(run, { mode: 'Skip', fastSpeedFactor: 0.4, timing: timing(theme) }).durationMs, 'Skip stays instant');
  });

  spec('JS-DIR-05', 'The presentation is renderer independent: Canvas 2D and a recording adapter see identical cues', () => {
    const f = fixture('mixed');
    const play = (renderer) => {
      assertRenderer(renderer);
      const director = newDirector(theme);
      const cues = [];
      director.onCue = (cue) => cues.push(`${cue.kind}@${cue.atMs}:${cue.position ?? ''}`);
      renderer.attach({ world: document.getElementById('world'), overlay: document.getElementById('overlay') });
      renderer.setQuality(director.quality);
      director.playTopple(f.run, { mode: 'Normal', fastSpeedFactor: 0.4, grants: true, walletStart: f.walletBefore });
      let now = 0;
      while (director.playing) {
        now += FRAME_MS;
        renderer.render(director.update(now));
      }
      renderer.dispose();
      return { cues: cues.join('|'), coins: director.wallet.value('Coins'), gems: director.wallet.value('Gems') };
    };
    const canvas = play(new Canvas2DRenderer());
    const recorder = new RecordingRenderer();
    const recorded = play(recorder);
    equal(canvas.cues, recorded.cues, 'cue sequence');
    equal(canvas.coins, recorded.coins, 'final coins');
    equal(canvas.gems, recorded.gems, 'final gems');
    check(recorder.frames > 0 && recorder.phases.has('toppling'), 'the recording adapter received frames');
  });

  spec('JS-DIR-06', 'Reduced motion: no camera shake, focus or slow motion, and every reward is still presented', () => {
    const f = fixture('mixed');
    const director = newDirector(theme, { reducedMotion: true });
    director.playTopple(f.run, { mode: 'Normal', fastSpeedFactor: 0.4, grants: true, walletStart: f.walletBefore });
    runToEnd(director, 0, () => {
      check(director.camera.state.shakeX === 0 && director.camera.state.shakeY === 0, 'no shake');
      check(director.camera.pulse === null, 'no focus pulse');
      check(director.slowmo === null, 'no slow motion');
    });
    equal(f.run.ledger.length, director.stats.presented.size, 'presented entries');
    for (const b of f.run.wallet) {
      equal(b.amount, director.wallet.value(b.rewardType), `final ${b.rewardType}`);
    }
  });

  spec('JS-DIR-07', 'PLACE entrances are timed by mode and never wait on the player', () => {
    const stone = fixture('mixed').run.stones[0];
    equal(theme.timing.placeEntryMs, buildPlaceCue(stone, { mode: 'Normal', fastSpeedFactor: 0.4, timing: theme.timing }).durationMs, 'Normal entrance');
    equal(Math.round(theme.timing.placeEntryMs * 0.4), buildPlaceCue(stone, { mode: 'Fast', fastSpeedFactor: 0.4, timing: theme.timing }).durationMs, 'Fast entrance');
    equal(0, buildPlaceCue(stone, { mode: 'Skip', fastSpeedFactor: 0.4, timing: theme.timing }).durationMs, 'Skip entrance');
    for (const mode of MODES) {
      const sound = soundRecorder();
      const director = newDirector(theme, { sound });
      const stones = fixture('mixed').run.stones.slice(0, 4);
      let now = 0;
      stones.forEach((s, i) => {
        director.placeStone({ ...s, position: i }, { mode, fastSpeedFactor: 0.4 });
        now += FRAME_MS;
        director.update(now);
      });
      equal(4, director.scene.stones.length, `${mode}: rapid placements all on the track`);
      for (let t = 0; t < theme.timing.placeEntryMs + 200; t += FRAME_MS) {
        now += FRAME_MS;
        director.update(now);
      }
      check(director.scene.stones.every((e) => e.entry === null && e.alpha === 1 && e.scaleY === 1), `${mode}: every entrance completed`);
      equal(mode === 'Skip' ? 0 : 4, sound.played.filter((n) => n === 'land').length, `${mode}: landing impacts`);
    }
  });

  spec('JS-DIR-08', 'Chain reactions: every firing is played, at most one banner is up at a time, and reduced motion never rolls the camera', () => {
    const f = fixture('reaction');
    for (const reducedMotion of [false, true]) {
      for (const mode of ['Normal', 'Fast']) {
        const what = `${mode}${reducedMotion ? ' reduced motion' : ''}`;
        const director = newDirector(theme, { reducedMotion });
        let played = 0;
        director.onCue = (cue) => {
          played += cue.kind === CueKind.ChainReaction ? 1 : 0;
        };
        director.playTopple(f.run, { mode, fastSpeedFactor: 0.4, grants: true, walletStart: f.walletBefore });
        let maxBanners = 0;
        let maxRoll = 0;
        runToEnd(director, 0, () => {
          maxBanners = Math.max(maxBanners, director.effects.banners.activeCount);
          maxRoll = Math.max(maxRoll, Math.abs(director.camera.state.roll));
        });
        equal(f.run.reactions.length, played, `${what}: every firing played`);
        check(maxBanners <= 1, `${what}: at most one banner at a time, saw ${maxBanners}`);
        check(reducedMotion ? maxRoll === 0 : maxRoll > 0, `${what}: deepest camera roll ${maxRoll}`);
        equal(0, director.camera.target.roll, `${what}: the finale releases the roll`);
        equal(f.run.ledger.length, director.stats.presented.size, `${what}: every grant presented`);
      }
    }
  });

  spec('JS-SCENE-01', 'The fall model ends in the same resting pose as Skip, with the last stone flat', () => {
    const director = newDirector(theme);
    const { width, height, spacing } = theme.stone;
    const upright = contactAngle(0, width, height, spacing);
    check(Math.abs(upright - Math.asin((spacing - width) / height)) < 1e-9, 'first contact touches the upright neighbour');
    for (const f of runs) {
      const played = newDirector(theme);
      played.playTopple(f.run, { mode: 'Normal', fastSpeedFactor: 0.4 });
      runToEnd(played, 0);
      const skipped = newDirector(theme);
      skipped.playTopple(f.run, { mode: 'Skip', fastSpeedFactor: 0.4 });
      const n = played.scene.stones.length;
      equal(n, skipped.scene.stones.length, `${f.name}: stones`);
      for (let i = 0; i < n; i += 1) {
        const a = played.scene.stones[i].roll;
        check(Math.abs(a - skipped.scene.stones[i].roll) < 1e-6, `${f.name}: stone ${i} rests like Skip`);
        check(a > 0 && a <= Math.PI / 2 + 1e-9, `${f.name}: stone ${i} angle ${a}`);
      }
      check(Math.abs(played.scene.stones[n - 1].roll - Math.PI / 2) < 1e-6, `${f.name}: the last stone lies flat`);
    }
    check(director.scene.fixedLean > upright && director.scene.fixedLean < Math.PI / 2, 'leaning stones rest between first contact and flat');
  });

  spec('JS-REND-01', 'The Canvas 2D adapter implements the contract and draws the full visual vocabulary', () => {
    const renderer = assertRenderer(new Canvas2DRenderer());
    equal('', missingVocabulary(renderer).join(','), 'missing vocabulary');
    const world = document.createElement('canvas');
    world.width = 960;
    world.height = 320;
    renderer.attach({ world });
    for (const tier of QUALITY_TIERS) {
      const director = newDirector(theme, { quality: tier });
      renderer.setQuality(director.quality);
      const gallery = [...REQUIRED_STONE_TOKENS, 'stone-unknown'].map((token, i) => ({
        instanceId: `g${i}`, definitionId: token, position: i, visualToken: token, isMystery: token === 'stone-mystery', rarity: 'Common',
      }));
      director.showSequence(gallery);
      let now = 0;
      for (let i = 0; i < gallery.length; i += 1) {
        director.previewEffect(i, 'power');
      }
      for (let i = 0; i < 30; i += 1) {
        now += FRAME_MS;
        renderer.render(director.update(now));
      }
      const pixels = world.getContext('2d').getImageData(0, 0, world.width, world.height).data;
      let painted = 0;
      for (let p = 3; p < pixels.length; p += 4 * 97) {
        if (pixels[p] > 0) {
          painted += 1;
        }
      }
      check(painted > 100, `${tier}: the frame was drawn`);
    }
    renderer.dispose();
  });

  spec('JS-REND-02', 'Scenery is seeded per environment, stays clear of the track, is skipped on Low, and switching environments never changes the frame', () => {
    const ids = ['meadow', 'golden-temple', 'frozen-kingdom', 'space-invasion', 'dragon-awakening'];
    for (const id of ids) {
      check(Boolean(theme.environments[id]), `theme has environment ${id}`);
    }
    const layout = (id) => {
      const scenery = new Scenery();
      scenery.setEnvironment(theme.environments[id], `${theme.themeId}|${id}`);
      const cells = [];
      // Visiting cells out of order must not change any cell: placement depends on the index only.
      for (let c = 60; c >= -20; c -= 1) {
        cells[c + 20] = scenery.cell(c, theme.environments[id]).map((d) => `${d.kind}@${d.x.toFixed(4)},${d.z.toFixed(4)}x${d.scale.toFixed(3)}`).join(';');
      }
      return { cells, items: [...scenery.cells.values()].flat() };
    };
    const layouts = Object.fromEntries(ids.map((id) => [id, layout(id)]));
    for (const id of ids) {
      equal(layouts[id].cells.join('|'), layout(id).cells.join('|'), `${id}: the layout is the same on every load`);
      check(layouts[id].items.length > 0, `${id}: has decorations`);
      for (const d of layouts[id].items) {
        // The track is 0.5 deep on each side of the centre line; lights stand just off its edge.
        check(Math.abs(d.z) >= 0.6, `${id}: ${d.kind} at z=${d.z} stands clear of the track`);
        check(!['tree', 'pine', 'palm', 'deadTree', 'pillar'].includes(d.kind) || Math.abs(d.z) >= 2.2, `${id}: tall ${d.kind} at z=${d.z} keeps away from the stones`);
      }
    }
    check(layouts.meadow.cells.join('|') !== layouts['dragon-awakening'].cells.join('|'), 'environments are laid out differently');

    const world = document.createElement('canvas');
    world.width = 960;
    world.height = 320;
    const renderer = assertRenderer(new Canvas2DRenderer());
    check(supportsEnvironments(renderer), 'the Canvas 2D adapter supports environments');
    renderer.attach({ world });
    const director = newDirector(theme, { quality: 'high' });
    renderer.setQuality(director.quality);
    director.showSequence(REQUIRED_STONE_TOKENS.map((token, i) => ({
      instanceId: `e${i}`, definitionId: token, position: i, visualToken: token, isMystery: token === 'stone-mystery', rarity: 'Common',
    })));
    let frame = null;
    for (let now = FRAME_MS; now <= FRAME_MS * 40; now += FRAME_MS) {
      frame = director.update(now);
    }
    const before = JSON.stringify(frame.camera);
    const checksum = () => {
      const pixels = world.getContext('2d').getImageData(0, 0, world.width, world.height).data;
      let sum = 0;
      for (let p = 0; p < pixels.length; p += 4 * 13) {
        sum = (sum * 31 + pixels[p] + pixels[p + 1] * 3 + pixels[p + 2] * 7) % 1000000007;
      }
      return sum;
    };
    const drawIn = (id) => {
      renderer.setEnvironment(id);
      renderer.render(frame);
      return checksum();
    };
    const meadow = drawIn('meadow');
    check(drawIn('dragon-awakening') !== meadow, 'switching the environment changes the picture');
    equal(meadow, drawIn('no-such-environment'), 'an unknown environment falls back to the meadow');
    equal(before, JSON.stringify(frame.camera), 'rendering in another environment never changes the frame');
    check(renderer.scenery.order.length > 0, 'High quality draws decorations');
    const low = newDirector(theme, { quality: 'low' });
    renderer.render({ ...frame, quality: low.quality });
    equal(0, renderer.scenery.order.length, 'Low quality draws no decorations');
    renderer.dispose();
  });

  const centerOf = (director, entity) => {
    const p = { x: 0, y: 0, z: 0 };
    director.scene.center(entity, p);
    return p;
  };
  const screenOf = (frame, p) => project(frame.view, p.x, p.y, p.z, { x: 0, y: 0, k: 0, depth: 0 });
  const onScreen = (frame, x, y, z) => {
    const p = project(frame.view, x, y, z, { x: 0, y: 0, k: 0, depth: 0 });
    return p.depth > 0.2 && p.x >= 0 && p.x <= frame.width && p.y >= 0 && p.y <= frame.height;
  };
  /** Screen bounding box of an upright stone in its slot. */
  const boxOf = (director, view, position) => {
    const { width: W, height: H, depth: D } = theme.stone;
    const x = director.scene.stoneX(position);
    const b = { x0: Infinity, x1: -Infinity, y0: Infinity, y1: -Infinity };
    const p = { x: 0, y: 0, k: 0, depth: 0 };
    for (const dx of [-W / 2, W / 2]) {
      for (const y of [0, H]) {
        for (const dz of [-D / 2, D / 2]) {
          project(view, x + dx, y, dz, p);
          b.x0 = Math.min(b.x0, p.x);
          b.x1 = Math.max(b.x1, p.x);
          b.y0 = Math.min(b.y0, p.y);
          b.y1 = Math.max(b.y1, p.y);
        }
      }
    }
    return b;
  };
  const hiddenBehind = (back, front) => back.x0 >= front.x0 && back.x1 <= front.x1 && back.y0 >= front.y0 && back.y1 <= front.y1;

  spec('JS-CAM-01', 'PLACE is watched in first person: one stone straight ahead hides the row behind it, and only nearby stones are drawn', () => {
    check(theme.camera.firstPerson.enabled, 'the shipped theme builds in first person');
    const stones = fixture('long').run.stones;
    const n = stones.length;
    const director = newDirector(theme);
    director.showSequence(stones);
    const frame = director.update(FRAME_MS);
    const newest = centerOf(director, director.scene.stones[n - 1]);
    check(onScreen(frame, newest.x, newest.y, newest.z), 'the newest stone is on screen');
    check(Math.abs(screenOf(frame, newest).x - frame.width / 2) < frame.width * 0.05, 'the newest stone stands straight ahead');
    const front = boxOf(director, frame.view, n - 1);
    for (let k = 2; k <= 10; k += 1) {
      check(hiddenBehind(boxOf(director, frame.view, n - k), front), `stone ${n - k} is hidden behind the newest stone`);
    }
    equal(null, frame.nextSlot, 'no ghost stands in front of the newest stone');
    check(frame.view.ex > director.scene.stoneX(n - 1), 'the eye is behind the newest stone, looking along the row');
    const distance = (i) => distanceOf(frame.view, director.scene.stoneX(i), 0.5, 0);
    check(distance(n - 1) < distance(n - 6) && distance(n - 6) < distance(n - 20), 'earlier stones are farther ahead');
    equal(n - 1, frame.last, 'the newest stone is drawn');
    check(frame.first > 0 && distance(frame.first - 1) > frame.fogStart, 'stones far ahead are virtualized');
    check(frame.last - frame.first + 1 <= theme.camera.maxVisibleStones + 12, `at most ${frame.last - frame.first + 1} stones drawn`);

    const empty = newDirector(theme);
    const emptyFrame = empty.update(FRAME_MS);
    check(emptyFrame.nextSlot === 0 && onScreen(emptyFrame, 0, theme.stone.height / 2, 0), 'an empty row shows where the first stone goes');
    const focus = empty.camera.target.focusX;
    empty.placeStone({ ...stones[0], position: 0 }, { mode: 'Normal', fastSpeedFactor: 0.4 });
    equal(focus, empty.camera.target.focusX, 'the first stone lands where the camera already looks');

    const side = newDirector(normalizeTheme({ ...rawTheme, camera: { ...rawTheme.camera, firstPerson: { ...rawTheme.camera.firstPerson, enabled: false } } }, componentNames()).theme);
    side.showSequence(stones.slice(0, 5));
    side.update(FRAME_MS);
    equal(0, side.camera.state.yawDeg, 'a theme without first person builds in the side view');
  });

  spec('JS-CAM-02', 'A placed stone comes from the player\'s side into the front slot and hides the previous one as the camera steps back one slot', () => {
    const stones = fixture('mixed').run.stones.slice(0, 3).map((s, i) => ({ ...s, position: i }));
    for (const mode of ['Normal', 'Fast']) {
      const director = newDirector(theme);
      director.showSequence(stones.slice(0, 2));
      let now = FRAME_MS;
      director.update(now);
      const before = director.camera.target.focusX;
      director.placeStone(stones[2], { mode, fastSpeedFactor: 0.4 });
      check(Math.abs(director.camera.target.focusX - before - theme.stone.spacing) < 1e-9, `${mode}: the camera steps back one slot`);
      const entity = director.scene.stones[2];
      check(entity.entry !== null && entity.entry.from !== undefined, `${mode}: first-person entrance`);
      let start = null;
      let nearest = Infinity;
      let frame = null;
      for (let t = 0; t < theme.timing.placeEntryMs + 1000; t += FRAME_MS) {
        now += FRAME_MS;
        frame = director.update(now);
        const p = centerOf(director, entity);
        nearest = Math.min(nearest, depthOf(frame.view, p.x, p.y, p.z));
        if (start === null) {
          start = screenOf(frame, p).x;
        }
      }
      check(nearest > 0.5, `${mode}: the stone stays well in front of the eye (${nearest.toFixed(2)})`);
      check(start > frame.width * 0.62, `${mode}: the stone comes in from the player's side (x = ${Math.round(start)})`);
      check(Math.abs(screenOf(frame, centerOf(director, entity)).x - frame.width / 2) < frame.width * 0.05, `${mode}: it ends straight ahead`);
      check(hiddenBehind(boxOf(director, frame.view, 1), boxOf(director, frame.view, 2)), `${mode}: the previous stone is hidden behind it`);
      check(entity.entry === null && entity.offsetX === 0 && entity.offsetZ === 0 && entity.lift === 0 && entity.yaw === 0 && entity.pitch === 0 && entity.roll === 0, `${mode}: it rests exactly in its slot`);
      check(!director.camera.isMoving, `${mode}: the camera settles`);
    }
    const reduced = newDirector(theme, { reducedMotion: true });
    reduced.showSequence(stones.slice(0, 2));
    reduced.update(FRAME_MS);
    reduced.placeStone(stones[2], { mode: 'Normal', fastSpeedFactor: 0.4 });
    equal(reduced.camera.target.focusX, reduced.camera.state.focusX, 'reduced motion: the camera moves without animation');
    reduced.update(FRAME_MS * 2);
    const e = reduced.scene.stones[2];
    check(e.offsetX === 0 && e.offsetZ === 0 && e.lift === 0, 'reduced motion: the stone fades in place');
  });

  spec('JS-CAM-03', 'A TOPPLE orbits from first person to the side view, and the building view returns afterwards', () => {
    const fp = theme.camera.firstPerson;
    for (const name of ['mixed', 'long']) {
      const f = fixture(name);
      const director = newDirector(theme);
      director.showSequence(f.run.stones);
      let now = FRAME_MS;
      director.update(now);
      check(Math.abs(director.camera.state.yawDeg - fp.yawDeg) < 1e-9, `${name}: building in first person`);
      director.playTopple(f.run, { mode: 'Normal', fastSpeedFactor: 0.4 });
      let side = false;
      now = runToEnd(director, now, () => {
        side = side || Math.abs(director.camera.state.yawDeg) < 0.01;
      });
      check(side, `${name}: the TOPPLE is watched from the side`);
      director.finishTopple();
      for (let i = 0; i < 600 && (director.phase !== 'building' || director.camera.isMoving); i += 1) {
        now += FRAME_MS;
        director.update(now);
      }
      equal('building', director.phase, `${name}: building again`);
      check(Math.abs(director.camera.state.yawDeg - fp.yawDeg) < 0.1, `${name}: back in first person`);
    }
  });

  spec('JS-SEQ-01', 'Placed-stones panel layout: tiles are hit where they are drawn, gaps hit nothing, only visible tiles are drawn', () => {
    for (const n of [0, 1, 7, 500]) {
      const strip = stripLayout(n, 700);
      const grid = gridLayout(n, 700);
      for (const layout of [strip, grid]) {
        for (let i = 0; i < n; i += 1) {
          const r = tileRect(layout, i);
          equal(i, hitTest(layout, r.x + r.width / 2, r.y + r.height / 2), `${layout.kind} of ${n}: centre of tile ${i}`);
        }
        if (n > 1) {
          const r = tileRect(layout, 0);
          equal(-1, hitTest(layout, r.x + r.width + 2, r.y + r.height / 2), `${layout.kind} of ${n}: the gap after a tile`);
        }
        equal(-1, hitTest(layout, -5, -5), `${layout.kind} of ${n}: outside`);
      }
      check(strip.contentWidth >= 700, `strip of ${n}: fills the viewport`);
    }
    const strip = stripLayout(500, 700);
    const [first, last] = visibleTiles(strip, 3000, 0, 700, strip.contentHeight);
    check(last - first + 1 <= Math.ceil(700 / strip.step) + 1, `the strip draws ${last - first + 1} of 500 tiles`);
    check(tileRect(strip, first).x <= 3000 + strip.step && tileRect(strip, last).x <= 3700, 'the drawn tiles cover the scrolled window');
    const grid = gridLayout(500, 700);
    const [gFirst, gLast] = visibleTiles(grid, 0, 1200, 700, 300);
    check(gLast - gFirst + 1 <= grid.columns * (Math.ceil(300 / grid.stepY) + 1), `the grid draws ${gLast - gFirst + 1} of 500 tiles`);
    equal(Math.ceil(500 / grid.columns), grid.rows, 'grid rows');
    check(grid.columns >= 8, `the grid wraps into ${grid.columns} columns`);
  });

  spec('JS-SEQ-02', 'The panel shows every placed stone closed with its type, opens on demand, inspects by keyboard and follows a TOPPLE', () => {
    const markup = new DOMParser().parseFromString(indexHtml, 'text/html').getElementById('sequence-panel');
    check(markup !== null, 'index.html contains the placed-stones panel');
    const host = document.createElement('div');
    host.style.width = '640px';
    host.append(document.importNode(markup, true));
    document.body.append(host);
    try {
      const root = host.querySelector('#sequence-panel');
      const panel = new SequencePanel({ root, theme });
      const stones = fixture('long').run.stones;
      panel.update(stones, [{ id: stones[0].definitionId, displayName: 'Named stone' }]);
      equal('500', root.querySelector('#sequence-count').textContent, 'count');
      equal(new Set(stones.map((s) => s.definitionId)).size, root.querySelectorAll('.type-chip').length, 'one chip per stone type');
      check(root.querySelector('#sequence-strip').getAttribute('aria-label').startsWith('500 stones placed: '), 'the strip describes the sequence');
      check(root.textContent.includes('Named stone'), 'catalog display names are used');
      check(root.querySelectorAll('*').length < 80, 'no DOM node per stone');
      const toggle = root.querySelector('#sequence-toggle');
      toggle.click();
      check(!root.querySelector('#sequence-pop').hidden && toggle.getAttribute('aria-expanded') === 'true', 'the toggle opens every stone');
      const grid = root.querySelector('#sequence-grid');
      grid.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
      grid.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
      check(root.querySelector('#sequence-detail').textContent.startsWith('#2 '), 'arrow keys inspect one stone at a time');
      root.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      check(root.querySelector('#sequence-pop').hidden && toggle.getAttribute('aria-expanded') === 'false', 'Escape closes');
      panel.present(stones.slice(0, 10));
      panel.setActive(4);
      equal(4, panel.active, 'the falling stone is highlighted');
      panel.update([]);
      equal('10', root.querySelector('#sequence-count').textContent, 'the presented run stays visible until the summary closes');
      panel.endPresentation();
      equal('0', root.querySelector('#sequence-count').textContent, 'then the new building sequence shows');
      check(toggle.disabled, 'nothing to open when no stone is placed');
    } finally {
      host.remove();
    }
    const canvas = document.createElement('canvas');
    canvas.width = 120;
    canvas.height = 150;
    const ctx = canvas.getContext('2d');
    const painted = () => {
      const pixels = ctx.getImageData(0, 0, canvas.width, canvas.height).data;
      let count = 0;
      for (let p = 3; p < pixels.length; p += 4) {
        count += pixels[p] > 0 ? 1 : 0;
      }
      return count;
    };
    for (const token of [...REQUIRED_STONE_TOKENS, 'stone-unknown']) {
      const preset = presetFor(theme, token, token === 'stone-mystery');
      ctx.clearRect(0, 0, canvas.width, canvas.height);
      drawClosedTile(ctx, 10, 10, preset, { active: true });
      check(painted() > 500, `${token}: closed tile drawn`);
      ctx.clearRect(0, 0, canvas.width, canvas.height);
      drawOpenTile(ctx, 10, 10, preset, 7, { selected: true });
      check(painted() > 2500, `${token}: open tile drawn`);
    }
  });

  spec('JS-UI-01', 'HOLD FOR AUTO: a 1 s hold latches AUTO PLACE, PLACEs never overlap, and every stop ends it without a stray PLACE', () => {
    const clock = manualClock();
    const root = document.createElement('div');
    const button = document.createElement('button');
    const elsewhere = document.createElement('span');
    root.append(button, elsewhere);
    document.body.append(root);
    try {
      let turns = 5;
      let placed = 0;
      let answer = () => {};
      const changes = [];
      const auto = new AutoPlace({
        button,
        holdMs: theme.timing.autoPlaceHoldMs,
        intervalMs: theme.timing.autoPlaceIntervalMs,
        schedule: clock.schedule,
        cancel: clock.cancel,
        root,
        stopReason: () => (turns < 1 ? 'no-turns' : null),
        place: () => {
          placed += 1;
          turns -= 1;
          return { then: (resolve) => { answer = resolve; } };
        },
        onChange: (active, reason) => changes.push(`${active}:${reason}`),
      });
      equal(1000, theme.timing.autoPlaceHoldMs, 'shipped hold time');
      equal(250, theme.timing.autoPlaceIntervalMs, 'shipped pace');
      const pointer = (type) => button.dispatchEvent(new PointerEvent(type, { button: 0, bubbles: true }));
      const key = (type, repeat = false) => button.dispatchEvent(new KeyboardEvent(type, { key: ' ', repeat, bubbles: true, cancelable: true }));

      pointer('pointerdown');
      clock.advance(999);
      pointer('pointerup');
      check(!auto.active && placed === 0, 'a press shorter than the hold is an ordinary click');
      check(!auto.consumeClick(), 'and its click still places one stone');

      pointer('pointerdown');
      clock.advance(1);
      check(!auto.active, 'the hold counts from the press');
      pointer('pointerup');
      pointer('pointerdown');
      clock.advance(1000);
      check(auto.active, 'holding 1 s latches AUTO');
      equal(1, placed, 'the first PLACE is sent at once');
      pointer('pointerup');
      check(auto.active, 'AUTO keeps going after the release');
      check(auto.consumeClick(), 'the release click places no extra stone');
      clock.advance(1000);
      equal(1, placed, 'no second PLACE before the first answer');
      answer();
      equal(2, placed, 'answered and paced: the next PLACE');
      answer();
      clock.advance(249);
      equal(2, placed, 'answered early: waits for the 250 ms pace');
      clock.advance(1);
      equal(3, placed, 'then places again');

      pointer('pointerdown');
      check(!auto.active, 'pressing again stops AUTO');
      check(auto.consumeClick(), 'the STOP press places no stone');
      pointer('pointerup');
      answer();
      clock.advance(1000);
      equal(3, placed, 'an answer arriving after STOP starts nothing');
      equal('false:stopped', changes[changes.length - 1], 'reported as stopped');

      pointer('pointerdown');
      clock.advance(1000);
      pointer('pointerup');
      equal(4, placed, 'AUTO again');
      answer();
      clock.advance(250);
      equal(5, placed, 'the last turn');
      answer();
      clock.advance(250);
      check(!auto.active && placed === 5, 'out of turns ends AUTO without another PLACE');
      equal('false:no-turns', changes[changes.length - 1], 'the app learns why');

      turns = 5;
      key('keydown');
      key('keydown', true);
      clock.advance(1000);
      check(auto.active, 'holding Space latches AUTO too');
      key('keyup');
      check(auto.consumeClick(), 'the Space release click places no extra stone');
      auto.stop('topple');
      check(!auto.active && clock.pending === 0, 'an external stop (TOPPLE) leaves no timer behind');
      equal('false:topple', changes[changes.length - 1], 'external stop reason');

      turns = 0;
      pointer('pointerdown');
      clock.advance(1000);
      check(!auto.active, 'AUTO never starts when no PLACE is possible');
      equal(6, placed, 'nothing more is placed');

      turns = 5;
      pointer('pointerdown');
      clock.advance(1000);
      pointer('pointerup');
      check(auto.active && auto.consumeClick(), 'AUTO again');
      elsewhere.dispatchEvent(new PointerEvent('pointerdown', { button: 0, bubbles: true }));
      check(!auto.active, 'a press anywhere else on the screen stops AUTO');
      equal('false:tap', changes[changes.length - 1], 'reported as a tap');
      answer();
      clock.advance(1000);
      equal(7, placed, 'nothing is placed after the tap');

      pointer('pointerdown');
      clock.advance(1000);
      pointer('pointerup');
      check(auto.active, 'AUTO once more');
      elsewhere.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      check(!auto.active && clock.pending === 0, 'Escape stops AUTO and leaves no timer');
      equal(8, placed, 'no PLACE after Escape');
    } finally {
      root.remove();
    }
  });

  const lostAnswer = () => new ApiError(0, 'NetworkError', 'lost', true);
  const retried = await collectRetries([lostAnswer(), lostAnswer(), 'ok']);
  const refused = await collectRetries([new ApiError(409, 'RevisionConflict', 'stale', false), 'ok']);
  const givenUp = await collectRetries([lostAnswer(), lostAnswer(), lostAnswer(), 'ok']);
  spec('JS-NET-01', 'A lost answer is resent as the same intent and key; a refusal is never resent and retries end', () => {
    equal('ok', retried.result, 'the third attempt answers');
    equal(3, retried.sent.length, 'two retries');
    check(retried.sent.every((intent) => intent === retried.sent[0]), 'every attempt sends the same intent object, so the same key');
    equal(1, refused.sent.length, 'a refusal is final');
    equal('RevisionConflict', refused.error && refused.error.code, 'the refusal reaches the caller');
    equal(3, givenUp.sent.length, 'the retries end');
    equal('NetworkError', givenUp.error && givenUp.error.code, 'the last error reaches the caller');
  });

  const strikeButton = document.createElement('button');
  strikeButton.id = 'strike-button';
  document.body.append(strikeButton);
  const strikes = [];
  const lineGame = startLine({
    boot: { revision: 1, turnWallet: { current: 100, capacity: 100 }, line: { bets: [1], strikeCost: 1, autoKnockMs: 250 }, meta: {} },
    api: {
      submitWithRetry: (intent) => { strikes.push(intent); return Promise.reject(new ApiError(422, 'Refused', 'refused', false)); },
      bootstrap: () => Promise.reject(lostAnswer()),
    },
    intents: { knock: (revision, bet) => ({ revision, bet }) },
  });
  const press = (type) => strikeButton.dispatchEvent(new PointerEvent(type, { button: 0, bubbles: true }));
  const wait = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
  const holdStrike = async () => {
    press('pointerdown');
    for (let i = 0; i < 100 && !strikeButton.classList.contains('is-auto'); i++) await wait(50);
  };
  await holdStrike();
  const latched = strikeButton.classList.contains('is-auto') || strikes.length > 0;
  press('pointerup');
  strikeButton.click();
  await wait(600);
  const afterError = strikes.length;
  const autoAfterError = strikeButton.classList.contains('is-auto');
  lineGame.dispose();

  const stopStrikes = [];
  const stopGame = startLine({
    boot: { revision: 1, turnWallet: { current: 100, capacity: 100 }, line: { bets: [1], strikeCost: 1, autoKnockMs: 60000 }, meta: {} },
    api: { submitWithRetry: (intent) => { stopStrikes.push(intent); return Promise.resolve({ revision: 2, knocks: [], turnWallet: { current: 99, capacity: 100 }, line: { bets: [1], strikeCost: 1, autoKnockMs: 60000 } }); } },
    intents: { knock: (revision, bet) => ({ revision, bet }) },
  });
  await holdStrike();
  press('pointerup');
  strikeButton.click();
  await wait(100);
  const beforeStop = stopStrikes.length;
  const autoBeforeStop = strikeButton.classList.contains('is-auto');
  press('pointerdown');
  press('pointerup');
  strikeButton.click();
  await wait(100);
  const afterStop = stopStrikes.length;
  const autoAfterStop = strikeButton.classList.contains('is-auto');
  stopGame.dispose();
  strikeButton.remove();
  spec('JS-LINE-01', 'STRIKE AUTO: the press that stops AUTO spends no strike, and an error ends AUTO', () => {
    check(latched, 'holding STRIKE latches AUTO');
    equal(1, afterError, 'no further strike is sent after an error');
    check(!autoAfterError, 'the error ends AUTO');
    equal(1, beforeStop, 'AUTO sent its first strike');
    check(autoBeforeStop, 'AUTO is on before the stop press');
    check(!autoAfterStop, 'pressing STRIKE stops AUTO');
    equal(1, afterStop, 'the stop press spends no strike');
  });

  spec('JS-QUAL-01', 'Auto quality degrades on sustained slow frames, ignores throttled gaps and never exceeds its ceiling', () => {
    const slow = new QualityController('auto', 'high');
    let changes = 0;
    for (let i = 0; i < 400; i += 1) {
      changes += slow.sample(40) ? 1 : 0;
    }
    equal('low', slow.tier, 'sustained 40 ms frames step down to low');
    equal(2, changes, 'one step at a time');
    const throttled = new QualityController('auto', 'high');
    for (let i = 0; i < 1000; i += 1) {
      throttled.sample(450);
    }
    equal('high', throttled.tier, 'background throttling is ignored');
    const capped = new QualityController('auto', 'medium');
    for (let i = 0; i < 5000; i += 1) {
      capped.sample(8);
    }
    equal('medium', capped.tier, 'auto never exceeds the device ceiling');
    const manual = new QualityController('low', 'high');
    for (let i = 0; i < 400; i += 1) {
      manual.sample(40);
    }
    equal('low', manual.tier, 'a manual choice is kept');
    // A heavy sequence must not leave the canvas soft forever: quiet frames restore the ceiling.
    const recovered = new QualityController('auto', 'high');
    for (let i = 0; i < 400; i += 1) {
      recovered.sample(40);
    }
    equal('low', recovered.tier, 'degraded before the idle');
    for (let i = 0; i < 8; i += 1) {
      recovered.noteIdle(250);
    }
    equal('high', recovered.tier, 'two idle seconds restore the device ceiling');
    const reset = new QualityController('auto', 'high');
    for (let i = 0; i < 400; i += 1) {
      reset.sample(40);
    }
    reset.reset();
    equal('high', reset.tier, 'a TOPPLE reset restores the ceiling');
    const manualReset = new QualityController('low', 'high');
    manualReset.reset();
    equal('low', manualReset.tier, 'a manual choice is never reset');
  });

  spec('JS-PRG-01', 'Progression bonuses come after the falls one stage at a time with exactly their committed grants, then the committed Charge award; each Legacy stone reveals its committed drop', () => {
    const f = fixture('progression');
    const options = (mode) => ({ mode, fastSpeedFactor: 0.4, timing: timing(theme) });
    const progressionSources = ['Frozen', 'Legacy', 'Perfect', 'Multiplier'];
    const groups = new Map();
    for (const entry of f.run.ledger.filter((e) => progressionSources.includes(e.sourceType))) {
      const key = `${entry.sourceType}:${entry.sourceId}`;
      groups.set(key, [...(groups.get(key) || []), entry]);
    }
    check(groups.size >= 4, `the fixture has every kind of stage (${[...groups.keys()].join(', ')})`);
    check(f.run.progress.legacyDrops.length > 0 && f.run.progress.charge.total > 0, 'the fixture drops an item and earns Charge');
    for (const mode of MODES) {
      const script = buildToppleScript(f.run, options(mode));
      equal([...groups.keys()].join(','), script.stages.map((s) => s.stageId).join(','), `${mode}: one stage per source, in ledger order`);
      equal(f.run.progress.charge.total, script.charge, `${mode}: the committed Charge award`);
      for (const stage of script.stages) {
        const committed = new Map();
        for (const entry of groups.get(stage.stageId)) {
          committed.set(entry.rewardType, (committed.get(entry.rewardType) || 0) + entry.amount);
        }
        equal(JSON.stringify([...committed].map(([rewardType, amount]) => ({ rewardType, amount })).sort((a, b) => (a.rewardType < b.rewardType ? -1 : 1))),
          JSON.stringify(stage.amounts), `${mode}: ${stage.stageId} shows exactly its committed grants`);
      }
      if (mode === 'Skip') {
        equal(0, script.cues.length, 'Skip shows nothing');
        continue;
      }
      const banners = script.cues.filter((c) => c.kind === CueKind.BonusStage);
      const lastFall = Math.max(...script.falls.map((fall) => fall.atMs));
      equal(groups.size, banners.length, `${mode}: one banner per stage`);
      check(banners.every((b, i) => b.atMs > lastFall && (i === 0 || b.atMs > banners[i - 1].atMs)), `${mode}: banners follow the falls, one at a time`);
      for (const banner of banners) {
        const grants = script.cues.filter((c) => c.kind === CueKind.Reward && groups.get(banner.stageId).some((e) => e.entryId === c.entryId));
        equal(groups.get(banner.stageId).length, grants.length, `${mode}: ${banner.stageId} grants presented`);
        check(grants.every((g) => g.atMs === banner.atMs && g.instanceId === null), `${mode}: ${banner.stageId} grants arrive with their banner, on no stone`);
      }
      const charge = script.cues.filter((c) => c.kind === CueKind.ChargeAward);
      check(charge.length === 1 && charge[0].amount === f.run.progress.charge.total && charge[0].atMs > banners[banners.length - 1].atMs, `${mode}: the Charge award is shown once, after the last stage`);
      const reveals = script.cues.filter((c) => c.kind === CueKind.LegacyReveal);
      equal(f.run.progress.legacyDrops.map((d) => `${d.position}:${d.itemId}`).join(','), reveals.map((r) => `${r.position}:${r.itemId}`).join(','), `${mode}: each drop is revealed at its Legacy stone`);
      check(reveals.every((r) => r.atMs >= script.falls[r.position].atMs), `${mode}: a drop is revealed after its stone falls`);
      const finale = script.cues.find((c) => c.kind === CueKind.Finale);
      check(finale.atMs >= charge[0].atMs && finale.charge === f.run.progress.charge.total, `${mode}: the finale follows the award and carries the Charge`);
    }
  });

  spec('JS-PRG-02', 'Forged progression is refused: a progression grant on a stone or without its stage, an invented or repeated stage, a wrong Charge award, a missing or invented Legacy reveal', () => {
    const f = fixture('progression');
    const options = { mode: 'Normal', fastSpeedFactor: 0.4, timing: timing(theme) };
    const mutate = (edit) => {
      const copy = structuredClone(f.run);
      edit(copy);
      return copy;
    };
    const stageGrant = (run) => run.timeline.events.find((e) => e.kind === 'Reward' && run.ledger.find((l) => l.entryId === e.entryId).sourceType === 'Perfect');
    const stage = (run) => run.timeline.events.find((e) => e.kind === 'BonusStage');
    throwsPresentationError(() => buildToppleScript(mutate((r) => {
      const event = stageGrant(r);
      event.stoneInstanceId = r.stones[0].instanceId;
      event.position = 0;
    }), options), 'a progression grant placed on a stone');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { stageGrant(r).atMs += 1; }), options), 'a progression grant away from its stage');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events = r.timeline.events.filter((e) => e.kind !== 'BonusStage' || !e.outcomeId.startsWith('Perfect:')); }), options), 'a stage never announced');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events.push({ ...stage(r), sequence: 999, atMs: stage(r).atMs + 1 }); }), options), 'a stage announced twice');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events.push({ ...stage(r), sequence: 998, outcomeId: 'Perfect:perfect-9999' }); }), options), 'a stage of an unclaimed target');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.progress.perfect.claimed = false; }), options), 'a Perfect stage without a claim');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events.find((e) => e.kind === 'ChargeAward').amount += 5; }), options), 'an inflated Charge award');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events = r.timeline.events.filter((e) => e.kind !== 'ChargeAward'); }), options), 'a Charge award never shown');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events = r.timeline.events.filter((e) => e.kind !== 'LegacyReveal'); }), options), 'a Legacy drop never revealed');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.timeline.events.find((e) => e.kind === 'LegacyReveal').outcomeId = 'ForgedLegacy'; }), options), 'an item that was not dropped');
    throwsPresentationError(() => buildToppleScript(mutate((r) => { r.progress = null; }), options), 'stages without a committed progress record');
  });

  const passed = results.filter((r) => r.passed).length;
  const report = { userAgent: navigator.userAgent, passed, failed: results.length - passed, results };
  document.getElementById('results').textContent = JSON.stringify(report, null, 2);
  await fetch('/specs/results', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(report) });
}

main().catch(async (error) => {
  const report = { userAgent: navigator.userAgent, passed: 0, failed: 1, results: [{ id: 'JS-BOOT', title: 'Spec page loads', passed: false, message: `${error && error.name}: ${error && error.message}\n${error && error.stack}`, ms: 0 }] };
  document.getElementById('results').textContent = JSON.stringify(report, null, 2);
  await fetch('/specs/results', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(report) });
});



