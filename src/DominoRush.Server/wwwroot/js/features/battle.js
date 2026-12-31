// Battle screen (continuation spec 2-4): attack charges, shields, the PERFECT timing game, the result and the attack log.
// The browser only sends intents and the elapsed time of the tap; the server judges the zone and pays the reward.
import { el, formatNumber } from './registry.js';
import { emptyState } from '../ui/art.js';

const BAR = 10000;
const ZONE_COLORS = { PERFECT: '#ffd23f', GREAT: '#5ad16a', GOOD: '#5bb8ff', MISS: '#e85d5d' };
const ZONE_TEXT = { PERFECT: 'PERFECT!', GREAT: 'GREAT!', GOOD: 'GOOD', MISS: 'MISS' };
const reducedMotion = () => window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

/** The server's marker formula (BattleMath.MarkerAt), integer for integer: the bar position 0-10000 at elapsedMs. */
export function markerAt(pattern, elapsedMs) {
  const travel = Math.floor((Math.max(0, Math.floor(elapsedMs)) * BAR) / pattern.periodMs);
  const position = pattern.phaseBasisPoints + pattern.direction * travel;
  const cycle = 2 * BAR;
  const x = ((position % cycle) + cycle) % cycle;
  return x > BAR ? cycle - x : x;
}

/** The narrowest configured zone containing the marker, or MISS (BattleMath.ZoneOf). */
export function zoneOf(marker, zones) {
  const distance = Math.abs(marker - BAR / 2);
  const sorted = [...zones].sort((a, b) => a.halfWidthBasisPoints - b.halfWidthBasisPoints);
  const hit = sorted.find((z) => distance <= z.halfWidthBasisPoints);
  return hit ? hit.id : 'MISS';
}

const multiplierText = (basisPoints) => `x${(basisPoints / 10000).toFixed(basisPoints % 10000 === 0 ? 0 : 2)}`;

// One running timing game at a time; it is stopped when the screen closes or the session ends.
let game = null;

function stopGame() {
  if (game) {
    cancelAnimationFrame(game.frame);
    clearTimeout(game.timeout);
    window.removeEventListener('keydown', game.onKey);
    game = null;
  }
}

function drawBar(canvas, zones, marker, flash) {
  const ctx = canvas.getContext('2d');
  const ratio = window.devicePixelRatio || 1;
  const width = canvas.clientWidth || 600;
  const height = canvas.clientHeight || 72;
  if (canvas.width !== Math.round(width * ratio) || canvas.height !== Math.round(height * ratio)) {
    canvas.width = Math.round(width * ratio);
    canvas.height = Math.round(height * ratio);
  }
  ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
  ctx.clearRect(0, 0, width, height);
  const pad = 10;
  const top = 18;
  const barH = height - top - 12;
  const w = width - pad * 2;
  const x = (bp) => pad + (bp / BAR) * w;
  const track = () => {
    ctx.beginPath();
    ctx.roundRect(pad, top, w, barH, barH / 2);
  };

  const base = ctx.createLinearGradient(0, top, 0, top + barH);
  base.addColorStop(0, '#6b3030');
  base.addColorStop(1, '#3a1717');
  ctx.fillStyle = base;
  track();
  ctx.fill();

  // Widest zone first, so the narrow PERFECT band is drawn on top.
  ctx.save();
  track();
  ctx.clip();
  for (const zone of [...zones].sort((a, b) => b.halfWidthBasisPoints - a.halfWidthBasisPoints)) {
    const left = x(BAR / 2 - zone.halfWidthBasisPoints);
    const right = x(BAR / 2 + zone.halfWidthBasisPoints);
    const color = ZONE_COLORS[zone.id] || '#bbbbbb';
    const g = ctx.createLinearGradient(0, top, 0, top + barH);
    g.addColorStop(0, '#ffffff');
    g.addColorStop(0.3, color);
    g.addColorStop(1, color);
    ctx.fillStyle = g;
    ctx.fillRect(left, top, right - left, barH);
  }
  ctx.fillStyle = 'rgba(255,255,255,0.25)';
  ctx.fillRect(pad, top + 2, w, barH * 0.28);
  ctx.restore();

  ctx.lineWidth = 3;
  ctx.strokeStyle = '#2b1a0f';
  track();
  ctx.stroke();

  if (marker !== null) {
    const mx = x(marker);
    ctx.fillStyle = flash ? '#ffffff' : '#fff7d6';
    ctx.shadowColor = flash ? '#ffffff' : 'rgba(0,0,0,0.5)';
    ctx.shadowBlur = flash ? 18 : 4;
    ctx.beginPath();
    ctx.moveTo(mx - 9, 2);
    ctx.lineTo(mx + 9, 2);
    ctx.lineTo(mx, top + 4);
    ctx.closePath();
    ctx.fill();
    ctx.fillRect(mx - 2, top, 4, barH);
    ctx.shadowBlur = 0;
  }
}

