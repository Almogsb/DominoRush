// Domino Rush 2.0: the endless first-person line.
//
// The server owns every outcome; this module only presents a committed knock and the one STRIKE intent. The canvas is
// a bright, toy-like boardwalk: each stone carries a unique ability emblem, while its two small edge studs still show the
// pips used for matching. Rocco the Raccoon is the guide and changes outfit with the current quest.
//
// It never imports the API client: app.js passes the client and the intent builders in, so presentation stays free of
// the network (VIS-02).

import { mountRocco, setRoccoOutfit } from './rocco.js';
import { createLineScene } from './line-scene.js';
import { createLinePage, lineEl as el } from './line-page.js';
import { submitWithRetry } from '../api.js';
import { createTowerPage } from './tower-page.js';
import { createAttackPage } from './attack-page.js';
import { createSettingsPage } from './settings-page.js';

const FTE_STEPS = [
  {
    title: 'Meet Rocco!',
    text: 'Rocco is your line buddy. He will help you find the best stones and keep the run alive.',
    outfit: 'explorer',
    say: 'Hi! I am Rocco. Let us build the longest line!',
  },
  {
    title: 'Tap STRIKE',
    text: 'Every STRIKE spends one turn and reveals one stone. A stone connects when either of its edge studs matches the line.',
    outfit: 'explorer',
    say: 'See the studs on the edges? Match one and the line grows.',
  },
  {
    title: 'Match the edge',
    text: 'Each stone has a unique power. Gold pays Coins, Gems pay Gems, Fire guarantees the next match, Echo and Bomb add stones, Chain replays, Attack arms a raid and Shield protects. Rocco catches your first 3 misses each run.',
    outfit: 'pirate',
    say: 'Fire, Chain, Echo, Attack, Shield... every stone is a little power-up!',
  },
  {
    title: 'Break is not the end',
    text: 'A mismatch ends the run, not the line. You keep every reward, and an armed attack fires at the end of the run.',
    outfit: 'builder',
    say: 'If it breaks, we keep the loot and hit a rival tower. Simple!',
  },
];

const byId = (id) => document.getElementById(id);

const BET_STORAGE_KEY = 'dominorush.line.bet';
const AUTO_HOLD_MS = 600;
const pause = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

function readBet() {
  try {
    const saved = Number(localStorage.getItem(BET_STORAGE_KEY));
    return Number.isInteger(saved) && saved >= 1 ? saved : 1;
  } catch {
    return 1;
  }
}

function saveBet(value) {
  try {
    localStorage.setItem(BET_STORAGE_KEY, String(value));
  } catch {
    // Private mode: the choice lasts for this page only.
  }
}

function lineBets(lineState) {
  return Array.isArray(lineState.bets) && lineState.bets.length > 0 ? lineState.bets : [1];
}

function turnsText(count) {
  return `${count} turn${count === 1 ? '' : 's'}`;
}

function multiplierText(bp) {
  return `x${(bp / 10000).toFixed(2)}`;
}

function formatAmount(value) {
  const number = Number(value) || 0;
  if (number >= 1_000_000) {
    return `${(number / 1_000_000).toFixed(number >= 10_000_000 ? 0 : 1)}M`;
  }
  if (number >= 10_000) {
    return `${(number / 1_000).toFixed(number >= 100_000 ? 0 : 1)}K`;
  }
  return String(number);
}

function rewardText(amounts) {
  if (!amounts || amounts.length === 0) {
    return 'no reward';
  }
  return amounts.map((r) => `+${r.amount} ${r.rewardType}`).join(', ');
}

