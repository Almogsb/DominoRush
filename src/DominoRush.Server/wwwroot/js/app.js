// Composition root and UI shell. Sends intents to the local server, keeps the authoritative state
// from its responses, and hands committed results to the presentation layer, which only animates
// them. The concrete rendering adapter (Canvas 2D) and sound adapter are chosen here.

import { loadFonts } from './fonts.js';
import {
  api, ApiError, attackStartIntent, attackSubmitIntent, isValidDevUser, lineKnockIntent, loadoutIntent, newIdempotencyKey,
  placeIntent, setDevUser, toppleIntent, towerCollectIntent, towerRepairIntent, towerUpgradeIntent, upgradeIntent,
} from './api.js';

import { createFeatures } from './features/registry.js';
import { Director, formatAmount, formatHudAmount } from './presentation/director.js';
import { CueKind, PresentationError, comboLabel, stageLabel } from './presentation/cues.js';
import { componentNames } from './presentation/effects.js';
import { FALLBACK_THEME_SOURCE, normalizeTheme } from './presentation/theme.js';
import { QualityController } from './presentation/quality.js';
import { Canvas2DRenderer } from './render/canvas2d-renderer.js';
import { assertRenderer } from './render/contract.js';
import { WebAudioSound } from './render/webaudio-sound.js';
import { SequencePanel } from './ui/sequence-panel.js';
import { AutoPlace } from './ui/auto-place.js';
import { PanelSheets } from './ui/panel-sheets.js';
import { Tooltips } from './ui/tooltip.js';
import { offerInstall, registerPwa } from './pwa.js';
import { applyTranslations, setLocale, t } from './i18n.js';

const THEME_URL = '/visual/theme.default.json';
const PREFS_KEY = 'dominoRush.presentation.v1';
// dev-users mode (ADR-0013): the dev player of this tab; sessionStorage keeps it per tab, so tabs can play different players.
const DEV_USER_KEY = 'dominoRush.devUser';
// What to do when the server needs an identity the page has not sent yet.
const SIGNED_OUT_STATUS = {
  'dev-users': 'status.signedOut.dev',
  oidc: 'status.signedOut.oidc',
};
const IDLE_FRAME_MS = 50;
// The locale comes from ?lang=, else the document language; the foundation sets lang/dir and applies data-i18n.
setLocale(new URLSearchParams(location.search).get('lang') || document.documentElement.lang);
applyTranslations(document);

const byId = (id) => document.getElementById(id);
const ui = {
  turns: byId('turns'),
  turnsItem: byId('hud-turns'),
  turnCapacity: byId('turn-capacity'),
  nextTurn: byId('next-turn'),
  coins: byId('coins'),
  coinsItem: byId('hud-coins'),
  gems: byId('gems'),
  gemsItem: byId('hud-gems'),
  canvas: byId('track'),
  overlay: byId('fx-overlay'),
  caption: byId('sequence-caption'),
  guaranteed: byId('preview-guaranteed'),
  possible: byId('preview-possible'),
  place: byId('place-button'),
  placeLabel: byId('place-label'),
  placeHint: byId('place-hint'),
  placeDescription: byId('place-description'),
  topple: byId('topple-button'),
  retryBar: byId('retry-bar'),
  retryMessage: byId('retry-message'),
  retry: byId('retry-button'),
  dismiss: byId('dismiss-button'),
  status: byId('status'),
  eventBanner: byId('event-banner'),
  dialog: byId('summary-dialog'),
  summaryBody: byId('summary-body'),
  summaryClose: byId('summary-close'),
  sound: byId('sound-toggle'),
  quality: byId('quality-select'),
  devStrip: byId('dev-strip'),
  devStripToggle: byId('dev-strip-toggle'),
  devStripTitle: byId('dev-strip-title'),
  devStripNote: byId('dev-strip-note'),
  devPanelLink: byId('dev-panel-link'),
  devUserForm: byId('dev-user-form'),
  devUser: byId('dev-user'),
  sessionNote: byId('session-note'),
  devRefill: byId('dev-refill'),
  devPlace10: byId('dev-place-10'),
  devPlace50: byId('dev-place-50'),
  devTurnAmount: byId('dev-turn-amount'),
  devAddTurns: byId('dev-add-turns'),
  devPlaceN: byId('dev-place-n'),
  chargeItem: byId('hud-charge'),
  charge: byId('charge'),
  chargeLabel: byId('charge-label'),
  progressPanel: byId('progress-panel'),
  levelValue: byId('level-value'),
  levelMeter: byId('level-meter'),
  levelMeterText: byId('level-meter-text'),
  levelNote: byId('level-note'),
  multiplierNote: byId('multiplier-note'),
  capacityValue: byId('capacity-value'),
  upgradeNote: byId('upgrade-note'),
  upgrade: byId('upgrade-button'),
  perfectTarget: byId('perfect-target'),
  perfectProgress: byId('perfect-progress'),
  perfectReward: byId('perfect-reward'),
  frozenCard: byId('frozen-card'),
  frozenNote: byId('frozen-note'),
  legacyArea: byId('legacy-area'),
  loadoutNote: byId('loadout-note'),
  loadoutSlots: byId('loadout-slots'),
  inventory: byId('legacy-inventory'),
  gameRail: byId('game-rail'),
  railLevel: byId('rail-level'),
  railLevelValue: byId('rail-level-value'),
  railCards: byId('rail-cards'),
  railCardsValue: byId('rail-cards-value'),
  railPerfect: byId('rail-perfect'),
  railPerfectValue: byId('rail-perfect-value'),
  flash: byId('flash'),
  hudLevel: byId('hud-level'),
  levelRoad: byId('level-road'),
  levelStats: byId('level-stats'),
  bootScreen: byId('boot-screen'),
  bootStatus: byId('boot-status'),
  bootError: byId('boot-error'),
  bootErrorText: byId('boot-error-text'),
  bootRetry: byId('boot-retry'),
};

// The branded boot splash covers the page until the line or legacy view has rendered. It also
// becomes the error panel when the first bootstrap fails, with a Retry that starts the boot again.
const bootGate = { busy: false, done: false };

function markBootReady() {
  bootGate.done = true;
  if (ui.bootScreen) {
    ui.bootScreen.classList.add('is-ready');
    ui.bootScreen.setAttribute('hidden', '');
  }
}

function showBootError(message) {
  if (!ui.bootScreen) {
    return;
  }
  ui.bootScreen.hidden = false;
  ui.bootScreen.classList.remove('is-ready');
  ui.bootScreen.classList.add('is-error');
  if (ui.bootStatus) {
    ui.bootStatus.hidden = true;
  }
  if (ui.bootError) {
    ui.bootError.hidden = false;
  }
  if (ui.bootErrorText) {
    ui.bootErrorText.textContent = message;
  }
  ui.bootRetry?.focus({ preventScroll: true });
}

function resetBoot() {
  if (!ui.bootScreen) {
    return;
  }
  bootGate.done = false;
  ui.bootScreen.hidden = false;
  ui.bootScreen.classList.remove('is-error');
  ui.bootScreen.classList.remove('is-ready');
  if (ui.bootStatus) {
    ui.bootStatus.hidden = false;
  }
  if (ui.bootError) {
    ui.bootError.hidden = true;
  }
}

const state = {
  boot: null, // last authoritative bootstrap from the server
  busy: false, // a request is in flight; buttons stay disabled
  pending: null, // failed intent that can only be retried with the same key and body
  pendingMessage: '',
  playback: null, // running presentation handle
  clockOffsetMs: 0,
  lastRefreshAt: 0,
  previewSignature: '',
  legacySignature: '',
  autoRetries: 0, // silent resends of the same failed PLACE during the current AUTO run
  authMode: 'local', // 'local', 'dev-users' or 'jwt': from the session in bootstrap, or from a 401 answer
  devUser: null, // dev-users mode: the player name this tab plays as
  coreMode: 'sequence', // Domino Rush 2.0: 'line' takes over the whole stage; 'sequence' is the v14 console
};

const reducedMotionQuery = window.matchMedia('(prefers-reduced-motion: reduce)');
const sound = new WebAudioSound();
let director = null;
let renderer = null;
let lineMode = null;
let quality = null;
let panel = null;
// HOLD FOR AUTO on PLACE; created with the theme's timing.
let autoPlace = null;
// Left-rail sheets of the portrait layout (level, cards, Perfect target, sequence bonus, settings).
const sheets = new PanelSheets({
  layer: byId('panel-layer'),
  title: byId('panel-sheet-title'),
  closeButton: byId('panel-close'),
  rail: ui.gameRail,
  onOpen: () => stopAutoPlace('sheet'),
});
// Feature screens of the continuation spec (battle, Machine, Empire, season, daily gift, Gems); created at start-up.
let features = null;
let prefs = loadPrefs();

function loadPrefs() {
  try {
    const parsed = JSON.parse(localStorage.getItem(PREFS_KEY) || '{}');
    return {
      sound: parsed.sound === true,
      quality: ['auto', 'high', 'medium', 'low'].includes(parsed.quality) ? parsed.quality : 'auto',
      mode: ['Normal', 'Fast', 'Skip'].includes(parsed.mode) ? parsed.mode : 'Normal',
    };
  } catch {
    return { sound: false, quality: 'auto', mode: 'Normal' };
  }
}

function savePrefs() {
  try {
    localStorage.setItem(PREFS_KEY, JSON.stringify(prefs));
  } catch {
    // Preferences are optional; private modes may refuse storage.
  }
}

function loadDevUser() {
  try {
    const name = sessionStorage.getItem(DEV_USER_KEY);
    return isValidDevUser(name) ? name : null;
  } catch {
    return null;
  }
}

function saveDevUser(name) {
  try {
    sessionStorage.setItem(DEV_USER_KEY, name);
  } catch {
    // The name still applies to this page; it is only not remembered.
  }
}

