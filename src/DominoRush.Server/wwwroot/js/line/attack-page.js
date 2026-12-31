// Full-screen Raid page: pick a real rival, pick a tower zone, then strike when the comet crosses the golden ring.
// The server judges the elapsed tap; this module only sends the tap time and presents the committed result.
import { submitWithRetry } from '../api.js';
import { lineEl as el } from './line-page.js';
import { createRaidScene } from './attack-scene.js';
import { errorState, emptyState, icon, loadingState } from '../ui/art.js';

const ZONES = [
  { id: 'Base', title: 'Base', note: 'Sturdy foundations - steady loot' },
  { id: 'Gallery', title: 'Gallery', note: 'The treasure hall - balanced risk' },
  { id: 'Crown', title: 'Crown', note: 'The richest, best defended zone' },
];
const ZONE_TEXT = { PERFECT: 'PERFECT!', GREAT: 'GREAT!', GOOD: 'GOOD', MISS: 'MISS' };
const MIN_WAIT_MS = 125;

const clamp = (v, min, max) => Math.max(min, Math.min(max, v));

function formatNumber(value) {
  return Number(value || 0).toLocaleString('en-US');
}

function multiplierText(bp) {
  return `x${(bp / 10000).toFixed(bp % 10000 === 0 ? 0 : 2)}`;
}

function shieldPips(count, max = Math.max(count, 3)) {
  const box = el('span', 'raid-shield-pips');
  for (let i = 0; i < max; i++) {
    box.append(icon('shield', i < count ? 'dr-icon raid-shield-icon is-on' : 'dr-icon raid-shield-icon'));
  }
  return box;
}