export function startLine({ boot, api, features, sheets, onBoot, intents }) {
  let current = boot;
  let busy = false;
  let auto = false;
  let holdTimer = null;
  let holdFired = false;
  let autoTimer = null;
  let disposed = false;

  const canvas = byId('line-canvas');
  const stage = byId('line-stage');
  const scene = canvas && stage ? createLineScene(canvas, stage) : null;
  const button = byId('strike-button');
  button?.style.setProperty('--strike-hold-ms', `${AUTO_HOLD_MS}ms`);
  const statusNode = byId('line-status');
  const armedNode = byId('line-armed');
  const roccoHost = byId('rocco');
  const roccoBubble = byId('rocco-bubble');
  const strikeMultiplier = byId('strike-multiplier');
  const helpButton = byId('line-help-button');
  const fte = {
    root: byId('line-fte'),
    rocco: byId('line-fte-rocco'),
    title: byId('line-fte-title'),
    text: byId('line-fte-text'),
    dots: byId('line-fte-dots'),
    next: byId('line-fte-next'),
    skip: byId('line-fte-skip'),
  };
  const hud = {
    level: byId('line-level-value'),
    coins: byId('line-coins-value'),
    gems: byId('line-gems-value'),
    streak: byId('line-streak-value'),
    multiplier: byId('line-multiplier-value'),
    tokens: byId('line-token-value'),
    shields: byId('line-shield-value'),
    turns: byId('line-turns-value'),
  };
  const pageRoot = byId('line-page');
  const linePage = pageRoot ? createLinePage({
    root: pageRoot,
    title: byId('line-page-title'),
    actions: byId('line-page-actions'),
    body: byId('line-page-body'),
    back: byId('line-page-back'),
    stage,
    onHidden: () => {
      setOutfit('explorer');
      updateHud();
    },
  }) : null;
  let fteStep = 0;
  let sayTimer = null;
  let audioContext = null;
  let soundOn = readSound();
  let bet = readBet();

  function currentBets() {
    return lineBets(line());
  }

  function clampBet() {
    const list = currentBets();
    if (!list.includes(bet)) {
      const lower = list.filter((value) => value <= bet);
      bet = lower.length > 0 ? lower[lower.length - 1] : list[0];
      saveBet(bet);
    }
  }

  function strikeCost(state = line()) {
    return bet * (state.strikeCost ?? 1);
  }

  function betHint() {
    return `x${bet} costs ${turnsText(strikeCost())} per STRIKE and multiplies this one stone's reward by x${bet}`;
  }

  function readSound() {
    try {
      return localStorage.getItem('dr2.sound') !== 'off';
    } catch {
      return true;
    }
  }

  function setSound(on) {
    soundOn = on;
    try {
      localStorage.setItem('dr2.sound', on ? 'on' : 'off');
    } catch {
      // Private mode: the choice lasts for this page only.
    }
  }

  function tone(frequency, duration, type = 'sine', volume = 0.035) {
    if (!soundOn) return;
    try {
      const Audio = window.AudioContext || window.webkitAudioContext;
      if (!Audio) return;
      audioContext ??= new Audio();
      const now = audioContext.currentTime;
      const oscillator = audioContext.createOscillator();
      const gain = audioContext.createGain();
      oscillator.type = type;
      oscillator.frequency.setValueAtTime(frequency, now);
      gain.gain.setValueAtTime(0.0001, now);
      gain.gain.exponentialRampToValueAtTime(volume, now + 0.012);
      gain.gain.exponentialRampToValueAtTime(0.0001, now + duration);
      oscillator.connect(gain).connect(audioContext.destination);
      oscillator.start(now);
      oscillator.stop(now + duration + 0.02);
    } catch {
      // Audio is optional; a blocked context never blocks a strike.
    }
  }

  function clack(volume = 0.035) {
    if (!soundOn) return;
    try {
      const Audio = window.AudioContext || window.webkitAudioContext;
      if (!Audio) return;
      audioContext ??= new Audio();
      const rate = audioContext.sampleRate;
      const length = Math.max(1, Math.floor(rate * 0.055));
      const buffer = audioContext.createBuffer(1, length, rate);
      const data = buffer.getChannelData(0);
      for (let i = 0; i < length; i++) {
        data[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / length, 3);
      }
      const source = audioContext.createBufferSource();
      const filter = audioContext.createBiquadFilter();
      const gain = audioContext.createGain();
      const now = audioContext.currentTime;
      source.buffer = buffer;
      filter.type = 'bandpass';
      filter.frequency.value = 1700;
      filter.Q.value = 0.9;
      gain.gain.setValueAtTime(volume, now);
      gain.gain.exponentialRampToValueAtTime(0.0001, now + 0.09);
      source.connect(filter).connect(gain).connect(audioContext.destination);
      source.start(now);
    } catch {
      // A blocked context never blocks a strike.
    }
  }

  function setStatus(text) {
    if (statusNode) {
      statusNode.textContent = text;
    }
  }

  function say(text, ms = 2800) {
    if (!roccoBubble) return;
    roccoBubble.textContent = text;
    roccoBubble.classList.add('is-visible');
    clearTimeout(sayTimer);
    sayTimer = setTimeout(() => roccoBubble.classList.remove('is-visible'), ms);
  }

  function setOutfit(name) {
    setRoccoOutfit(roccoHost, name);
    if (fte.rocco && !fte.root?.hidden) {
      mountRocco(fte.rocco, name);
    }
  }

  function autoOutfit() {
    if (linePage?.isOpen() || (fte.root && !fte.root.hidden)) {
      return;
    }
    setOutfit(line().armedAttack ? 'pirate' : 'explorer');
  }

  function renderFte() {
    const step = FTE_STEPS[fteStep];
    if (!step) return;
    if (fte.title) fte.title.textContent = step.title;
    if (fte.text) fte.text.textContent = step.text;
    if (fte.next) fte.next.textContent = fteStep === FTE_STEPS.length - 1 ? 'Start the line' : 'Next';
    if (fte.dots) {
      fte.dots.replaceChildren();
      FTE_STEPS.forEach((_, index) => {
        const dot = el('span', `line-fte-dot${index === fteStep ? ' is-active' : ''}`);
        fte.dots.append(dot);
      });
    }
    if (fte.rocco) {
      mountRocco(fte.rocco, step.outfit);
    }
  }

  function showFte(step = 0) {
    fteStep = Math.max(0, Math.min(FTE_STEPS.length - 1, step));
    if (!fte.root) return;
    fte.root.hidden = false;
    stage?.classList.add('fte-open');
    renderFte();
    fte.next?.focus({ preventScroll: true });
  }

  function hideFte(done) {
    if (!fte.root) return;
    fte.root.hidden = true;
    stage?.classList.remove('fte-open');
    if (done) {
      try {
        localStorage.setItem('dr2.fte', 'done');
      } catch {
        // Private mode: show it again next time; no game state is touched.
      }
      setOutfit('explorer');
      say('The line is yours. Tap STRIKE!', 3200);
      if ((line().attackPending || current.meta?.battle?.activeSession) && !linePage?.isOpen()) {
        setTimeout(() => openAttackPage(), 450);
      }
    }
  }

  function fteKey(event) {
    if (!fte.root || fte.root.hidden) return;
    if (event.key === 'Escape') {
      hideFte(true);
    }
  }

  function line() {
    return current.line ?? {
      position: 0, openPip: null, streak: 0, multiplierBp: 10000,
      keyArmed: false, skipArmed: false, armedAttack: false, armedBonus: false, attackPending: false,
      tokens: 0, shields: 0, maxShields: 0, revealsThisKnock: 0, strikeCost: 1, autoKnockMs: 900, bets: [1],
    };
  }

  function setNavButton(id, visible, badge) {
    const node = byId(id);
    if (!node) return;
    node.hidden = !visible;
    const badgeNode = node.querySelector('.line-nav-badge');
    if (badgeNode) {
      badgeNode.hidden = !badge;
      badgeNode.textContent = badge === null || badge === undefined ? '' : String(badge);
    }
  }

  function renderNav() {
    const meta = current.meta || {};
    const battle = meta.battle;
    const state = line();
    const charges = current.line ? Number(state.tokens) || 0 : (battle?.charges?.length ?? 0);
    setNavButton('line-tower-button', Boolean(battle), null);
    setNavButton('line-attack-button', Boolean(battle), battle?.activeSession ? '!' : charges || null);
    const machine = meta.machine;
    const affordableMachine = machine ? machine.tracks.filter((track) => track.affordable).length : 0;
    setNavButton('line-machine-button', Boolean(machine), affordableMachine || null);
    const empire = meta.empire;
    const affordableEmpire = empire ? empire.buildings.filter((building) => building.affordable).length : 0;
    setNavButton('line-empire-button', Boolean(empire), affordableEmpire || null);
    setNavButton('line-daily-button', Boolean(meta.daily), meta.daily?.canClaim ? '!' : null);
    setNavButton('line-season-button', Boolean(meta.season), meta.season?.claimable || null);
    const sideGames = meta.sideGames?.active ?? [];
    const sideTurns = sideGames.reduce((sum, view) => sum + (view.sideTurns || 0), 0);
    setNavButton('line-side-games-button', sideGames.length > 0, sideTurns || null);
    setNavButton('line-shop-button', Boolean(meta.economy), null);
    const unread = meta.notifications?.unread || 0;
    setNavButton('line-inbox-button', Boolean(meta.notifications), unread || null);
    byId('line-inbox-button')?.setAttribute('aria-label', unread ? `Inbox and notifications, ${unread} unread` : 'Inbox and notifications');
  }

  function updateHud() {
    clampBet();
    const state = line();
    const wallet = current.wallet ?? [];
    const balance = (type) => Number(wallet.find((entry) => entry.rewardType === type)?.amount ?? 0);
    const level = current.progression?.level ?? 1;
    if (hud.level) hud.level.textContent = String(level);
    byId('line-level-button')?.setAttribute('aria-label', `Level ${level} and upgrades`);
    if (hud.coins) hud.coins.textContent = formatAmount(balance('Coins'));
    if (hud.gems) hud.gems.textContent = formatAmount(balance('Gems'));
    if (hud.streak) hud.streak.textContent = String(state.streak);
    if (hud.multiplier) hud.multiplier.textContent = multiplierText(state.multiplierBp);
    const turns = current.turnWallet?.current ?? 0;
    const capacity = current.turnWallet?.capacity ?? 0;
    const cost = strikeCost(state);
    if (strikeMultiplier) {
      const list = currentBets();
      const next = list.find((value) => value > bet);
      const top = list[list.length - 1];
      const ladder = list.length <= 1 ? 'x1 only' : `x1 to x${top} (${list.length} levels)`;
      const range = list.map((value) => `x${value}`).join(' ');
      strikeMultiplier.textContent = `x${bet}`;
      strikeMultiplier.setAttribute('aria-label', `Bet multiplier x${bet}: one stone's reward is multiplied by x${bet}. Available now: ${range}. ${turnsText(cost)} per strike.`);
      strikeMultiplier.title = next
        ? `${betHint()}. One stone falls per STRIKE. Available now: ${ladder}. x${next} unlocks at ${next * (state.strikeCost ?? 1)} turns. Tap to cycle.`
        : `${betHint()}. One stone falls per STRIKE. Available now: ${ladder}. MORE multipliers unlock as turns grow. Tap to cycle.`;
      strikeMultiplier.classList.toggle('is-unaffordable', turns < cost);
    }
    if (hud.tokens) hud.tokens.textContent = String(state.tokens);
    if (hud.shields) hud.shields.textContent = `${state.shields}/${state.maxShields}`;
    if (hud.turns) hud.turns.textContent = `${turns}/${capacity}`;
    if (armedNode) armedNode.hidden = !state.armedAttack;
    const empty = turns < cost;
    if (button) {
      button.classList.toggle('is-armed', state.armedAttack);
      button.classList.toggle('is-empty', empty);
      button.disabled = busy || empty;
      button.setAttribute('aria-disabled', String(busy || empty));
    }
    renderNav();
    autoOutfit();
  }

  function cycleBet(event) {
    event?.preventDefault();
    event?.stopPropagation();
    const list = currentBets();
    const index = list.indexOf(bet);
    bet = list[(index + 1) % list.length];
    saveBet(bet);
    updateHud();
    const cost = strikeCost();
    const turns = current.turnWallet?.current ?? 0;
    const top = list[list.length - 1];
    const ladder = list.length <= 1 ? 'x1 only' : `x1 to x${top} (${list.length} levels)`;
    setStatus(turns < cost
      ? `Bet x${bet} needs ${turnsText(cost)} for one stone - not enough turns yet. Available now: ${ladder}.`
      : `Bet x${bet}: one stone, reward x${bet}, ${turnsText(cost)}. Available now: ${ladder} - grows as turns grow.`);
  }

  function applyWallet(wallet) {
    if (Array.isArray(wallet)) {
      current.wallet = wallet;
    }
  }

  function applyKnockResult(result) {
    current.revision = result.revision;
    current.line = result.line;
    current.turnWallet = result.turnWallet;
    applyWallet(result.wallet);
    updateHud();
    onBoot?.(current);
  }

  // ---------------------------------------------------------------- canvas

  function resize() {
    scene?.resize();
  }

  // ---------------------------------------------------------------- knock

  function describeKnock(knock) {
    if (knock.broke) {
      const lost = knock.reveals[knock.reveals.length - 1];
      return `BREAK on a ${lost?.typeId ?? 'tile'} - the run ended, loot is kept.`;
    }
    if (!knock.totals || knock.totals.length === 0) {
      const last = [...knock.reveals].reverse().find((r) => r.matched);
      return last ? revealStatus(last, knock) : 'The line continues.';
    }
    const names = new Set(knock.reveals.map((r) => r.typeId));
    const patterns = knock.patterns.length > 0 ? ` | ${knock.patterns.join(' | ')}` : '';
    return `${[...names].join(' + ')} - ${rewardText(knock.totals)}${patterns}`;
  }

  function revealStatus(item, knock) {
    if (item.abilityId === 'SkipSave') {
      return `${item.typeId} skipped - Skip saved the run`;
    }
    if (item.abilityId === 'GraceSave') {
      return `${item.typeId} missed - Rocco caught it! The run continues`;
    }
    if (!item.matched) {
      return `${item.typeId} does not match - BREAK`;
    }
    if (item.rewards && item.rewards.length > 0) {
      return `${item.typeId} matched - ${rewardText(item.rewards)}${knock.multiplierBpAfter ? ` - ${multiplierText(item.multiplierBp)}` : ''}`;
    }
    const message = {
      Wild: 'Wild matched - the line continues',
      Fire: 'Fire matched - the next stone is a guaranteed match',
      Chain: 'Chain matched - previous stones replay',
      Echo: 'Echo matched - extra stones join the line',
      Bomb: 'Bomb matched - forced matches!',
      Skip: 'Skip matched - the next mismatch is saved',
      Attack: 'Attack matched - a token is armed',
      Shield: 'Shield matched - +1 shield',
      Key: 'Key matched - the next mismatch is bridged',
      Mystery: 'Mystery matched - a hidden reward waits',
    }[item.typeId];
    return message ?? `${item.typeId} matched`;
  }

  async function playKnock(knock) {
    const reveals = knock.reveals ?? [];
    const step = Math.max(280, Math.min(600, 1050 / Math.sqrt(Math.max(1, reveals.length))));
    for (let i = 0; i < reveals.length; i++) {
      const item = reveals[i];
      if (scene) {
        await scene.reveal(item, step);
      } else {
        await new Promise((resolve) => setTimeout(resolve, step));
      }
      if (item.matched) {
        tone(480 + (knock.reveals.length * 35), 0.1, 'sine', 0.028);
        clack(0.03);
        if (item.rewards && item.rewards.length > 0) {
          scene?.floatText(rewardText(item.rewards), '#fff4b0');
        }
      } else {
        clack(0.055);
      }
      setStatus(revealStatus(item, knock));
    }
    scene?.finish(Boolean(knock.broke));
    if (knock.broke) {
      navigator.vibrate?.([18, 40, 30]);
      tone(90, 0.24, 'sawtooth', 0.05);
      say(knock.attackPending
        ? 'The run ended - opening your armed RAID now!'
        : 'Oof! The run ended, but the loot is safe.', 2800);
    } else if (knock.tokenChargeId) {
      scene?.celebrate('#ffb15c', 28);
      say('A token! Tap RAID on the right to attack now.', 3200);
    } else if (knock.shieldsGranted > 0) {
      scene?.celebrate('#8ef0bd', 26);
      say('A shield! That one protects the tower.', 2400);
    } else if (knock.patterns.length > 0) {
      scene?.celebrate('#ffe98a', 36);
      say('Pattern complete! Keep going.', 2200);
    }
    setStatus(describeKnock(knock));
    if (knock.patterns.length > 0) {
      flashPattern(knock.patterns);
    }
  }

  function flashPattern(patterns) {
    if (!stage) return;
    for (const pattern of patterns) {
      const node = el('div', 'line-pattern', pattern);
      node.style.position = 'absolute';
      node.style.left = '50%';
      node.style.top = '58%';
      node.style.transform = 'translate(-50%, 0)';
      node.style.fontSize = '1rem';
      node.style.fontWeight = '800';
      node.style.letterSpacing = '0.08em';
      node.style.color = '#7a3b00';
      node.style.background = 'rgba(255, 248, 225, 0.92)';
      node.style.borderRadius = '999px';
      node.style.padding = '0.2rem 0.8rem';
      node.style.boxShadow = '0 3px 0 rgba(122,60,0,0.3)';
      node.style.pointerEvents = 'none';
      node.style.transition = 'opacity 900ms ease-out, transform 900ms ease-out';
      stage.appendChild(node);
      requestAnimationFrame(() => {
        node.style.opacity = '0';
        node.style.transform = 'translate(-50%, -40px)';
      });
      setTimeout(() => node.remove(), 1000);
    }
  }

  async function strike() {
    if (busy || disposed) return;
    const state = line();
    const cost = strikeCost(state);
    if ((current.turnWallet?.current ?? 0) < cost) {
      setStatus(`Need ${cost} turns for x${bet}`);
      updateHud();
      return;
    }

    busy = true;
    updateHud();
    button?.classList.add('is-pressed');
    navigator.vibrate?.(8);
    tone(150, 0.07, 'triangle', 0.05);
    scene?.press();
    try {
      const result = await submitWithRetry(api, intents.knock(current.revision, bet));
      applyKnockResult(result);
      const knocks = result.knocks ?? [result.knock];
      for (let i = 0; i < knocks.length; i++) {
        await playKnock(knocks[i]);
        if (knocks[i].broke) break;
        if (i < knocks.length - 1) await pause(110);
      }
      if (result.attackPending) {
        stopAuto();
        openAttackPage();
      }
    } catch (error) {
      stopAuto();
      if (error?.code === 'RevisionConflict') {
        // refresh reports its own failure in the status line.
        await refresh(true).catch(() => {});
      }
      setStatus(error?.message || 'The strike was refused.');
    } finally {
      busy = false;
      button?.classList.remove('is-pressed');
      updateHud();
      if (auto && !disposed) {
        scheduleAuto();
      }
    }
  }

  function scheduleAuto() {
    clearTimeout(autoTimer);
    if (!auto) return;
    const state = line();
    autoTimer = setTimeout(() => {
      if (!auto || busy) return;
      const cost = strikeCost(state);
      if ((current.turnWallet?.current ?? 0) < cost) {
        stopAuto();
        setStatus(`AUTO stopped: need ${cost} turns for x${bet}.`);
        return;
      }
      strike();
    }, Math.max(250, state.autoKnockMs ?? 900));
  }

  function startAuto() {
    auto = true;
    button?.classList.add('is-auto');
    setStatus('AUTO on  -  tap STRIKE to stop.');
    if (!busy) {
      strike();
    }
  }

  function stopAuto(reason) {
    auto = false;
    clearTimeout(autoTimer);
    clearTimeout(holdTimer);
    button?.classList.remove('is-auto', 'is-holding');
    if (reason === 'hidden') {
      setStatus('AUTO stopped while the tab was hidden.');
    }
  }

  // ---------------------------------------------------------------- full-screen pages

  function raidSound(zone) {
    tone(zone === 'PERFECT' ? 880 : zone === 'GREAT' ? 760 : zone === 'GOOD' ? 640 : 300, 0.16, zone === 'MISS' ? 'sawtooth' : 'sine', 0.045);
  }

  const pageHost = {
    getRevision: () => current.revision,
    setRevision: (revision) => { current.revision = revision; },
    applyWallet: (wallet) => { applyWallet(wallet); },
    setCharges: (count, session) => {
      if (current.line) current.line.tokens = count;
      if (current.meta?.battle && session !== undefined) current.meta.battle.activeSession = session;
      if (current.meta?.battle && Array.isArray(current.meta.battle.charges) && count === 0) current.meta.battle.charges = [];
      updateHud();
    },
    setActiveSession: (session) => {
      if (current.meta?.battle) current.meta.battle.activeSession = session;
    },
    getActiveSession: () => current.meta?.battle?.activeSession ?? null,
    getBattle: () => current.meta?.battle ?? null,
    isArmed: () => Boolean(line().armedAttack),
    notify: () => {
      updateHud();
      onBoot?.(current);
    },
    tone,
    raidSound,
    raid: {
      preview: (session) => session.rewardPreview || [],
      verdict: (zone) => zone === 'PERFECT' ? 'FLAWLESS RAID!' : zone === 'GREAT' ? 'GREAT RAID!' : zone === 'GOOD' ? 'GOOD RAID' : 'RAID REPELLED',
      rewardText: (outcome) => `+${formatAmount(outcome.attackerReward)} Coins`,
      canRaidAgain: (result) => result.chargesLeft > 0,
      againLabel: 'Raid again',
      rivalZones: (rival) => rival.zones || [],
      markOver: (node) => node?.classList.add('is-over'),
      clearOver: (node) => node?.classList.remove('is-over'),
    },
    reducedMotion: () => window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches ?? false,
  };
  const towerPage = linePage ? createTowerPage({
    page: linePage,
    api,
    intents: {
      upgrade: intents.towerUpgrade,
      repair: intents.towerRepair,
      collect: intents.towerCollect,
    },
    host: pageHost,
  }) : null;
  const attackPage = linePage ? createAttackPage({
    page: linePage,
    api,
    intents: {
      start: intents.attackStart,
      submit: intents.attackSubmit,
    },
    host: pageHost,
  }) : null;
  const settingsPage = linePage ? createSettingsPage({
    page: linePage,
    host: {
      getSound: () => soundOn,
      setSound,
      tone,
      replayTutorial: () => showFte(0),
    },
  }) : null;

  function openTowerPage() {
    stopAuto();
    setOutfit('builder');
    say('This is our tower. Upgrade it, watch it grow and collect the tribute!', 3000);
    towerPage?.open();
  }

  function openAttackPage() {
    stopAuto();
    setOutfit('pirate');
    say('Pick a rival, pick a floor, then strike when the comet hits the ring!', 3400);
    attackPage?.open();
  }

  function openSettingsPage() {
    stopAuto();
    settingsPage?.open();
  }

  function openFeature(id) {
    stopAuto();
    features?.open(id);
  }

  // ---------------------------------------------------------------- events

  function onPointerDown(event) {
    if (!button || event.button !== undefined && event.button !== 0) return;
    if (auto) {
      stopAuto();
      holdFired = true; // the click that ends this press must not strike
      return;
    }
    holdFired = false;
    clearTimeout(holdTimer);
    button.classList.add('is-holding');
    holdTimer = setTimeout(() => {
      holdFired = true;
      startAuto();
    }, AUTO_HOLD_MS);
  }

  function onPointerUp() {
    clearTimeout(holdTimer);
    button?.classList.remove('is-holding');
  }

  function onClick() {
    if (holdFired) {
      holdFired = false;
      return;
    }
    if (auto) {
      stopAuto();
      return;
    }
    strike();
  }

  function onKeyDown(event) {
    if (fte.root && !fte.root.hidden) {
      fteKey(event);
      return;
    }
    if (linePage?.isOpen()) {
      return;
    }
    if (event.key === 'Escape') {
      if (auto) {
        stopAuto();
      }
    }
  }

  function onVisibility() {
    if (document.hidden) {
      stopAuto('hidden');
    }
  }

  button?.addEventListener('pointerdown', onPointerDown);
  button?.addEventListener('pointerup', onPointerUp);
  button?.addEventListener('pointerleave', onPointerUp);
  button?.addEventListener('click', onClick);
  strikeMultiplier?.addEventListener('click', cycleBet);
  byId('line-tower-button')?.addEventListener('click', openTowerPage);
  byId('line-attack-button')?.addEventListener('click', openAttackPage);
  byId('line-machine-button')?.addEventListener('click', () => openFeature('machine'));
  byId('line-empire-button')?.addEventListener('click', () => openFeature('empire'));
  byId('line-daily-button')?.addEventListener('click', () => openFeature('daily'));
  byId('line-season-button')?.addEventListener('click', () => openFeature('season'));
  byId('line-side-games-button')?.addEventListener('click', () => openFeature('side-games'));
  byId('line-shop-button')?.addEventListener('click', () => openFeature('economy'));
  byId('line-inbox-button')?.addEventListener('click', () => openFeature('notifications'));
  byId('line-settings-button')?.addEventListener('click', openSettingsPage);
  byId('line-level-button')?.addEventListener('click', () => {
    stopAuto();
    sheets?.open('panel-level');
  });
  helpButton?.addEventListener('click', () => showFte(0));
  fte.next?.addEventListener('click', () => {
    if (fteStep >= FTE_STEPS.length - 1) {
      hideFte(true);
    } else {
      fteStep++;
      renderFte();
    }
  });
  fte.skip?.addEventListener('click', () => hideFte(true));
  window.addEventListener('keydown', onKeyDown);
  window.addEventListener('resize', resize);
  document.addEventListener('visibilitychange', onVisibility);

  // ---------------------------------------------------------------- start

  mountRocco(roccoHost, 'explorer');
  updateHud();
  setStatus('Press STRIKE. Hold for AUTO.');
  if (line().armedAttack) {
    setStatus('ATTACK ARMED - tap RAID to strike now, or break the line to fire it automatically.');
  }
  let seenFte = false;
  try {
    seenFte = localStorage.getItem('dr2.fte') === 'done';
  } catch {
    seenFte = false;
  }
  if (!seenFte) {
    setTimeout(() => showFte(0), 650);
  } else {
    say('Tap STRIKE. I will watch the line with you.', 3200);
    if (line().attackPending || current.meta?.battle?.activeSession) {
      openAttackPage();
    }
  }
  resize();
  scene?.start();

  async function refresh(force) {
    try {
      const next = await api.bootstrap();
      current = next;
      updateHud();
      onBoot?.(current);
      if ((line().attackPending || current.meta?.battle?.activeSession) && !linePage?.isOpen()) {
        openAttackPage();
      }
      if (force) {
        setStatus('Synced with the line.');
      }
    } catch (error) {
      setStatus(`Could not load the line: ${error.message}`);
      throw error;
    }
  }

  return {
    refresh,
    dispose() {
      disposed = true;
      stopAuto();
      linePage?.close();
      scene?.dispose();
      clearTimeout(holdTimer);
      button?.removeEventListener('pointerdown', onPointerDown);
      button?.removeEventListener('pointerup', onPointerUp);
      button?.removeEventListener('pointerleave', onPointerUp);
      button?.removeEventListener('click', onClick);
      strikeMultiplier?.removeEventListener('click', cycleBet);
      window.removeEventListener('keydown', onKeyDown);
      window.removeEventListener('resize', resize);
      document.removeEventListener('visibilitychange', onVisibility);
    },
  };
}