// The header is ignored by a server in another mode, so a remembered name is always safe to send.
const rememberedDevUser = loadDevUser();
if (rememberedDevUser) {
  setDevUser(rememberedDevUser);
  state.devUser = rememberedDevUser;
}

function selectedMode() {
  const checked = document.querySelector('input[name="animation-mode"]:checked');
  return checked ? checked.value : 'Normal';
}

function setMode(mode) {
  const input = document.querySelector(`input[name="animation-mode"][value="${mode}"]`);
  if (input) {
    input.checked = true;
  }
}

// The settings sheet remembers the animation mode; reduced motion still wins and skips the animation.
setMode(prefs.mode);
if (reducedMotionQuery.matches) {
  setMode('Skip');
}

function fastSpeedFactor() {
  const value = state.boot && state.boot.animation ? state.boot.animation.fastSpeedFactor : 0.4;
  return Number.isFinite(value) ? value : 0.4;
}

/** Only a server started with --dev advertises the dev sandbox. */
function isDevSandbox() {
  return Boolean(state.boot && state.boot.featureFlags && state.boot.featureFlags.devTools);
}

/** Opens or collapses the dev dock (line mode); the panel's own state is the is-open class. */
function setDevDock(open) {
  ui.devStrip.classList.toggle('is-open', open);
  ui.devStripToggle.setAttribute('aria-expanded', open ? 'true' : 'false');
}

/** The strip shows the dev shortcuts with --dev and the player name field with --auth dev-users (ADR-0013). */
function renderIdentity() {
  const dev = isDevSandbox();
  const devUsers = state.authMode === 'dev-users';
  const session = state.boot && state.boot.session;
  ui.devStrip.hidden = !dev && !devUsers;
  if (!ui.devStrip.hidden) {
    ensureDevStripStyles();
  }
  // The line view keeps the strip as a collapsed dock so the line top bar looks exactly like production; the pilot
  // opens itself while this tab has no player name yet.
  if (!ui.devStrip.hidden && !ui.devStrip.dataset.ready) {
    ui.devStrip.dataset.ready = 'true';
    setDevDock(devUsers && !state.devUser);
  }
  ui.devStripToggle.setAttribute('aria-expanded', ui.devStrip.classList.contains('is-open') ? 'true' : 'false');
  setText(ui.devStripToggle, dev ? 'DEV' : 'Pilot');
  ui.devStripToggle.setAttribute('aria-label', dev ? 'Dev sandbox shortcuts' : 'Pilot player name');
  ui.devUserForm.hidden = !devUsers;
  for (const element of [ui.devTurnAmount, ui.devAddTurns, ui.devPlaceN, ui.devRefill, ui.devPlace10, ui.devPlace50, ui.devPanelLink]) {
    element.hidden = !dev;
  }
  setText(ui.devStripTitle, dev ? 'DEV sandbox' : 'Local pilot');
  setText(ui.devStripNote, dev
    ? (devUsers ? 'Dev config; each player name is its own dev player.' : 'Dev config and dev player only; the real game is untouched.')
    : 'Several players on this machine. A name proves nothing: local pilots only.');
  if (devUsers && document.activeElement !== ui.devUser) {
    ui.devUser.value = state.devUser || '';
  }
  ui.devUserForm.querySelector('button').disabled = state.busy || state.playback !== null;
  ui.sessionNote.hidden = !session;
  if (session) {
    setText(ui.sessionNote, `Playing as ${session.displayName}.`);
  }
}

/** Only a server started with --dev or the dev-users pilot shows the strip; its sheet loads then, never in production. */
function ensureDevStripStyles() {
  if (!document.getElementById('dev-strip-styles')) {
    const link = document.createElement('link');
    link.id = 'dev-strip-styles';
    link.rel = 'stylesheet';
    link.href = '/css/dev-strip.css';
    document.head.append(link);
  }
}

/** A 401 answer tells which authentication mode the server runs; the page shows how to continue. */
function signedOut(error) {
  state.authMode = (error.details && error.details.authMode) || state.authMode;
  state.boot = null;
  state.pending = null;
  hideRetry();
  const missing = error.details && error.details.reason === 'missing';
  const signedOutKey = SIGNED_OUT_STATUS[state.authMode];
  setStatus(missing && signedOutKey ? t(signedOutKey) : error.message);
  render();
  markBootReady();
  if (state.authMode === 'dev-users' && !state.devUser) {
    ui.devUser.focus();
  } else if (state.authMode === 'oidc' && !state.signingIn) {
    const reason = error.details && error.details.reason;
    if (reason === 'csrf') {
      // The page's CSRF cookie no longer matches the session: a reload re-reads it without a full sign-in.
      state.signingIn = true;
      location.reload();
    } else if (new URLSearchParams(location.search).has('auth')) {
      // We just came back from the provider and it still refused: explain instead of looping.
      setStatus('Sign-in did not complete. Check the account and try again.');
    } else {
      state.signingIn = true;
      const back = encodeURIComponent(location.pathname + location.search);
      location.assign('/auth/login?returnUrl=' + back);
    }
  }
}

function balance(wallet, rewardType) {
  const entry = (wallet || []).find((b) => b.rewardType === rewardType);
  return entry ? entry.amount : 0;
}

function formatAmounts(amounts) {
  return amounts && amounts.length ? amounts.map((a) => `${formatAmount(a.amount)} ${a.rewardType}`).join(', ') : 'none';
}

function setStatus(text) {
  ui.status.textContent = text;
}

/** A short word over the scene for a key moment (AUTO, Perfect, level-up, a problem); screen readers get #status. */
function flash(text, kind = 'gold') {
  ui.flash.hidden = true;
  ui.flash.className = `flash ${kind}`;
  ui.flash.textContent = text;
  void ui.flash.offsetWidth; // restart the CSS animation
  ui.flash.hidden = false;
  clearTimeout(flash.timer);
  flash.timer = setTimeout(() => { ui.flash.hidden = true; }, 1700);
}

// One tooltip at a time for the icon-only controls; PLACE's long press is HOLD FOR AUTO, so it never shows one.
new Tooltips({ skip: (element) => ui.place.contains(element) });

function setText(element, text) {
  if (element.textContent !== text) {
    element.textContent = text;
  }
}

function bump(element) {
  if (!element || reducedMotionQuery.matches) {
    return;
  }
  element.classList.remove('bump');
  void element.offsetWidth; // restart the CSS animation
  element.classList.add('bump');
}

function caption(sequence) {
  const count = sequence.stones.length;
  if (count === 0) {
    return 'Empty sequence.';
  }
  const kinds = new Map();
  for (const stone of sequence.stones) {
    kinds.set(stone.definitionId, (kinds.get(stone.definitionId) || 0) + 1);
  }
  const parts = Array.from(kinds, ([id, n]) => `${n} ${id}`).join(', ');
  const qualifying = sequence.preview.isQualifying
    ? 'qualifying length reached'
    : `qualifying from ${sequence.preview.minimumQualifyingLength} stones`;
  return `${count} stone${count === 1 ? '' : 's'} (${parts}); ${qualifying}.`;
}

function listItem(text, className) {
  const item = document.createElement('li');
  item.textContent = text;
  if (className) {
    item.className = className;
  }
  return item;
}

function renderPreview(preview) {
  const combos = preview.combos || [];
  const wilds = (preview.wilds || []).filter((w) => w.stoneId);
  const progress = preview.progress || [];
  const reactions = preview.reactions || [];
  const signature = JSON.stringify([preview.guaranteed, preview.possible, combos, wilds, progress, reactions, preview.reactionLimitReached, preview.progression]);
  if (signature === state.previewSignature) {
    return;
  }
  const changed = state.previewSignature !== '';
  state.previewSignature = signature;
  const progression = progressionLines(preview);
  // The totals already include every achieved combo, fixed reaction grant and certain progression bonus; the lines show where they come from.
  ui.guaranteed.replaceChildren(...(preview.guaranteed.length || progression.guaranteed.length
    ? [
      ...preview.guaranteed.map((a) => listItem(`${formatAmount(a.amount)} ${a.rewardType}`)),
      ...combos.map((c) => listItem(`incl. ${comboLabel(c)}: ${formatAmounts(c.rewards)}`, 'combo')),
      ...reactions.filter((r) => r.guaranteed.length).map((r) => listItem(`incl. ${r.stoneId} #${r.position + 1}: ${formatAmounts(r.guaranteed)}`, 'reaction')),
      ...wilds.map((w) => listItem(`Wild #${w.position + 1} counts as ${w.stoneId}`, 'wild')),
      ...progression.guaranteed,
    ]
    : [listItem('Nothing yet')]));
  const possible = [
    ...preview.possible.map((bonus) => {
      if (bonus.source === 'Reaction' && bonus.poolId === 'fire-bursts') {
        const ranges = bonus.outcomes.map((o) => `${formatAmount(o.minimumValue)}-${formatAmount(o.maximumValue)} ${o.rewardType}`).join(' + ');
        return listItem(`${bonus.stoneCount} x Fire burst: ${ranges} (strength drawn at TOPPLE, always positive)`, 'possible');
      }
      const ranges = bonus.outcomes.map((o) => `${o.minimumValue}-${o.maximumValue} ${o.rewardType}`).join(' or ');
      return listItem(`${bonus.stoneCount} x ${bonus.label}: ${ranges} (always positive)`, 'possible');
    }),
    ...progress.map((p) => listItem(`Next: ${p.displayName} ${p.current}/${p.nextThreshold} -> ${formatAmounts(p.nextRewards)}`, 'progress')),
    ...(preview.reactionLimitReached ? [listItem('Safety cap: the deepest reactions stop early; nothing granted is lost.', 'progress')] : []),
    ...progression.possible,
  ];
  ui.possible.replaceChildren(...(possible.length ? possible : [listItem('No Mystery stones')]));
  if (changed) {
    bump(ui.guaranteed.parentElement);
    bump(ui.possible.parentElement);
  }
}