function startGame(container, session, timing, host) {
  stopGame();
  const canvas = container.querySelector('.timing-canvas');
  const tapButton = container.querySelector('.tap-button');
  const status = container.querySelector('.timing-status');
  // A session reopened after a reload continues where the server's clock is (the server never accepts a later tap).
  const already = Math.max(0, Date.now() - Date.parse(session.createdAt));
  const started = performance.now() - already;
  const duration = session.pattern.durationMs;
  const current = {
    sessionId: session.sessionId,
    frame: 0,
    timeout: 0,
    tapped: false,
    onKey: (event) => {
      if ((event.key === ' ' || event.key === 'Enter') && !event.repeat && document.activeElement !== tapButton) {
        event.preventDefault();
        tap();
      }
    },
  };
  game = current;

  async function submit(tapMs) {
    if (current.tapped) {
      return;
    }
    current.tapped = true;
    tapButton.disabled = true;
    cancelAnimationFrame(current.frame);
    clearTimeout(current.timeout);
    window.removeEventListener('keydown', current.onKey);
    drawBar(canvas, timing.zones, tapMs === null ? null : markerAt(session.pattern, tapMs), true);
    status.textContent = 'The server is judging your tap…';
    try {
      const payload = tapMs === null ? { sessionId: session.sessionId } : { sessionId: session.sessionId, tapMs };
      const response = await host.intent('/api/v1/attack/submit', payload);
      status.textContent = '';
      showResult(container, response.result, response.target);
    } catch (error) {
      status.textContent = error.message;
      host.toast(error.message, 'error');
    } finally {
      if (game === current) {
        game = null;
      }
    }
  }

  function tap() {
    submit(Math.round(performance.now() - started));
  }

  tapButton.disabled = false;
  tapButton.onclick = tap;
  window.addEventListener('keydown', current.onKey);
  status.textContent = 'Tap (or press Space) when the marker is in the golden PERFECT zone!';

  if (already >= duration) {
    submit(null);
    return;
  }

  // Nobody tapped before the marker stopped: the attack resolves as MISS (x1).
  current.timeout = setTimeout(() => submit(null), duration - already + 50);
  const frame = () => {
    if (game !== current || current.tapped) {
      return;
    }
    drawBar(canvas, timing.zones, markerAt(session.pattern, performance.now() - started), false);
    current.frame = requestAnimationFrame(frame);
  };
  current.frame = requestAnimationFrame(frame);
}

function showResult(container, result, target) {
  const panel = container.querySelector('.battle-result');
  const zone = result.timingZone;
  const steps = [
    `${formatNumber(result.baseReward)} base`,
    `x${result.attackMultiplier} attack`,
    result.shieldSnapshot > 0 ? `${multiplierText(result.shieldFactorBasisPoints)} for ${result.shieldSnapshot} shield${result.shieldSnapshot === 1 ? '' : 's'}` : null,
    `${multiplierText(result.timingBonusBasisPoints)} ${zone}`,
  ].filter(Boolean);
  const who = target.kind === 'Rival' ? `${target.displayName} (practice rival)` : target.displayName;
  panel.replaceChildren(
    el('div', { class: `battle-zone zone-${zone.toLowerCase()}${reducedMotion() ? '' : ' pop'}`, text: ZONE_TEXT[zone] || zone }),
    el('div', { class: 'battle-reward', text: `+${formatNumber(result.attackerReward)} Coins` }),
    el('div', { class: 'battle-breakdown', text: `${steps.join('  ·  ')}  =  ${formatNumber(result.attackerReward)}` }),
    el('div', { class: 'battle-impact', text: `${who} lost ${formatNumber(result.defenderLoss)} Coins${result.shieldsConsumed ? ' and a shield' : ''}.` }),
    result.timedOut ? el('div', { class: 'feature-note', text: 'The time ran out, so the attack counted as MISS.' }) : null,
  );
  panel.hidden = false;
  if (!reducedMotion()) {
    const burst = el('div', { class: `coin-burst zone-${zone.toLowerCase()}`, 'aria-hidden': 'true' });
    const count = zone === 'PERFECT' ? 18 : 10;
    for (let i = 0; i < count; i++) {
      const coin = el('span', { class: 'burst-coin' });
      coin.style.setProperty('--angle', `${(360 / count) * i}deg`);
      coin.style.setProperty('--delay', `${(i % 6) * 30}ms`);
      burst.append(coin);
    }
    panel.append(burst);
    setTimeout(() => burst.remove(), 1400);
  }
}

function pips(count, max, cls) {
  const box = el('span', { class: `pips ${cls}`, role: 'img', 'aria-label': `${count} of ${max}` });
  for (let i = 0; i < max; i++) {
    box.append(el('span', { class: i < count ? 'pip full' : 'pip' }));
  }
  return box;
}