export function createAttackPage({ page, api, intents, host }) {
  let scene = null;
  let shell = null;
  let rivalsData = null;
  let currentRival = null;
  let currentZone = null;
  let timing = null;
  let timingTimeout = 0;
  let overRaf = 0;
  let overNode = null;
  let overZone = null;
  let busy = false;
  let generation = 0;

  function stopOverTracker() {
    cancelAnimationFrame(overRaf);
    overRaf = 0;
    host.raid?.clearOver?.(overNode);
    overNode = null;
    overZone = null;
  }

  function startOverTracker(session, timingRef) {
    stopOverTracker();
    const nodes = new Map([...shell.panel.querySelectorAll('.raid-payout')].map((node) => [node.dataset.zone, node]));
    if (nodes.size === 0) return;
    const barMs = Math.max(1, timingRef.barMs);
    const targetFraction = clamp((session.stokeTargetMs || 0) / barMs, 0, 1);
    const perfect = session.stokePerfectPercent ?? 8;
    const great = session.stokeGreatPercent ?? 17;
    const good = session.stokeGoodPercent ?? 25;
    const perfectHalf = perfect / 200;
    const greatHalf = (perfect + great) / 200;
    const goodHalf = (perfect + great + good) / 200;
    const tick = () => {
      if (!timing || timing !== timingRef || timing.released || !page.isOpen()) return;
      const fraction = clamp((performance.now() - timing.startedAt) / barMs, 0, 1);
      const distance = Math.abs(fraction - targetFraction);
      const zone = distance <= perfectHalf ? 'PERFECT' : distance <= greatHalf ? 'GREAT' : distance <= goodHalf ? 'GOOD' : 'MISS';
      if (zone !== overZone) {
        host.raid?.clearOver?.(overNode);
        overZone = zone;
        overNode = nodes.get(zone) || null;
        host.raid?.markOver?.(overNode);
      }
      overRaf = requestAnimationFrame(tick);
    };
    overRaf = requestAnimationFrame(tick);
  }

  function cleanup() {
    generation += 1;
    stopOverTracker();
    clearTimeout(timingTimeout);
    timing = null;
    scene?.dispose();
    scene = null;
    shell = null;
    rivalsData = null;
    currentRival = null;
    currentZone = null;
    busy = false;
  }

  function buildShell() {
    const root = el('div', 'raid-page');
    const stage = el('div', 'raid-stage');
    const canvas = el('canvas', 'raid-canvas');
    canvas.setAttribute('role', 'img');
    canvas.setAttribute('aria-label', 'Rival tower raid');
    const overlay = el('div', 'raid-stage-hud');
    stage.append(canvas, overlay);
    const panel = el('div', 'raid-panel');
    root.append(stage, panel);
    page.getBody().replaceChildren(root);
    scene = createRaidScene(canvas);
    scene.start();
    canvas.addEventListener('pointerdown', () => {
      if (timing && !timing.released) releaseTiming();
    });
    shell = { root, stage, canvas, overlay, panel };
  }

  function setOverlay(...nodes) {
    if (!shell) return;
    shell.overlay.replaceChildren(...nodes.filter(Boolean));
  }

  function renderLobbyHud() {
    const battle = host.getBattle?.() || {};
    setOverlay(
      el('span', 'raid-hud-pill', `Rating ${formatNumber(rivalsData?.rating ?? battle.rating ?? 0)}`),
      el('span', 'raid-hud-pill raid-hud-token', `Raid tokens ${rivalsData?.charges ?? battle.charges?.length ?? 0}`),
      el('span', 'raid-hud-pill raid-hud-shield', `Shields ${rivalsData?.shields ?? battle.shields ?? 0}`),
    );
  }

  function renderTargetHud(session, zone) {
    const shields = session.targetShields ?? 0;
    const practice = session.target?.kind === 'Rival';
    setOverlay(
      el('div', 'raid-target-banner', [
        el('span', 'raid-target-kicker', practice ? 'Practice rival' : 'Rival tower'),
        el('strong', 'raid-target-name', session.target?.displayName ?? 'Rival'),
        el('span', 'raid-target-meta', `Level ${session.target?.level ?? '?'} - ${zone || session.zoneId || 'tower'}`),
      ]),
      el('div', 'raid-target-tags', [
        el('span', 'raid-hud-pill', `x${session.multiplier} attack`),
        el('span', 'raid-hud-pill raid-hud-shield', `${shields} shield${shields === 1 ? '' : 's'}`),
      ]),
    );
  }

  function sceneTimingInput(session, startedAt) {
    return {
      barMs: Math.max(1, session.stokeBarMs ?? 2000),
      targetMs: session.stokeTargetMs ?? 0,
      perfectPercent: session.stokePerfectPercent ?? 8,
      greatPercent: session.stokeGreatPercent ?? 17,
      goodPercent: session.stokeGoodPercent ?? 25,
      startedAt,
    };
  }

  async function open() {
    cleanup();
    const token = generation;
    const activeSession = host.getActiveSession?.();
    page.open({ heading: 'Raid', className: 'raid-screen', onClose: cleanup });
    buildShell();
    if (activeSession && activeSession.sessionId) {
      const startedAt = performance.now() - Math.max(0, Date.now() - Date.parse(activeSession.createdAt));
      currentZone = activeSession.zoneId ?? 'Base';
      currentRival = {
        displayName: activeSession.target?.displayName ?? 'Rival',
        level: activeSession.target?.level ?? 1,
        rating: 0,
        shields: activeSession.targetShields ?? 0,
      };
      scene.setRival(currentRival);
      scene.setZone(currentZone);
      if (activeSession.expired || performance.now() - startedAt >= (activeSession.stokeBarMs ?? 2000)) {
        shell.panel.replaceChildren(el('p', 'raid-impact-wait', 'Resolving the expired raid...'));
        await submitSession(activeSession, activeSession.stokeBarMs ?? 2000, null);
        return;
      }
      beginTiming(activeSession, activeSession.target?.displayName ?? 'Rival', currentZone, startedAt);
      return;
    }
    await loadRivals(token);
  }

  async function loadRivals(token = generation) {
    currentRival = null;
    currentZone = null;
    timing = null;
    clearTimeout(timingTimeout);
    stopOverTracker();
    scene?.setLobby();
    setOverlay(el('span', 'raid-hud-pill', 'Loading rivals...'));
    shell.panel.replaceChildren(loadingState('Looking for rivals of your rating...', 'empty-compass'));
    try {
      const data = await api.read('/api/v1/attack/rivals');
      if (token !== generation || !page.isOpen()) return;
      rivalsData = data;
      renderLobbyHud();
      renderLobby();
    } catch (error) {
      if (token !== generation || !page.isOpen()) return;
      renderError(`Could not load rivals: ${error.message}`, () => loadRivals(generation));
    }
  }

  function renderLobby() {
    const data = rivalsData;
    const panel = shell.panel;
    panel.replaceChildren();
    const onlyPractice = (data?.rivals || []).length > 0 && (data.rivals || []).every((r) => r.kind === 'Rival');
    const head = el('div', 'raid-panel-head');
    head.append(el('h3', 'raid-panel-title', 'Choose a rival tower'));
    head.append(el('p', 'raid-panel-note', onlyPractice
      ? 'No real player is online right now, so practice rivals are ready. 1) Pick a rival  2) Pick a floor  3) Tap STRIKE when the comet hits the gold ring.'
      : '1) Pick a rival  2) Pick a floor  3) Tap STRIKE when the comet hits the gold ring. ATTACK stones earn raid tokens; a well-timed PERFECT pays x2.'));
    panel.append(head);
    const charges = data?.charges ?? 0;
    if (charges <= 0 && (data?.rivals || []).length > 0) {
      panel.append(el('p', 'raid-lobby-notice', 'No Raid token yet: reveal 10 stones in one knock or build a 5-stone line to earn one. An ATTACK tile arms the raid and fires when the run breaks.'));
    }

    if (!data || (data.rivals || []).length === 0) {
      const note = el('div', 'raid-empty');
      note.append(emptyState({
        art: 'empty-compass',
        title: 'No rival right now',
        text: (data?.charges ?? 0) > 0 || host.isArmed?.()
          ? 'No rival is available right now. Your attack token stays safe - try again in a few minutes.'
          : 'No raid token yet. Reveal 10 stones in one knock or build a 5-stone line on the line screen to earn a token.',
      }));
      const back = el('button', 'line-action', 'Back to the line');
      back.type = 'button';
      back.addEventListener('click', () => page.close());
      note.append(back);
      panel.append(note);
      return;
    }

    const list = el('div', 'raid-rival-list');
    for (const rival of data.rivals) {
      const card = el('button', `raid-rival-card${rival.revenge ? ' is-revenge' : ''}${charges <= 0 ? ' is-locked' : ''}`);
      card.type = 'button';
      card.disabled = charges <= 0;
      const avatar = el('span', 'raid-rival-avatar');
      avatar.append(icon('tower'));
      const main = el('span', 'raid-rival-main');
      const nameRow = el('span', 'raid-rival-name-row');
      nameRow.append(el('strong', 'raid-rival-name', rival.displayName));
      if (rival.revenge) nameRow.append(el('span', 'raid-revenge-tag', 'REVENGE'));
      if (rival.kind === 'Rival') nameRow.append(el('span', 'raid-practice-tag', 'PRACTICE'));
      main.append(nameRow);
      main.append(el('span', 'raid-rival-meta', `Level ${rival.level} - Rating ${formatNumber(rival.rating)}`));
      const shieldLine = el('span', 'raid-rival-shield-line');
      shieldLine.append(shieldPips(rival.shields), el('span', null, `${rival.shields} shield${rival.shields === 1 ? '' : 's'}`));
      main.append(shieldLine);
      const go = el('span', 'raid-rival-go');
      go.append(el('span', null, rival.revenge ? 'Revenge' : 'Raid'));
      card.append(avatar, main, go);
      card.addEventListener('click', () => chooseRival(rival));
      list.append(card);
    }
    panel.append(list);
  }

  function chooseRival(rival) {
    if (busy) return;
    currentRival = rival;
    currentZone = null;
    scene?.setRival(rival);
    renderZones();
  }

  function renderZones() {
    const panel = shell.panel;
    panel.replaceChildren();
    const head = el('div', 'raid-panel-head');
    const back = el('button', 'raid-back-link');
    back.type = 'button';
    back.textContent = '< Rivals';
    back.addEventListener('click', () => {
      currentRival = null;
      currentZone = null;
      scene?.setLobby();
      renderLobbyHud();
      renderLobby();
    });
    head.append(back, el('h3', 'raid-panel-title', `${currentRival.displayName}'s tower`));
    head.append(el('p', 'raid-panel-note', currentRival.kind === 'Rival'
      ? 'Practice raid: pick a floor to loot. Higher floors hold more tribute.'
      : 'Pick the zone to raid. Each zone pays different tribute and defends differently.'));
    panel.append(head);

    const zones = el('div', 'raid-zone-list');
    const serverZones = host.raid?.rivalZones?.(currentRival) || [];
    const available = serverZones.length > 0
      ? serverZones.map((zone) => ({
        id: zone.id,
        title: zone.displayName || zone.id,
        note: `${formatNumber(zone.tribute)} tribute - cap ${formatNumber(zone.tributeCap)} - Lv ${zone.level}`,
        glyph: zone.id === 'Crown' ? 'star' : zone.id === 'Gallery' ? 'gem' : 'tower',
      }))
      : ZONES.map((zone) => ({ ...zone, glyph: zone.id === 'Crown' ? 'star' : zone.id === 'Gallery' ? 'gem' : 'tower' }));
    for (const zone of available) {
      const card = el('button', `raid-zone-card zone-${zone.id.toLowerCase()}`);
      card.type = 'button';
      const badge = el('span', 'raid-zone-badge');
      badge.append(icon(zone.glyph));
      const info = el('span', 'raid-zone-info');
      info.append(el('strong', 'raid-zone-name', zone.title), el('span', 'raid-zone-note', zone.note));
      const go = el('span', 'raid-zone-go', 'Strike');
      card.append(badge, info, go);
      card.addEventListener('click', () => startAttack(currentRival, zone.id));
      zones.append(card);
    }
    panel.append(zones);
  }

  async function startAttack(rival, zoneId, intent = intents.start(host.getRevision(), rival.targetId, zoneId, rival.revengeOf ?? undefined)) {
    if (busy) return;
    busy = true;
    currentZone = zoneId;
    scene?.setZone(zoneId);
    for (const button of shell.panel.querySelectorAll('button')) button.disabled = true;
    shell.panel.append(el('p', 'raid-wait', 'Arming the raid...'));
    try {
      const result = await submitWithRetry(api, intent);
      host.setRevision(result.revision);
      host.setCharges?.(result.chargesLeft, result.session);
      host.setActiveSession?.(result.session);
      host.notify();
      busy = false;
      beginTiming(result.session, rival.displayName, zoneId, performance.now());
    } catch (error) {
      busy = false;
      // Without an answer the raid may already have started, so the retry resends the same intent.
      renderError(error.message || 'The raid could not start.', () => (error?.retryable ? startAttack(rival, zoneId, intent) : loadRivals(generation)));
    }
  }

  function beginTiming(session, rivalName, zoneId, startedAt) {
    clearTimeout(timingTimeout);
    timing = {
      session,
      rivalName,
      zoneId,
      startedAt,
      released: false,
      barMs: Math.max(1, session.stokeBarMs ?? 2000),
    };
    scene?.setRival(currentRival || { displayName: rivalName, shields: session.targetShields ?? 0 });
    scene?.setZone(zoneId);
    scene?.startTiming(sceneTimingInput(session, startedAt));
    renderTargetHud(session, zoneId);
    renderTiming(session);
    scheduleTimeout();
    startOverTracker(session, timing);
  }

  function renderTiming(session) {
    const panel = shell.panel;
    panel.replaceChildren();
    const wrap = el('div', 'raid-timing');
    wrap.append(el('p', 'raid-timing-lead', 'Tap when the comet crosses the golden ring!'));
    const payouts = el('div', 'raid-payouts');
    const preview = host.raid?.preview?.(session) || [];
    if (preview.length > 0) {
      for (const row of preview) {
        const zone = String(row.zone || 'MISS').toUpperCase();
        const chip = el('span', `raid-payout raid-payout-${zone.toLowerCase()}${zone === 'MISS' ? ' is-miss' : ''}`);
        chip.dataset.zone = zone;
        chip.append(el('strong', null, zone), el('span', null, `+${formatNumber(row.reward)}`));
        payouts.append(chip);
      }
    } else {
      for (const [zone, label] of [['PERFECT', 'x2'], ['GREAT', 'x1.5'], ['GOOD', 'x1.2'], ['MISS', 'x1']]) {
        const chip = el('span', `raid-payout raid-payout-${zone.toLowerCase()}${zone === 'MISS' ? ' is-miss' : ''}`);
        chip.dataset.zone = zone;
        chip.append(el('strong', null, zone), el('span', null, label));
        payouts.append(chip);
      }
    }
    wrap.append(payouts);
    const status = el('p', 'raid-timing-status');
    status.setAttribute('role', 'status');
    status.setAttribute('aria-live', 'polite');
    status.textContent = 'The glowing chip shows what your timing is worth right now. Strike on the gold ring.';
    const strike = el('button', 'raid-strike-button');
    strike.type = 'button';
    strike.append(el('span', 'raid-strike-label', 'STRIKE!'), el('span', 'raid-strike-hint', 'Tap the scene or press Space'));
    strike.addEventListener('click', (event) => {
      event.stopPropagation();
      releaseTiming();
    });
    wrap.append(status, strike);
    panel.append(wrap);
    shell.strikeButton = strike;
    shell.statusNode = status;
  }

  function scheduleTimeout() {
    clearTimeout(timingTimeout);
    if (!timing) return;
    const elapsed = performance.now() - timing.startedAt;
    const remaining = Math.max(0, timing.barMs - elapsed);
    timingTimeout = setTimeout(() => {
      if (!timing || timing.released) return;
      releaseTiming(timing.barMs);
    }, remaining + 60);
  }

  function releaseTiming(forcedMs) {
    if (!timing || timing.released || busy) return;
    const elapsed = forcedMs ?? Math.round(performance.now() - timing.startedAt);
    if (forcedMs === undefined && elapsed < MIN_WAIT_MS) {
      if (shell?.statusNode) shell.statusNode.textContent = 'Too soon - wait for the comet to reach the ring!';
      return;
    }
    const tapMs = clamp(elapsed, 0, timing.barMs);
    timing.released = true;
    stopOverTracker();
    clearTimeout(timingTimeout);
    scene?.freezeTiming(tapMs);
    if (shell?.strikeButton) {
      shell.strikeButton.disabled = true;
      shell.strikeButton.classList.add('is-struck');
    }
    if (shell?.statusNode) shell.statusNode.textContent = 'Striking...';
    host.raidSound?.('TAP');
    navigator.vibrate?.(10);
    submitSession(timing.session, tapMs, timing);
  }

  async function submitSession(session, tapMs, timingRef, intent = intents.submit(host.getRevision(), session.sessionId, tapMs)) {
    const myTiming = timingRef;
    const token = generation;
    if (!shell) return;
    busy = true;
    try {
      const response = await submitWithRetry(api, intent);
      if (token !== generation || !page.isOpen()) return;
      host.setRevision(response.revision);
      host.applyWallet(response.wallet);
      host.setCharges?.(response.chargesLeft, null);
      host.setActiveSession?.(null);
      host.notify();
      timing = null;
      busy = false;
      await showImpactAndResult(response, session);
    } catch (error) {
      if (token !== generation || !page.isOpen()) return;
      if (error?.code === 'InvalidTiming' && myTiming && timing === myTiming) {
        myTiming.released = false;
        busy = false;
        if (shell.strikeButton) {
          shell.strikeButton.disabled = false;
          shell.strikeButton.classList.remove('is-struck');
        }
        if (shell.statusNode) shell.statusNode.textContent = `${error.message} Strike again when the comet hits the ring!`;
        scene?.startTiming(sceneTimingInput(session, myTiming.startedAt));
        scheduleTimeout();
        startOverTracker(session, myTiming);
        return;
      }
      timing = null;
      busy = false;
      if (error?.retryable) {
        // Without an answer the strike may already count, so the session stays and the retry resends the same intent.
        renderError(error.message, () => submitSession(session, tapMs, null, intent));
        return;
      }
      host.setActiveSession?.(null);
      renderError(error.message || 'The attack was refused.', () => loadRivals(generation));
    }
  }

  async function showImpactAndResult(response, session) {
    stopOverTracker();
    renderTargetHud(session, currentZone || session.zoneId);
    shell.panel.replaceChildren(el('p', 'raid-impact-wait', 'Landing your strike...'));
    const zone = response.result?.timingZone || 'MISS';
    if (host.raidSound) {
      host.raidSound(zone);
    } else {
      host.tone?.(zone === 'PERFECT' ? 880 : zone === 'GREAT' ? 760 : zone === 'GOOD' ? 640 : 300, 0.16, zone === 'MISS' ? 'sawtooth' : 'sine', 0.045);
    }
    try {
      await scene?.playImpact(response.result);
    } catch {
      // Presentation only: the committed result still shows.
    }
    if (!page.isOpen() || !shell) return;
    renderResult(response);
  }

  function renderResult(response) {
    const result = response.result;
    const zone = result.timingZone || 'MISS';
    const targetName = response.target?.kind === 'Rival'
      ? `${response.target.displayName} (practice rival)`
      : (response.target?.displayName ?? 'Rival');
    const strikeReward = Math.max(0, (result.attackerReward || 0) - (result.towerLoot || 0));
    const steps = [
      `${formatNumber(result.baseReward)} base`,
      `x${result.attackMultiplier} attack`,
      result.shieldSnapshot > 0 ? `${multiplierText(result.shieldFactorBasisPoints)} for ${result.shieldSnapshot} shield${result.shieldSnapshot === 1 ? '' : 's'}` : null,
      `${multiplierText(result.timingBonusBasisPoints)} ${zone}`,
    ].filter(Boolean);
    if (result.towerLoot > 0) steps.push(`+${formatNumber(result.towerLoot)} loot`);

    const panel = shell.panel;
    panel.replaceChildren();
    const box = el('div', 'raid-result');
    const verdict = host.raid?.verdict?.(zone) || ZONE_TEXT[zone] || zone;
    box.append(el('div', `raid-verdict raid-zone-banner zone-${zone.toLowerCase()}${host.reducedMotion?.() ? '' : ' pop'}`, verdict));
    box.append(el('div', 'raid-reward', host.raid?.rewardText?.(result) || `+${formatNumber(result.attackerReward)} Coins`));
    box.append(el('div', 'raid-breakdown', `${steps.join('  -  ')}  =  ${formatNumber(strikeReward)}`));
    const impact = el('div', 'raid-impact');
    const lost = [];
    if ((result.defenderLoss || 0) > 0) lost.push(`${formatNumber(result.defenderLoss)} Coins`);
    if ((result.shieldsConsumed || 0) > 0) lost.push(`${result.shieldsConsumed} shield${result.shieldsConsumed === 1 ? '' : 's'}`);
    impact.append(el('span', null, lost.length > 0
      ? `${targetName} lost ${lost.join(' and ')}.`
      : `${targetName} was raided.`));
    if (result.towerDamage || result.towerLoot) {
      impact.append(el('span', null, `Tower damage ${formatNumber(result.towerDamage)} - tribute looted ${formatNumber(result.towerLoot)}`));
    }
    if (result.ratingDelta) {
      impact.append(el('span', null, `Rating ${result.ratingDelta > 0 ? '+' : ''}${result.ratingDelta}`));
    }
    if (result.timedOut) {
      impact.append(el('span', null, 'The time ran out, so the attack counted as MISS.'));
    }
    box.append(impact);

    const actions = el('div', 'raid-result-actions');
    const canRaidAgain = host.raid?.canRaidAgain?.(response) ?? ((response.chargesLeft ?? 0) > 0);
    if (canRaidAgain) {
      const again = el('button', 'primary small', host.raid?.againLabel || 'Raid again');
      again.type = 'button';
      again.addEventListener('click', () => loadRivals(generation));
      actions.append(again);
    }
    const done = el('button', 'line-action', 'Back to the line');
    done.type = 'button';
    done.addEventListener('click', () => page.close());
    actions.append(done);
    box.append(actions);
    panel.append(box);
    shell.canvas.setAttribute('aria-label', `${ZONE_TEXT[zone] || zone}: ${formatNumber(result.attackerReward)} Coins earned against ${targetName}.`);
  }

  function renderError(message, retry) {
    if (!shell) return;
    const box = errorState(message, { onRetry: retry, title: 'Raid interrupted' });
    box.classList.add('line-page-error');
    shell.panel.replaceChildren(box);
  }

  function onKey(event) {
    if (!page.isOpen() || !timing || timing.released) return;
    if (event.key !== ' ' && event.key !== 'Enter') return;
    if (document.activeElement === shell?.strikeButton) return;
    event.preventDefault();
    releaseTiming();
  }
  window.addEventListener('keydown', onKey);

  return { open };
}