const multiplierText = (basisPoints) => (1 + basisPoints / 10000).toFixed(2);

function outcomeRanges(outcomes) {
  return outcomes.map((o) => `${formatAmount(o.minimumValue)}-${formatAmount(o.maximumValue)} ${o.rewardType}`).join(' or ');
}

/** Player-facing text of a Perfect target (mirrors the server's description). */
function describeTarget(target) {
  if (target.kind === 'CountAtLeast') {
    return `${target.minLength}+ stones with ${target.count} ${target.stoneId}`;
  }
  if (target.kind === 'Adjacent') {
    return `${target.count} ${target.stoneId} stones in a row (${target.minLength}+ stones)`;
  }
  if (target.kind === 'DistinctTypes') {
    return `${target.count} different stone types (${target.minLength}+ stones)`;
  }
  return target.displayName;
}

function chargeText(charge) {
  const parts = [`${charge.completion} completion`, `${charge.lengthScore} length`];
  if (charge.comboTierPoints) {
    parts.push(`${charge.comboTierPoints} combos`);
  }
  if (charge.chainDepth) {
    parts.push(`${charge.chainDepth} chain`);
  }
  let text = `+${formatAmount(charge.total)} Charge (${parts.join(' + ')}`;
  if (charge.formula > charge.cap) {
    text += `, capped at ${charge.cap}`;
  }
  if (charge.perfect) {
    text += `; Perfect +${charge.perfect}`;
  }
  if (charge.legacy) {
    text += `; Legacy +${charge.legacy}`;
  }
  return `${text})`;
}

/** Preview lines of the progression a TOPPLE now would earn (Phase 4); empty without progression. */
function progressionLines(preview) {
  const pr = preview.progression;
  const guaranteed = [];
  const possible = [];
  if (!pr) {
    return { guaranteed, possible };
  }
  if (preview.isQualifying) {
    if (pr.frozen.payout.length) {
      guaranteed.push(listItem(`incl. Freeze bank: ${formatAmounts(pr.frozen.payout)}`, 'progression'));
    }
    if (pr.legacyGuaranteed.length) {
      guaranteed.push(listItem(`incl. Legacy bonus: ${formatAmounts(pr.legacyGuaranteed)}`, 'progression'));
    }
    if (pr.perfect && pr.perfect.claimable && pr.perfect.target.rewards.length) {
      guaranteed.push(listItem(`incl. Perfect Topple: ${formatAmounts(pr.perfect.target.rewards)}`, 'progression'));
    }
    if (pr.multiplierGuaranteed.length) {
      guaranteed.push(listItem(`incl. Multiplier x${multiplierText(pr.multiplierBasisPoints)}: ${formatAmounts(pr.multiplierGuaranteed)}`, 'progression'));
    }
    if (pr.charge.total > 0) {
      guaranteed.push(listItem(chargeText(pr.charge), 'progression'));
    }
    if (pr.levelAfter > pr.level) {
      guaranteed.push(listItem(`Reaches level ${pr.levelAfter}`, 'progression'));
    }
  } else if (preview.length > 0) {
    possible.push(listItem(`From ${preview.minimumQualifyingLength} stones: Charge, Perfect Topple, Legacy items and the multiplier`, 'progress'));
  }
  if (pr.loadout.length > 0) {
    const items = pr.loadout.map((slot) => `${slot.displayName} (rank ${slot.rank})`).join(', ');
    possible.push(listItem(`Legacy items ${pr.loadoutLocked ? 'locked into this sequence' : 'for this sequence'}: ${items}`, 'progress'));
  }
  if (pr.perfect && !pr.perfect.satisfied) {
    const length = pr.perfect.minLength > pr.perfect.length ? `, stones ${pr.perfect.length}/${pr.perfect.minLength}` : '';
    possible.push(listItem(`Perfect target: ${pr.perfect.current}/${pr.perfect.needed}${length}`, 'progress'));
  }
  for (const lucky of pr.lucky) {
    possible.push(listItem(`${lucky.displayName}: ${lucky.chancePercent}% chance of ${outcomeRanges(lucky.outcomes)} at a qualifying TOPPLE`, 'possible'));
  }
  if (pr.legacyStones > 0) {
    possible.push(listItem(pr.surplusCharge > 0
      ? `${pr.legacyStones} x Legacy: an item each at a qualifying TOPPLE (${pr.surplusCharge} Charge if it is already at its highest rank)`
      : `${pr.legacyStones} x Legacy: a card each at a qualifying TOPPLE (new, or a copy towards its next level)`, 'possible'));
  }
  if (pr.frozen.banked.length) {
    possible.push(listItem(`${pr.frozen.freezeStones} x Freeze: banks ${formatAmounts(pr.frozen.banked)} for your next qualifying TOPPLE`, 'progress'));
  }
  return { guaranteed, possible };
}

/** The Level sheet as a picture: the next levels as stops, each with its reward, tier and refill icons. */
function renderLevelRoad(p, flags) {
  const road = Array.isArray(p.road) ? p.road : [];
  const stops = road.map((step, i) => {
    const stop = document.createElement('li');
    stop.className = `road-stop${i === 0 ? ' next' : ''}${step.newTier ? ' tier' : ''}`;
    const parts = [`Level ${step.level}`];
    const level = document.createElement('span');
    level.className = 'road-level';
    level.textContent = String(step.level);
    stop.append(level);
    for (const reward of step.rewards) {
      const gift = document.createElement('span');
      gift.className = 'road-gift';
      const icon = document.createElement('span');
      icon.className = `hud-icon ${reward.rewardType === 'Gems' ? 'icon-gem' : 'icon-coin'}`;
      icon.setAttribute('aria-hidden', 'true');
      gift.append(icon, `+${formatAmount(reward.amount)}`);
      stop.append(gift);
      parts.push(`${formatAmount(reward.amount)} ${reward.rewardType}`);
    }
    if (p.levelUpRefillsTurns) {
      const refill = document.createElement('span');
      refill.className = 'road-refill';
      refill.textContent = '\u21BB FULL';
      stop.append(refill);
      parts.push('turns refilled');
    }
    if (step.newTier) {
      const tier = document.createElement('span');
      tier.className = 'road-tier';
      tier.textContent = `\u2605 TIER ${step.tier}`;
      stop.append(tier);
      parts.push(`stone tier ${step.tier}`);
    }
    for (const unlock of step.unlocks || []) {
      parts.push(`unlocks ${unlock}`);
    }
    stop.setAttribute('aria-label', parts.join(', '));
    stop.dataset.tip = `${parts.join(' \u00B7 ')} \u00B7 ${formatAmount(step.lifetimeCharge)} lifetime Charge`;
    return stop;
  });
  ui.levelRoad.replaceChildren(...stops);
  ui.levelRoad.hidden = stops.length === 0;

  const stats = [];
  const stat = (text, tip) => {
    const chip = document.createElement('span');
    chip.className = 'level-stat';
    chip.textContent = text;
    chip.dataset.tip = tip;
    stats.push(chip);
  };
  if ((p.stoneTier || 1) > 1 || road.some((s) => s.newTier)) {
    stat(`\u2605 Tier ${p.stoneTier || 1} +${Math.round((p.tierBonusBasisPoints || 0) / 100)}%`, 'Stone tier: extra Coins on every TOPPLE, rising every few levels');
  }
  if (flags.toppleMultiplier) {
    stat(`x${multiplierText(p.multiplierBonusBasisPoints)} / x${multiplierText(p.multiplierMaxBonusBasisPoints)}`, 'Topple Multiplier now / its cap at this level. Combos raise it; each level raises the cap');
  }
  ui.levelStats.replaceChildren(...stats);
}