export default {
  id: 'battle',
  title: 'Battle',
  available: (boot) => Boolean(boot.meta && boot.meta.battle),
  badge: (boot) => {
    const battle = boot.meta.battle;
    return battle.activeSession ? '!' : battle.charges.length || null;
  },

  mount(container, host) {
    const attackButton = el('button', { type: 'button', class: 'primary big attack-button', text: 'Attack!' });
    attackButton.addEventListener('click', async () => {
      attackButton.disabled = true;
      container.querySelector('.battle-result').hidden = true;
      try {
        await host.intent('/api/v1/attack/start');
      } catch (error) {
        host.toast(error.message, 'error');
      }
    });
    container.append(
      el('div', { class: 'battle-stats card-paper' }, [
        el('div', { class: 'battle-stat' }, [el('span', { class: 'stat-label', text: 'Attacks' }), el('span', { class: 'battle-charges' })]),
        el('div', { class: 'battle-stat' }, [el('span', { class: 'stat-label', text: 'Shields' }), el('span', { class: 'battle-shields' })]),
      ]),
      el('p', { class: 'feature-note battle-help', text: 'TOPPLE sequences with red ATTACK stones to earn attacks (adjacent ones multiply more). Blue SHIELD stones protect you.' }),
      el('div', { class: 'battle-arena card-paper' }, [
        el('div', { class: 'battle-target' }),
        el('canvas', { class: 'timing-canvas', 'aria-label': 'Timing bar' }),
        el('p', { class: 'timing-status', role: 'status' }),
        el('div', { class: 'battle-actions' }, [
          attackButton,
          el('button', { type: 'button', class: 'primary big tap-button', text: 'TAP!', disabled: true }),
        ]),
      ]),
      el('div', { class: 'battle-result card-paper', hidden: true }),
      el('h3', { class: 'feature-subtitle', text: 'Attack log' }),
      el('ol', { class: 'battle-log' }),
    );
  },

  update(container, boot, host) {
    const battle = boot.meta.battle;
    container.querySelector('.battle-charges').replaceChildren(
      pips(battle.charges.length, battle.maxCharges, 'charge-pips'),
      el('span', { class: 'charge-mults', text: battle.charges.map((c) => `x${c.multiplier}`).join(' ') }),
    );
    container.querySelector('.battle-shields').replaceChildren(pips(battle.shields, battle.maxShields, 'shield-pips'));

    const session = battle.activeSession;
    const attackButton = container.querySelector('.attack-button');
    const targetBox = container.querySelector('.battle-target');
    attackButton.hidden = Boolean(session);
    attackButton.disabled = battle.charges.length === 0;
    container.querySelector('.tap-button').hidden = !session;
    if (session) {
      targetBox.replaceChildren(
        el('strong', { class: 'target-name', text: session.target.displayName }),
        el('span', { class: 'target-kind', text: session.target.kind === 'Rival' ? 'Practice rival' : `Level ${session.target.level}` }),
        el('span', { class: 'target-shields' }, [pips(session.targetShields, Math.max(session.targetShields, 3), 'shield-pips small'), ` x${session.multiplier} attack`]),
      );
      if (!game || game.sessionId !== session.sessionId) {
        startGame(container, session, battle.timing, host);
      }
    } else {
      if (game && !game.tapped) {
        stopGame();
      }
      targetBox.replaceChildren(el('span', { class: 'feature-note', text: battle.charges.length > 0 ? 'Ready: press Attack! to find a target.' : 'No attack ready yet.' }));
      drawBar(container.querySelector('.timing-canvas'), battle.timing.zones, null, false);
    }

    const log = container.querySelector('.battle-log');
    log.replaceChildren(...battle.log.map((line) => {
      const attacker = line.role === 'Attacker';
      const text = attacker
        ? `You attacked ${line.opponentName}: ${line.timingZone}, +${formatNumber(line.coins)} Coins`
        : `${line.opponentName} attacked you: -${formatNumber(line.coins)} Coins${line.shieldsConsumed ? `, ${line.shieldsConsumed} shield used` : ''}`;
      const item = el('li', { class: attacker ? 'log-attack' : 'log-defend' }, [el('span', { text })]);
      if (line.canRevenge) {
        const revenge = el('button', { type: 'button', class: 'secondary small', text: 'Revenge', disabled: battle.charges.length === 0 || Boolean(session) });
        revenge.addEventListener('click', async () => {
          revenge.disabled = true;
          try {
            await host.intent('/api/v1/attack/start', { revengeOf: line.sessionId });
          } catch (error) {
            host.toast(error.message, 'error');
          }
        });
        item.append(revenge);
      }
      return item;
    }));
    if (battle.log.length === 0) {
      log.append(el('li', { class: 'state-li' }, [emptyState({
        art: 'empty-chest',
        title: 'No attacks yet',
        text: 'Press Attack! when you have a charge; the result appears here.',
      })]));
    }
  },

  closed() {
    stopGame();
  },
};