/** HUD Charge and the progression panel (Phase 4); hidden when the config has no progression. */
function renderProgression(boot, locked) {
  const p = boot.progression;
  const flags = boot.featureFlags || {};
  const active = Boolean(flags.toppleCharge || flags.perfectTopple || flags.legacy || flags.capacityUpgrades || flags.toppleMultiplier);
  ui.chargeItem.hidden = !flags.toppleCharge;
  ui.chargeItem.parentElement.classList.toggle('with-charge', Boolean(flags.toppleCharge));
  ui.progressPanel.hidden = !active;
  ui.railLevel.hidden = !active;
  ui.railPerfect.hidden = !active || !flags.perfectTopple;
  if (!active) {
    ui.railCards.hidden = true;
    return;
  }
  setText(ui.railLevelValue, String(p.level));
  const perfectPreview = boot.activeSequence.preview.progression ? boot.activeSequence.preview.progression.perfect : null;
  // A ready target is flagged on the rail, so it is seen without opening the sheet.
  ui.railPerfectValue.hidden = !(perfectPreview && perfectPreview.claimable);
  setText(ui.railPerfectValue, '!');
  const next = p.nextLevel;
  const fill = next ? Math.max(0, Math.min(1, p.lifetimeCharge / Math.max(1, next.lifetimeCharge))) : 1;
  setText(ui.charge, formatHudAmount(p.charge));
  ui.chargeItem.dataset.tip = `Charge: spend on upgrades. The badge is your level. You have ${formatAmount(p.charge)}.`;
  setText(ui.chargeLabel, `Charge Lv ${p.level}`);
  setText(ui.hudLevel, String(p.level));
  ui.chargeItem.style.setProperty('--fill', String(fill));
  setText(ui.levelValue, String(p.level));
  ui.levelMeter.style.setProperty('--fill', String(fill));
  setText(ui.levelMeterText, next ? `${formatAmount(p.lifetimeCharge)} / ${formatAmount(next.lifetimeCharge)}` : 'Highest level');
  ui.levelMeter.setAttribute('aria-label', next
    ? `Lifetime Charge ${p.lifetimeCharge} of ${next.lifetimeCharge} for level ${next.level}`
    : 'Highest level reached');
  const unlock = (p.unlocks || [])[0];
  const unlockNames = unlock ? p.unlocks.filter((u) => u.unlockLevel === unlock.unlockLevel).map((u) => u.displayName).join(', ') : '';
  setText(ui.levelNote, unlock
    ? `Level ${unlock.unlockLevel} unlocks ${unlockNames}.`
    : 'Every stone type is unlocked. Levels never end: each one raises the Topple Multiplier cap.');
  setText(ui.multiplierNote, flags.toppleMultiplier
    ? `Topple Multiplier x${multiplierText(p.multiplierBonusBasisPoints)} on ${p.multiplierRewardTypes.join(', ')} (up to x${multiplierText(p.multiplierMaxBonusBasisPoints)}${p.multiplierMaxBonusPerLevelBasisPoints > 0 ? ` at this level; the cap rises ${p.multiplierMaxBonusPerLevelBasisPoints / 100}% per level` : ''}); +${p.multiplierStepBasisPoints / 100}% per qualifying TOPPLE with a combo.`
    : '');
  renderLevelRoad(p, flags);

  const upgrade = p.capacityUpgrade;
  ui.upgrade.parentElement.hidden = !upgrade;
  if (upgrade) {
    setText(ui.capacityValue, String(upgrade.capacity));
    setText(ui.upgradeNote, upgrade.atMaximum
      ? `${upgrade.maxCapacity === null ? 'Unbounded' : upgrade.maxCapacity} \u2713`
      : `${upgrade.capacity} \u2192 ${upgrade.capacityAfter}`);
    ui.upgradeNote.dataset.tip = 'More turn room. The new room fills over time';
    setText(ui.upgrade, upgrade.atMaximum ? 'MAX' : `Upgrade \u26A1${formatAmount(upgrade.cost)}`);
    ui.upgrade.disabled = locked || upgrade.atMaximum || !upgrade.affordable;
  }

  const target = p.perfectTarget;
  ui.perfectTarget.parentElement.hidden = !flags.perfectTopple;
  const perfect = boot.activeSequence.preview.progression ? boot.activeSequence.preview.progression.perfect : null;
  setText(ui.perfectTarget, target ? target.description : 'A target appears with your next PLACE.');
  setText(ui.perfectProgress, perfect
    ? `Progress ${perfect.current}/${perfect.needed}${perfect.minLength > perfect.length ? `, stones ${perfect.length}/${perfect.minLength}` : ''}${perfect.claimable ? ': met, your next TOPPLE claims it' : ''}`
    : '');
  setText(ui.perfectReward, target
    ? `Reward ${formatAmounts(target.target.rewards)}${target.target.charge ? ` + ${target.target.charge} Charge` : ''}. Claimed so far: ${p.perfectClaims}.`
    : '');

  ui.frozenCard.hidden = !(p.frozenBankCap && p.frozenBankCap.length);
  setText(ui.frozenNote, p.frozenBank.length
    ? `${formatAmounts(p.frozenBank)} banked (holds up to ${formatAmounts(p.frozenBankCap)}); your next qualifying TOPPLE pays it.`
    : `Empty. Freeze stones bank a bonus (up to ${formatAmounts(p.frozenBankCap)}) for your next qualifying TOPPLE.`);
  renderLegacy(boot, locked);
}

/** Legacy loadout and inventory; rebuilt only when they change, so keyboard focus stays on the chosen tile. */
function renderLegacy(boot, locked) {
  const p = boot.progression;
  const flags = boot.featureFlags || {};
  ui.legacyArea.hidden = !flags.legacy;
  ui.railCards.hidden = !flags.legacy;
  if (!flags.legacy) {
    return;
  }
  ui.railCardsValue.hidden = p.inventory.length === 0;
  setText(ui.railCardsValue, String(p.inventory.length));
  const editable = p.loadoutEditable && !locked;
  const signature = JSON.stringify([p.loadout, p.inventory, p.loadoutSlots, editable]);
  if (signature === state.legacySignature) {
    return;
  }
  state.legacySignature = signature;
  const focused = document.activeElement && document.activeElement.dataset ? document.activeElement.dataset.item : null;
  setText(ui.loadoutNote, p.loadoutEditable
    ? `Choose up to ${p.loadoutSlots} cards. The first PLACE locks them into the sequence.`
    : 'Locked by the first PLACE of this sequence; it can change again after the next TOPPLE.');
  const byItem = new Map(p.inventory.map((i) => [i.itemId, i]));
  const slots = [];
  for (let i = 0; i < p.loadoutSlots; i += 1) {
    const item = byItem.get(p.loadout[i]);
    const slot = document.createElement('li');
    slot.className = item ? 'loadout-slot' : 'loadout-slot empty';
    if (item) {
      const name = document.createElement('span');
      name.textContent = `${item.displayName} (${levelText(item)})`;
      slot.append(name);
      if (p.loadoutEditable) {
        const remove = document.createElement('button');
        remove.type = 'button';
        remove.className = 'secondary';
        remove.dataset.item = item.itemId;
        remove.textContent = 'Remove';
        remove.setAttribute('aria-label', `Remove ${item.displayName} from the loadout`);
        remove.disabled = !editable;
        slot.append(remove);
      }
    } else {
      slot.textContent = `Empty slot ${i + 1}`;
    }
    slots.push(slot);
  }
  ui.loadoutSlots.replaceChildren(...slots);
  const tiles = p.inventory.map((item) => {
    const entry = document.createElement('li');
    const tile = document.createElement('button');
    tile.type = 'button';
    tile.className = 'legacy-item';
    tile.dataset.item = item.itemId;
    tile.dataset.rarity = item.rarity;
    tile.setAttribute('aria-pressed', item.equipped ? 'true' : 'false');
    tile.disabled = !editable;
    const name = document.createElement('span');
    name.className = 'legacy-name';
    name.textContent = item.displayName;
    const rank = document.createElement('span');
    rank.className = 'legacy-rank';
    rank.textContent = item.endless ? `Lv ${item.rank}` : `Rank ${item.rank}/${item.maxRank}`;
    const effect = document.createElement('span');
    effect.className = 'legacy-effect';
    effect.textContent = item.effect;
    tile.append(name, rank, effect);
    if (item.endless) {
      // Copies towards the next level, as a bar and as text (never colour alone).
      const copies = document.createElement('span');
      copies.className = 'legacy-copies';
      copies.style.setProperty('--fill', String(Math.min(1, item.copies / Math.max(1, item.copiesNeeded))));
      copies.textContent = `${item.copies}/${item.copiesNeeded} copies to Lv ${item.rank + 1}`;
      tile.append(copies);
    }
    if (item.nextEffect) {
      const next = document.createElement('span');
      next.className = 'legacy-next';
      next.textContent = `Next level: ${item.nextEffect}`;
      tile.append(next);
    }
    tile.setAttribute('aria-label', `${item.displayName}, ${levelText(item)}: ${item.effect}${item.equipped ? ', in a slot' : ''}`);
    entry.append(tile);
    return entry;
  });
  ui.inventory.replaceChildren(...(tiles.length ? tiles : [listItem('No Legacy cards yet: Legacy stones reveal them at a qualifying TOPPLE.', 'progress')]));
  if (focused) {
    const again = ui.legacyArea.querySelector(`[data-item="${CSS.escape(focused)}"]`);
    if (again) {
      again.focus();
    }
  }
}

/** "Lv 4, 2/4 copies" for an endless Legacy card, "rank 2/3" for a capped item (v4). */
function levelText(item) {
  return item.endless ? `Lv ${item.rank}, ${item.copies}/${item.copiesNeeded} copies` : `rank ${item.rank}/${item.maxRank}`;
}

/** Equip or unequip an owned item: one PUT /legacy-loadout intent with the whole new loadout. */
function toggleLegacy(itemId) {
  const boot = state.boot;
  if (!boot || !boot.progression.loadoutEditable || state.busy || state.pending || state.playback) {
    return;
  }
  const loadout = boot.progression.loadout.slice();
  const index = loadout.indexOf(itemId);
  if (index >= 0) {
    loadout.splice(index, 1);
  } else if (loadout.length >= boot.progression.loadoutSlots) {
    setStatus(`All ${boot.progression.loadoutSlots} slots are in use: remove an item first.`);
    return;
  } else {
    loadout.push(itemId);
  }
  submit(loadoutIntent(boot.revision, loadout));
}

function sumByType(entries) {
  const totals = new Map();
  for (const entry of entries) {
    totals.set(entry.rewardType, (totals.get(entry.rewardType) || 0) + entry.amount);
  }
  // Same order as the server's totals (ordinal by reward type), so every summary line lists types alike.
  return Array.from(totals, ([rewardType, amount]) => ({ rewardType, amount }))
    .sort((a, b) => (a.rewardType < b.rewardType ? -1 : a.rewardType > b.rewardType ? 1 : 0));
}

const REACTION_VERBS = { FireBurst: 'burned', LightningStrike: 'struck', ChainReplay: 'replayed', MagnetPull: 'pulled from' };
const MAX_REACTION_LINES = 12;

/** One line per firing: what it reached and what its effects granted (ledger entries reaction:{event}). */
function reactionList(run) {
  const bySequence = new Map();
  for (const entry of run.ledger.filter((e) => e.sourceType === 'Reaction')) {
    const sequence = Number(entry.ruleId.slice('reaction:'.length));
    bySequence.set(sequence, [...(bySequence.get(sequence) || []), entry]);
  }
  const list = document.createElement('ul');
  list.className = 'reveal-list reaction-list';
  for (const burst of run.reactions.slice(0, MAX_REACTION_LINES)) {
    const source = run.stones[burst.sourcePosition];
    const name = source ? source.definitionId : burst.abilityId;
    const targets = burst.targetPositions.map((p) => `#${p + 1}`).join(', ');
    const strength = burst.abilityId === 'FireBurst' && burst.strengthPercent ? ` at ${burst.strengthPercent}%` : '';
    const depth = burst.depth >= 2 ? ` (chain x${burst.depth})` : '';
    const amounts = sumByType(burst.events.flatMap((sequence) => bySequence.get(sequence) || []));
    list.append(listItem(`${name} #${burst.sourcePosition + 1} ${REACTION_VERBS[burst.abilityId] || 'reached'} ${targets}${strength}${depth}: +${formatAmounts(amounts)}`, 'reaction'));
  }
  if (run.reactions.length > MAX_REACTION_LINES) {
    list.append(listItem(`... and ${run.reactions.length - MAX_REACTION_LINES} more reactions`, 'reaction'));
  }
  return list;
}

/** Summary of a run's progression (Phase 4): bonus stages, Charge, level, Perfect target, Legacy, multiplier, Freeze bank. */
function progressionSummary(run, paragraph) {
  const p = run.progress;
  const parts = [];
  const totals = run.ledgerSummary.progressionTotals || [];
  if (totals.length > 0) {
    parts.push(paragraph(`Progression bonuses: ${formatAmounts(totals)}`));
    const groups = new Map();
    for (const entry of run.ledger.filter((e) => ['Frozen', 'Legacy', 'Perfect', 'Multiplier', 'LevelUp', 'Tier'].includes(e.sourceType))) {
      const key = `${entry.sourceType}:${entry.sourceId}`;
      groups.set(key, [...(groups.get(key) || []), entry]);
    }
    const list = document.createElement('ul');
    list.className = 'reveal-list progression-list';
    for (const entries of groups.values()) {
      const label = stageLabel(entries[0].sourceType, entries[0].sourceId, p);
      list.append(listItem(`${label}: +${formatAmounts(sumByType(entries))}`, 'progression'));
    }
    parts.push(list);
  }
  if (!p.charge.qualifying) {
    parts.push(paragraph('Shorter than the qualifying length: no Charge, Perfect Topple, Legacy item or multiplier step this time.'));
  } else if (p.charge.total > 0) {
    parts.push(paragraph(chargeText(p.charge), 'summary-charge'));
  }
  if (p.levelAfter > p.levelBefore) {
    parts.push(paragraph(`Level up: level ${p.levelAfter}!${p.refillTurns ? ' Turns refilled.' : ''}`, 'summary-charge'));
  }
  if (p.perfect) {
    parts.push(paragraph(p.perfect.claimed
      ? `Perfect Topple claimed: ${describeTarget(p.perfect.target)}. A new target is waiting.`
      : `Perfect target not met yet: ${describeTarget(p.perfect.target)} (${p.perfect.current}/${p.perfect.needed}).`));
  }
  if (p.legacyDrops.length > 0) {
    const drops = document.createElement('ul');
    drops.className = 'reveal-list progression-list';
    for (const drop of p.legacyDrops) {
      drops.append(listItem(drop.surplusCharge > 0
        ? `Legacy #${drop.position + 1}: ${drop.displayName} is at its highest rank, +${drop.surplusCharge} Charge`
        : drop.rankAfter === drop.rankBefore
          ? `Legacy #${drop.position + 1}: ${drop.displayName} copy (${drop.copiesAfter} towards level ${drop.rankAfter + 1})`
          : `Legacy #${drop.position + 1}: ${drop.displayName} ${drop.rankBefore === 0 ? 'new card' : `level ${drop.rankAfter}`}`, 'progression'));
    }
    parts.push(paragraph('Legacy items:'));
    parts.push(drops);
  }
  for (const roll of p.luckyRolls.filter((r) => r.won)) {
    parts.push(paragraph(`${roll.itemId} came up lucky (${roll.chancePercent}% chance).`));
  }
  if (p.multiplierAfterBasisPoints > p.multiplierBasisPoints) {
    parts.push(paragraph(`Topple Multiplier x${multiplierText(p.multiplierBasisPoints)} -> x${multiplierText(p.multiplierAfterBasisPoints)}.`));
  }
  if (p.frozen.paid.length > 0 || p.frozen.bankAfter.length > 0) {
    const paid = p.frozen.paid.length > 0 ? `paid ${formatAmounts(p.frozen.paid)}` : 'nothing to pay';
    const banked = p.frozen.bankAfter.length > 0 ? `; ${formatAmounts(p.frozen.bankAfter)} banked for your next qualifying TOPPLE` : '';
    parts.push(paragraph(`Freeze bank: ${paid}${banked}.`));
  }
  return parts;
}

/** Wallet shown in the HUD: the presentation's reveal while a run plays, otherwise the server's. */
function syncHud() {
  const boot = state.boot;
  if (!boot) {
    return;
  }
  const revealing = director && director.wallet.revealing;
  const coins = revealing ? director.wallet.value('Coins') : balance(boot.wallet, 'Coins');
  const gems = revealing ? director.wallet.value('Gems') : balance(boot.wallet, 'Gems');
  setText(ui.coins, formatHudAmount(coins));
  setText(ui.gems, formatHudAmount(gems));
  if (!revealing) {
    ui.coinsItem.dataset.tip = `Coins: earned by every TOPPLE. You have ${formatAmount(coins)}.`;
    ui.gemsItem.dataset.tip = `Gems: rare rewards. You have ${formatAmount(gems)}.`;
  }
}

// The running season's theme dresses the field (continuation spec 7); unknown ids render as the meadow.
let shownEnvironment = null;
function applyEnvironment(boot) {
  const id = (boot && boot.event && boot.event.theme) || (boot && boot.meta && boot.meta.season && boot.meta.season.themeId) || 'meadow';
  if (renderer && typeof renderer.setEnvironment === 'function' && id !== shownEnvironment) {
    renderer.setEnvironment(id);
    shownEnvironment = id;
  }
}

function renderEvent(boot) {
  const event = boot && boot.event;
  ui.eventBanner.hidden = !event;
  if (event) {
    ui.eventBanner.textContent = `${event.title} · ends ${new Date(event.endsAt).toLocaleString()}`;
  }
}

function render() {
  renderIdentity();
  const boot = state.boot;
  if (features) {
    features.update(boot);
  }
  applyEnvironment(boot);
  renderEvent(boot);
  if (!boot) {
    ui.place.disabled = true;
    ui.topple.disabled = true;
    return;
  }
  const sequence = boot.activeSequence;
  const locked = state.busy || state.pending !== null || state.playback !== null;
  setText(ui.turns, formatHudAmount(boot.turnWallet.current));
  setText(ui.turnCapacity, formatHudAmount(boot.turnWallet.capacity));
  ui.turnsItem.dataset.tip = `Turns: one per PLACE, they refill over time and on level-up. You have ${formatAmount(boot.turnWallet.current)} of ${formatAmount(boot.turnWallet.capacity)}.`;
  // The HUD meter (css/app.css) fills to the authoritative turn wallet.
  ui.turnsItem.style.setProperty('--fill', String(Math.max(0, Math.min(1, boot.turnWallet.current / Math.max(1, boot.turnWallet.capacity)))));
  syncHud();
  ui.place.disabled = locked || boot.turnWallet.current < 1 || sequence.stones.length >= sequence.preview.maxLength;
  if (autoPlace && autoPlace.active) {
    // While AUTO runs the button is its STOP control, even between requests.
    ui.place.disabled = false;
  }
  renderAutoPlace();
  ui.topple.disabled = locked || sequence.stones.length === 0;
  const dev = isDevSandbox();
  for (const button of [ui.devTurnAmount, ui.devAddTurns, ui.devPlaceN, ui.devRefill, ui.devPlace10, ui.devPlace50]) {
    button.disabled = locked;
  }
  if (dev && !document.title.startsWith('DEV')) {
    document.title = `DEV - ${document.title}`;
  }
  renderPreview(sequence.preview);
  renderProgression(boot, locked);
  const text = caption(sequence);
  setText(ui.caption, text);
  ui.canvas.setAttribute('aria-label', text);
  if (panel) {
    panel.update(sequence.stones, boot.stoneCatalog);
  }
  if (director) {
    director.showSequence(sequence.stones);
    requestFrame();
  }
  updateCountdown();
}

function updateCountdown() {
  const wallet = state.boot && state.boot.turnWallet;
  if (!wallet) {
    return;
  }
  if (!wallet.nextTurnAt) {
    setText(ui.nextTurn, 'Full');
    return;
  }
  const remaining = Date.parse(wallet.nextTurnAt) - (Date.now() + state.clockOffsetMs);
  if (remaining <= 0) {
    setText(ui.nextTurn, '0:00');
    // The server decides when a turn exists; ask it instead of incrementing locally.
    if (!state.busy && !state.pending && !state.playback && Date.now() - state.lastRefreshAt > 2000) {
      refresh();
    }
    return;
  }
  const seconds = Math.ceil(remaining / 1000);
  setText(ui.nextTurn, `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`);
}

// A snapshot older than what the UI already shows (for example a countdown refresh that overlapped a
// PLACE) is ignored; `force` resynchronizes unconditionally after a conflict or a client error.
function applyBootstrap(boot, force) {
  if (!force && state.boot && boot.revision < state.boot.revision) {
    return;
  }
  // A v14 sequence just consumed its last stone: the player moves to the line without a reload.
  if (boot.core && boot.core.mode === 'line' && state.coreMode !== 'line') {
    enterLineMode(boot).catch((error) => setStatus(`Could not load the line: ${error.message}`));
    return;
  }
  state.boot = boot;
  state.authMode = boot.session ? boot.session.authMode : 'local';
  state.clockOffsetMs = Date.parse(boot.serverTime) - Date.now();
  render();
}

async function refresh(force = false) {
  state.lastRefreshAt = Date.now();
  if (state.coreMode === 'line' && lineMode) {
    try {
      await lineMode.refresh(force);
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) {
        signedOut(error);
        return;
      }
      setStatus(`Could not load the line: ${error.message}`);
    }
    return;
  }
  try {
    applyBootstrap(await api.bootstrap(), force);
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) {
      signedOut(error);
      return;
    }
    setStatus(`Could not load the game state: ${error.message}`);
    flash('OFFLINE', 'error');
  }
}

function showRetry(message) {
  ui.retryMessage.textContent = message;
  ui.retryBar.hidden = false;
  ui.retry.focus();
}

function hideRetry() {
  ui.retryBar.hidden = true;
}

/**
 * Presents a committed run. The result is already saved; the presentation only reveals it. A run the
 * presentation cannot show faithfully is not animated: the summary of the saved result is shown.
 */
async function present(run, mode, grants, walletStart) {
  if (!director) {
    return;
  }
  // Nothing to watch in a hidden tab; the summary shows the saved result when the user returns.
  const effectiveMode = document.hidden ? 'Skip' : mode;
  // The panel shows the stones of this run until the summary is closed.
  if (panel) {
    panel.present(run.stones);
  }
  let handle;
  try {
    handle = director.playTopple(run, { mode: effectiveMode, fastSpeedFactor: fastSpeedFactor(), grants, walletStart });
  } catch (error) {
    if (!(error instanceof PresentationError)) {
      throw error;
    }
    console.warn('The run cannot be animated; showing its saved summary.', error);
    return;
  }
  state.playback = handle;
  render();
  // Animation frames pause in hidden tabs; this timer guarantees that playback, and the UI lock, always end.
  const fallback = setTimeout(() => handle.skip(), handle.script.durationMs + 2000);
  try {
    await handle.done;
  } finally {
    clearTimeout(fallback);
    state.playback = null;
    if (panel) {
      panel.setActive(-1);
    }
  }
}

function showSummary(run) {
  const body = ui.summaryBody;
  const paragraph = (text, className) => {
    const element = document.createElement('p');
    element.textContent = text;
    if (className) {
      element.className = className;
    }
    return element;
  };
  const positions = new Map(run.stones.map((s) => [s.instanceId, s.position + 1]));
  const summary = run.ledgerSummary;
  const combos = run.combos || [];
  const parts = [
    paragraph(`Granted once: ${formatAmounts(summary.totals)}`, 'summary-totals'),
    paragraph(`Base rewards: ${formatAmounts(summary.baseTotals || summary.guaranteedTotals)}`),
  ];
  if (combos.length > 0) {
    parts.push(paragraph(`Combo bonuses: ${formatAmounts(summary.comboTotals)}`));
    const list = document.createElement('ul');
    list.className = 'reveal-list combo-list';
    for (const combo of combos) {
      const first = combo.positions[0] + 1;
      const last = combo.positions[combo.positions.length - 1] + 1;
      const where = combo.family === 'Collection' ? `${combo.positions.length} stones` : `#${first}-#${last}`;
      list.append(listItem(`${comboLabel(combo)} (${where}): +${formatAmounts(combo.rewards)}`, 'combo'));
    }
    parts.push(list);
  }
  if ((run.reactions || []).length > 0) {
    parts.push(paragraph(`Chain reactions: ${formatAmounts(summary.reactionTotals)}`));
    parts.push(reactionList(run));
  }
  if (run.progress) {
    parts.push(...progressionSummary(run, paragraph));
  }
  parts.push(paragraph(`Mystery bonuses: ${formatAmounts(sumByType(run.ledger.filter((e) => e.sourceType === 'Mystery')))}`));
  if (run.mysteryReveals.length > 0) {
    const reveals = document.createElement('ul');
    reveals.className = 'reveal-list';
    for (const reveal of run.mysteryReveals) {
      reveals.append(listItem(`Mystery #${positions.get(reveal.stoneInstanceId)}: +${formatAmount(reveal.amount)} ${reveal.rewardType}`, 'possible'));
    }
    parts.push(reveals);
  }
  const wilds = (run.wildAssignments || []).filter((w) => w.stoneId);
  if (wilds.length > 0) {
    parts.push(paragraph(`Wild stones: ${wilds.map((w) => `#${w.position + 1} as ${w.stoneId}`).join(', ')}`));
  }
  parts.push(paragraph(`${run.stoneCount} stone${run.stoneCount === 1 ? '' : 's'} toppled${run.isQualifying ? ' (qualifying length)' : ''}. The sequence was reset.`));
  if (run.safetyLimitReached) {
    parts.push(paragraph('Safety limit reached; every computed reward was kept.'));
  }
  parts.push(paragraph(`Run ${run.runId} | outcome ${run.outcomeHash.slice(0, 16)}`, 'summary-meta'));
  body.replaceChildren(...parts);
  if (!ui.dialog.open) {
    ui.dialog.showModal();
  }
}

function applyPlace(result) {
  const sequence = state.boot.activeSequence;
  const wasClaimable = perfectClaimable();
  state.boot.revision = result.revision;
  state.boot.turnWallet = result.turnWallet;
  const stone = result.placedStone;
  if (!sequence.stones.some((s) => s.instanceId === stone.instanceId)) {
    sequence.stones = [...sequence.stones, stone];
  }
  sequence.preview = result.sequencePreview;
  if (state.boot.progression) {
    // The first PLACE locked the Legacy loadout into the sequence; the server refuses changes until the next TOPPLE.
    state.boot.progression = { ...state.boot.progression, loadoutEditable: false };
  }
  if (director) {
    director.placeStone(stone, { mode: selectedMode(), fastSpeedFactor: fastSpeedFactor() });
  }
  bump(ui.turnsItem);
  setStatus(`Placed ${stone.definitionId}${stone.isMystery ? ': a positive surprise resolves at TOPPLE' : ''}.`);
  if (!wasClaimable && perfectClaimable()) {
    celebratePerfect();
  }
}

/** The Perfect target just became claimable: a burst on the Perfect rail and TOPPLE; AUTO keeps placing. */
function celebratePerfect() {
  setStatus('Perfect target met: TOPPLE to claim it.');
  flash('PERFECT!');
  if (reducedMotionQuery.matches) {
    return;
  }
  for (const element of [ui.railPerfect, ui.topple]) {
    element.classList.remove('perfect-burst');
    void element.offsetWidth; // restart the CSS animation
    element.classList.add('perfect-burst');
  }
}

async function applyTopple(run) {
  setStatus('Topple saved. Revealing the result...');
  const walletStart = state.boot.wallet;
  // The committed wallet is authoritative now; the presentation only animates the HUD towards it.
  state.boot.wallet = run.wallet;
  await present(run, selectedMode(), true, walletStart);
  await refresh();
  // A heavy sequence may have stepped quality down; a finished TOPPLE restores the ceiling.
  if (quality) {
    const before = quality.tier;
    if (quality.reset() !== before) {
      applyQuality(quality.tier);
    }
  }
  setStatus(`Topple complete: ${formatAmounts(run.ledgerSummary.totals)}.`);
  if (run.progress && run.progress.levelAfter > run.progress.levelBefore) {
    flash(`LEVEL ${run.progress.levelAfter}!`);
  }
  showSummary(run);
}

/** Capacity upgrade or loadout change (Phase 4): the answer carries the new revision and progression. */
async function applyProgression(intent, result) {
  state.boot.revision = result.revision;
  state.boot.turnWallet = result.turnWallet;
  state.boot.progression = result.progression;
  if (intent.kind === 'upgrade') {
    bump(ui.turnsItem);
    setStatus(`Capacity upgraded to ${result.turnWallet.capacity} turns; the new room fills by regeneration.`);
  } else {
    const p = result.progression;
    const names = p.loadout.map((id) => (p.inventory.find((i) => i.itemId === id) || { displayName: id }).displayName);
    setStatus(names.length > 0 ? `Legacy loadout saved: ${names.join(', ')}.` : 'Legacy loadout cleared.');
  }
  // The preview of the empty sequence depends on the loadout; the server recomputes it.
  await refresh();
}

const SUBMIT_STATUS = { place: 'Placing a stone...', topple: 'Toppling...', upgrade: 'Upgrading turn capacity...', loadout: 'Saving the Legacy loadout...' };

// ---- HOLD FOR AUTO PLACE ---------------------------------------------------------------------

// A lost PLACE answer during AUTO is resent with the same key and body (never applied twice) before AUTO gives up.
const AUTO_RETRY_DELAYS_MS = [400, 1200, 2500];

const AUTO_STOP_STATUS = {
  'no-turns': 'out of turns',
  full: 'the sequence is at its maximum length',
  topple: 'TOPPLE',
  tap: 'the screen was touched',
  hidden: 'the page was hidden',
  sheet: 'a screen was opened',
  stopped: 'stopped',
};

function perfectClaimable() {
  const preview = state.boot && state.boot.activeSequence.preview.progression;
  return Boolean(preview && preview.perfect && preview.perfect.claimable);
}

/** Why AUTO may not place the next stone, or null. The server still decides every PLACE on its own. */
function autoStopReason() {
  const boot = state.boot;
  if (!boot) {
    return 'signed-out';
  }
  if (!autoPlace || !autoPlace.active) {
    state.autoRetries = 0;
  }
  if (state.pending && !(state.pending.kind === 'place' && state.autoRetries < AUTO_RETRY_DELAYS_MS.length)) {
    return 'error';
  }
  if (state.playback) {
    return 'topple';
  }
  if (document.hidden) {
    return 'hidden';
  }
  if (document.querySelector('dialog[open]') || sheets.isOpen || (features && features.isOpen())) {
    return 'sheet';
  }
  if (boot.turnWallet.current < 1) {
    return 'no-turns';
  }
  const sequence = boot.activeSequence;
  if (sequence.stones.length >= sequence.preview.maxLength) {
    return 'full';
  }
  // A claimable Perfect target does not stop AUTO: celebratePerfect() shows it and the player decides when to TOPPLE.
  return null;
}

/** One AUTO step: a new PLACE, or after a lost answer the same pending PLACE again (same key), after a short wait. */
async function autoPlaceStep() {
  if (!state.boot) {
    return;
  }
  const pending = state.pending;
  if (!pending) {
    state.autoRetries = 0;
    await submit(placeIntent(state.boot.revision));
    return;
  }
  const delay = AUTO_RETRY_DELAYS_MS[Math.min(state.autoRetries, AUTO_RETRY_DELAYS_MS.length - 1)];
  state.autoRetries += 1;
  await new Promise((resolve) => setTimeout(resolve, delay));
  if (!autoPlace || !autoPlace.active || state.pending !== pending) {
    return;
  }
  state.pending = null;
  await submit(pending);
  if (!state.pending) {
    state.autoRetries = 0;
  }
}

function renderAutoPlace() {
  const on = Boolean(autoPlace && autoPlace.active);
  setText(ui.placeLabel, on ? 'STOP' : 'PLACE');
  setText(ui.placeHint, on ? 'AUTO ON' : 'HOLD = AUTO');
  setText(
    ui.placeDescription,
    on ? 'Press to stop placing automatically.' : 'Press to place one stone. Hold to place automatically.',
  );
}

function onAutoPlaceChange(active, reason) {
  if (active) {
    setStatus('AUTO PLACE on: press PLACE again to stop.');
    flash('AUTO', 'info');
  } else if (reason && reason !== 'error' && reason !== 'signed-out') {
    // A failed PLACE keeps its own message and Retry bar.
    setStatus(`AUTO PLACE ended: ${AUTO_STOP_STATUS[reason] || reason}.`);
    if (reason === 'no-turns') {
      flash('NO TURNS', 'error');
    } else if (reason === 'full') {
      flash('FULL: TOPPLE!', 'info');
    }
  }
  if (!active && state.pending && ui.retryBar.hidden) {
    // AUTO gave up resending a lost PLACE (or was stopped meanwhile): the player decides with Retry.
    showRetry(state.pendingMessage || 'The last PLACE got no answer.');
  }
  render();
}

function stopAutoPlace(reason) {
  if (autoPlace) {
    autoPlace.stop(reason);
  }
}

function handleFailure(intent, error) {
  if (!(error instanceof ApiError)) {
    // A client-side defect after a response: show the authoritative state instead of guessing.
    state.pending = null;
    setStatus(`Unexpected client error: ${String(error)}`);
    return refresh(true);
  }
  if (error.status === 401) {
    signedOut(error);
    return undefined;
  }
  if (error.retryable) {
    state.pending = intent;
    state.pendingMessage = `${error.message} Retry resends the same request; it can never be applied twice.`;
    setStatus('');
    // AUTO resends a lost PLACE quietly first; the Retry bar appears only if it gives up (onAutoPlaceChange).
    if (!(autoPlace && autoPlace.active && intent.kind === 'place' && state.autoRetries < AUTO_RETRY_DELAYS_MS.length)) {
      showRetry(state.pendingMessage);
    }
    return undefined;
  }
  state.pending = null;
  setStatus(error.message);
  flash(error.message, 'error');
  // Awaited by submit(), so a running AUTO sends its next PLACE with the refreshed revision.
  return error.status === 409 || error.status === 422 ? refresh(true) : undefined;
}

async function submit(intent) {
  // A second click while a request is in flight sends nothing.
  if (state.busy) {
    return;
  }
  state.busy = true;
  hideRetry();
  render();
  setStatus(SUBMIT_STATUS[intent.kind] || 'Working...');
  try {
    const result = await api.submit(intent);
    state.pending = null;
    if (intent.kind === 'place') {
      applyPlace(result);
    } else if (intent.kind === 'topple') {
      await applyTopple(result);
    } else {
      await applyProgression(intent, result);
    }
  } catch (error) {
    await handleFailure(intent, error);
  } finally {
    state.busy = false;
    render();
  }
}

/** Dev sandbox shortcut: the server runs the real rules; the screen then shows the new state at once. */
async function devShortcut(path, body, describe) {
  stopAutoPlace('stopped');
  if (state.busy || state.pending || state.playback || !state.boot) {
    return;
  }
  state.busy = true;
  render();
  try {
    const result = await api.dev(path, { expectedRevision: state.boot.revision, ...body });
    await refresh(true);
    setStatus(describe(result));
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) {
      signedOut(error);
      return;
    }
    setStatus(`Dev shortcut failed: ${error.message}`);
    if (error.status === 409 || error.status === 422) {
      await refresh(true);
    }
  } finally {
    state.busy = false;
    render();
  }
}

function devAmount() {
  const value = Number.parseInt(ui.devTurnAmount.value, 10);
  if (!Number.isInteger(value) || value < 1) {
    setStatus('Enter a whole number of at least 1.');
    ui.devTurnAmount.focus();
    return null;
  }
  return Math.min(value, 10_000);
}

function describeTurns(player) {
  return `Turns: ${player.turnWallet.current} / ${player.turnWallet.capacity}.`;
}
function describePlaced(result) {
  const counts = result.placedStones.map((c) => `${c.count} ${c.stoneId}`).join(', ');
  const stopped = result.stoppedBy === 'NoTurnsAvailable' ? ' Out of turns: use Refill turns.' : result.stoppedBy ? ` Stopped: ${result.stoppedBy}.` : '';
  return `Placed ${result.placed} stone${result.placed === 1 ? '' : 's'} (${counts}).${stopped}`;
}

// ---- Presentation wiring ---------------------------------------------------------------------

async function loadTheme() {
  try {
    const response = await fetch(THEME_URL, { cache: 'no-cache', credentials: 'same-origin' });
    if (!response.ok) {
      throw new Error(`HTTP ${response.status}`);
    }
    const { theme, issues } = normalizeTheme(await response.json(), componentNames());
    if (issues.length > 0) {
      console.warn('Visual theme issues (safe defaults applied):', issues);
    }
    return theme;
  } catch (error) {
    console.warn('Visual theme unavailable; using the built-in look.', error);
    return normalizeTheme(FALLBACK_THEME_SOURCE, componentNames()).theme;
  }
}

function autoQualityCeiling() {
  const coarse = window.matchMedia('(pointer: coarse)').matches;
  const cores = navigator.hardwareConcurrency || 4;
  // Current 3x phones (iPhone 16 Pro) draw the full resolution smoothly; auto still steps down on slow frames.
  const sharpPhone = (window.devicePixelRatio || 1) >= 3;
  return cores <= 2 || (coarse && !sharpPhone) ? 'medium' : 'high';
}

function hudAnchors() {
  const anchors = {};
  for (const [type, element] of [['Coins', ui.coins], ['Gems', ui.gems]]) {
    const rect = element.getBoundingClientRect();
    anchors[type] = { x: rect.left + Math.min(rect.width, 40) / 2, y: rect.top + rect.height / 2 };
  }
  return anchors;
}

function applyQuality(tier) {
  director.setQuality(tier);
  renderer.setQuality(director.quality);
  syncViewport();
  const option = ui.quality.querySelector('option[value="auto"]');
  if (option) {
    option.textContent = quality.preference === 'auto' ? `Auto (${tier})` : 'Auto';
  }
}

function syncViewport() {
  renderer.resize();
  const size = renderer.size;
  director.setViewport(size.width, size.height);
  requestFrame();
}

let frameHandle = 0;
let idleTimer = 0;
let lastFrameAt = 0;
let throttled = false;

function requestFrame() {
  if (idleTimer) {
    clearTimeout(idleTimer);
    idleTimer = 0;
  }
  if (!frameHandle && renderer) {
    frameHandle = requestAnimationFrame(loop);
  }
}

function loop(now) {
  frameHandle = 0;
  if (!throttled && lastFrameAt > 0 && quality.sample(now - lastFrameAt)) {
    applyQuality(quality.tier);
  }
  lastFrameAt = now;
  renderer.render(director.update(now));
  syncHud();
  if (director.animating) {
    throttled = false;
    frameHandle = requestAnimationFrame(loop);
  } else if (!reducedMotionQuery.matches) {
    // Idle scenes keep a slow ambient life (sparkles, pulses) at a lower frame rate.
    throttled = true;
    if (quality && quality.noteIdle(IDLE_FRAME_MS)) {
      applyQuality(quality.tier);
    }
    idleTimer = setTimeout(() => {
      idleTimer = 0;
      frameHandle = requestAnimationFrame(loop);
    }, IDLE_FRAME_MS);
  }
}
async function startPresentation() {
  const theme = await loadTheme();
  autoPlace = new AutoPlace({
    button: ui.place,
    holdMs: theme.timing.autoPlaceHoldMs,
    intervalMs: theme.timing.autoPlaceIntervalMs,
    stopReason: autoStopReason,
    place: autoPlaceStep,
    onChange: onAutoPlaceChange,
  });
  try {
    panel = new SequencePanel({ root: byId('sequence-panel'), theme, reducedMotion: () => reducedMotionQuery.matches });
  } catch (error) {
    console.warn('The placed-stones panel is unavailable; the caption still lists the sequence.', error);
  }
  quality = new QualityController(prefs.quality, autoQualityCeiling());
  director = new Director({
    theme,
    sound,
    canvasRect: () => ui.canvas.getBoundingClientRect(),
    anchors: hudAnchors,
    reducedMotion: reducedMotionQuery.matches,
  });
  director.onFlightArrived = (rewardType) => bump(rewardType === 'Coins' ? ui.coinsItem : rewardType === 'Gems' ? ui.gemsItem : null);
  director.onCue = (cue) => {
    if (panel && cue.kind === CueKind.StoneFall) {
      panel.setActive(cue.position);
    }
  };
  renderer = null;
  shownEnvironment = null;
  // Opt-in WebGL2 preview (?renderer=webgl2); any failure falls back to Canvas 2D. A canvas keeps the
  // first context type it hands out, so each attempt gets a fresh copy of the track canvas.
  const freshTrackCanvas = () => {
    const fresh = ui.canvas.cloneNode(false);
    ui.canvas.replaceWith(fresh);
    ui.canvas = fresh;
  };
  if (new URLSearchParams(window.location.search).get('renderer') === 'webgl2') {
    try {
      const { WebGL2Renderer } = await import('./render/webgl2-renderer.js');
      freshTrackCanvas();
      const preview = assertRenderer(new WebGL2Renderer());
      preview.attach({ world: ui.canvas, overlay: ui.overlay });
      renderer = preview;
    } catch (error) {
      console.warn('WebGL2 preview renderer unavailable, using Canvas 2D.', error);
      freshTrackCanvas();
    }
  }
  if (!renderer) {
    renderer = assertRenderer(new Canvas2DRenderer());
    renderer.attach({ world: ui.canvas, overlay: ui.overlay });
  }
  ui.quality.value = prefs.quality;
  applyQuality(quality.tier);
  if (typeof ResizeObserver === 'function') {
    new ResizeObserver(() => syncViewport()).observe(ui.canvas);
  }
  render();
}

// ---- Events ----------------------------------------------------------------------------------

ui.place.addEventListener('click', () => {
  // A hold that latched AUTO, or the press that stopped it, already did its job.
  if (autoPlace && autoPlace.consumeClick()) {
    return;
  }
  if (state.boot) {
    submit(placeIntent(state.boot.revision));
  }
});

ui.topple.addEventListener('click', () => {
  stopAutoPlace('topple');
  const boot = state.boot;
  if (boot) {
    submit(toppleIntent(boot.revision, boot.activeSequence.sequenceId, selectedMode()));
  }
});

ui.retry.addEventListener('click', () => {
  const intent = state.pending;
  if (intent) {
    state.pending = null;
    submit(intent);
  }
});

ui.dismiss.addEventListener('click', () => {
  state.pending = null;
  hideRetry();
  setStatus('');
  refresh(true);
});

ui.summaryClose.addEventListener('click', () => ui.dialog.close());

  ui.devStripToggle?.addEventListener('click', () => {
    setDevDock(!ui.devStrip.classList.contains('is-open'));
  });
  ui.devRefill.addEventListener('click', () => devShortcut('/api/v1/dev/player/refill', {},
  (player) => `Dev: turns refilled to ${player.turnWallet.current} / ${player.turnWallet.capacity}.`));
ui.devPlace10.addEventListener('click', () => devShortcut('/api/v1/dev/player/place-many', { count: 10 }, describePlaced));
ui.devPlace50.addEventListener('click', () => devShortcut('/api/v1/dev/player/place-many', { count: 50 }, describePlaced));
ui.devAddTurns.addEventListener('click', () => {
  const amount = devAmount();
  if (amount) {
    devShortcut('/api/v1/dev/player/grant-turns', { amount }, describeTurns);
  }
});
ui.devPlaceN.addEventListener('click', () => {
  const amount = devAmount();
  if (amount) {
    devShortcut('/api/v1/dev/player/place-many', { count: amount }, describePlaced);
  }
});

// dev-users mode: switch this tab to another player; the server creates it on first use.
ui.devUserForm.addEventListener('submit', (event) => {
  event.preventDefault();
  const name = ui.devUser.value.trim().toLowerCase();
  if (!isValidDevUser(name)) {
    setStatus('A player name is 1-32 letters, digits, - or _.');
    ui.devUser.focus();
    return;
  }
  if (state.busy || state.playback) {
    return;
  }
  stopAutoPlace('stopped');
    setDevUser(name);
    saveDevUser(name);
    state.devUser = name;
    setDevDock(false);
  state.boot = null;
  state.pending = null;
  hideRetry();
  if (ui.dialog.open) {
    ui.dialog.close();
  }
  setStatus(`Playing as ${name}.`);
  refresh(true);
});

ui.upgrade.addEventListener('click', () => {
  stopAutoPlace('stopped');
  if (state.boot) {
    submit(upgradeIntent(state.boot.revision));
  }
});

// Loadout tiles and slot buttons share one handler; each change is one PUT /legacy-loadout intent.
for (const container of [ui.inventory, ui.loadoutSlots]) {
  container.addEventListener('click', (event) => {
    const button = event.target.closest('button[data-item]');
    if (button && !button.disabled) {
      toggleLegacy(button.dataset.item);
    }
  });
}

// After the summary the fallen sequence resets and the building sequence returns.
ui.dialog.addEventListener('close', () => {
  if (panel) {
    panel.endPresentation();
  }
  if (director) {
    director.finishTopple().then(() => render());
    requestFrame();
  }
  restoreFocus();
});

// The control that opened the summary is usually disabled by then (TOPPLE with an empty sequence), so
// keyboard focus returns to the next useful action instead of falling back to the page (WCAG 2.4.3).
function restoreFocus() {
  const target = [ui.place, ui.topple].find((button) => !button.disabled);
  if (target) {
    target.focus();
  }
}

for (const input of document.querySelectorAll('input[name="animation-mode"]')) {
  input.addEventListener('change', () => {
    prefs.mode = selectedMode();
    savePrefs();
    if (prefs.mode === 'Skip' && state.playback) {
      state.playback.skip();
    }
  });
}

ui.sound.checked = prefs.sound;
ui.sound.addEventListener('change', () => {
  prefs.sound = sound.setEnabled(ui.sound.checked);
  ui.sound.checked = prefs.sound;
  savePrefs();
});

// Browsers only start audio after a user gesture; honour a saved preference on the first one.
document.addEventListener('pointerdown', () => {
  if (prefs.sound && !sound.enabled) {
    sound.setEnabled(true);
  }
}, { once: true });

ui.quality.addEventListener('change', () => {
  prefs.quality = ui.quality.value;
  savePrefs();
  if (quality) {
    applyQuality(quality.setPreference(prefs.quality));
  }
});

reducedMotionQuery.addEventListener('change', (event) => {
  if (director) {
    director.setReducedMotion(event.matches);
  }
});

document.addEventListener('visibilitychange', () => {
  if (document.hidden) {
    stopAutoPlace('hidden');
  }
  if (document.hidden && state.playback) {
    state.playback.skip();
  }
  // Dev sandbox: the dev panel tab may have applied a config or restarted the dev player meanwhile.
  if (!document.hidden && isDevSandbox() && !state.busy && !state.pending && !state.playback) {
    refresh();
  }
});

window.addEventListener('resize', () => {
  if (renderer) {
    syncViewport();
  }
  render();
});

setInterval(updateCountdown, 1000);
features = createFeatures({
  api,
  ApiError,
  newKey: newIdempotencyKey,
  getBoot: () => state.boot,
  refresh: (force) => refresh(force),
  setStatus,
});
async function enterLineMode(boot) {
  if (state.coreMode === 'line' && lineMode) {
    await lineMode.refresh(true);
    return;
  }
  // Domino Rush 2.0 replaces the sequence console entirely; the legacy buttons and rails stay hidden.
  state.coreMode = 'line';
  state.boot = boot;
  director = null;
  renderer = null;
  document.body.classList.add('line-mode');
  document.documentElement.classList.add('line-mode');
  const stage = byId('line-stage');
  if (stage) {
    stage.hidden = false;
  }
  try {
    const module = await import('./line/line-mode.js');
    lineMode = module.startLine({
      boot,
      api,
      features,
      sheets,
      onBoot: (next) => {
        state.boot = next;
        features.update(next);
      },
      intents: {
        knock: (revision, bet) => lineKnockIntent(revision, bet),
        attackStart: (revision, targetId, zoneId, revengeOf) => attackStartIntent(revision, targetId, zoneId, revengeOf),
        attackSubmit: (revision, sessionId, tapMs) => attackSubmitIntent(revision, sessionId, tapMs),
        towerUpgrade: (revision, zoneId) => towerUpgradeIntent(revision, zoneId),
        towerRepair: (revision, zoneId) => towerRepairIntent(revision, zoneId),
        towerCollect: (revision) => towerCollectIntent(revision),
      },
    });
  } catch (error) {
    console.error('Line presentation unavailable.', error);
    setStatus('The line needs a browser with ES modules and canvas.');
    flash('LINE UNAVAILABLE', 'error');
  }
  // The hidden legacy panels (Level, Cards, Settings) still render from the same committed boot; the line's Level button opens one.
  render();
  markBootReady();
}

async function startCore() {
  if (bootGate.busy) {
    return;
  }
  bootGate.busy = true;
  let initial;
  try {
    initial = await api.bootstrap();
  } catch (error) {
    bootGate.busy = false;
    if (error instanceof ApiError && error.status === 401) {
      signedOut(error);
      return;
    }
    setStatus(`Could not load the game state: ${error.message}`);
    flash('OFFLINE', 'error');
    showBootError(t('boot.error', { message: error.message }));
    return;
  }
  bootGate.busy = false;

  if (initial.core && initial.core.mode === 'line') {
    await enterLineMode(initial);
    markBootReady();
    return;
  }

  applyBootstrap(initial, true);
  render();
  markBootReady();
  await startPresentation().catch((error) => {
    // The game stays fully playable without animation; every result is shown in the summary.
    console.error('Presentation unavailable.', error);
    director = null;
    renderer = null;
    setStatus('Animations are unavailable in this browser; results are shown in the summary.');
  });
}

ui.bootRetry?.addEventListener('click', () => {
  if (bootGate.busy) {
    return;
  }
  resetBoot();
  startCore();
});

loadFonts();
startCore();
offerInstall();
registerPwa();







