// Merge Island (ADR-0038): a temporary side-game event. The server owns the board, sparks and rewards;
// this screen only draws the committed bootstrap and sends intents.
import { el, formatNumber } from './registry.js';
import { emptyState, icon, mergeIcon } from '../ui/art.js';

const EXCHANGE_PATH = '/api/v1/side-games/exchange';
const SPAWN_PATH = '/api/v1/side-games/spawn';
const MERGE_PATH = '/api/v1/side-games/merge';

const ITEMS = [
  null,
  { name: 'Shell', sprite: 'shell', tone: 'shell' },
  { name: 'Fish', sprite: 'fish', tone: 'coral' },
  { name: 'Starfish', sprite: 'starfish', tone: 'star' },
  { name: 'Crab', sprite: 'crab', tone: 'pearl' },
  { name: 'Coins', sprite: 'coins', tone: 'coin' },
  { name: 'Gem', sprite: 'gem', tone: 'gem' },
  { name: 'Crown', sprite: 'crown', tone: 'crown' },
  { name: 'Gift', sprite: 'gift', tone: 'chest' },
  { name: 'Crystal', sprite: 'crystal', tone: 'potion' },
  { name: 'Octopus', sprite: 'octopus', tone: 'map' },
  { name: 'Dolphin', sprite: 'dolphin', tone: 'map' },
  { name: 'Statue', sprite: 'statue', tone: 'statue' },
  { name: 'Trophy', sprite: 'trophy', tone: 'island' },
];

const selected = new Map();
const inspect = new Map();
const help = new Set();
const fresh = new Map();
let drag = null;
let timer = null;

function item(tier) {
  return ITEMS[tier] || { name: `Tier ${tier}`, sprite: 'trophy', tone: 'island' };
}

function tierValue(tier) {
  return tier > 0 ? 2 ** tier : 0;
}

function untilText(iso) {
  const ms = Date.parse(iso) - Date.now();
  if (!Number.isFinite(ms) || ms <= 0) return 'Ended';
  const minutes = Math.floor(ms / 60000);
  const days = Math.floor(minutes / 1440);
  const hours = Math.floor((minutes % 1440) / 60);
  return days > 0 ? `${days}d ${hours}h` : `${hours}h ${minutes % 60}m`;
}

function goals(view) {
  return [4, 7, 10, 13]
    .filter((tier) => tier <= view.maxTier)
    .map((tier) => ({
      tier,
      reward: (view.dominoTurnsByTier[tier] || 0) + (tier === view.maxTier ? view.topTierBonus : 0),
      reached: view.highestTier >= tier,
    }));
}

function goalPanel(view) {
  const cards = goals(view).map((goal) => el('div', {
    class: `merge-goal ${goal.reached ? 'reached' : ''} tone-${item(goal.tier).tone}`,
    title: `Tier ${goal.tier}: ${formatNumber(goal.reward)} Domino turns`,
  }, [
    el('span', { class: 'merge-goal-glyph' }, [mergeIcon(item(goal.tier).sprite, 'merge-sprite')]),
    el('span', { class: 'merge-goal-amount', text: `+${formatNumber(goal.reward)}` }),
    el('span', { class: 'merge-goal-tier', text: `T${goal.tier}` }),
  ]));

  return el('div', { class: 'merge-goals' }, [
    el('div', { class: 'merge-goals-title', text: 'Find all items to win' }),
    el('div', { class: 'merge-goals-row' }, cards),
  ]);
}

function collection(view) {
  const slots = [];
  for (let tier = 1; tier <= view.maxTier; tier++) {
    const data = item(tier);
    const found = view.highestTier >= tier;
    slots.push(el('span', {
      class: `merge-collect ${found ? 'found' : ''} tone-${data.tone}`,
      title: found ? `${data.name} (tier ${tier})` : `Undiscovered item ${tier}`,
      'data-collect-tier': String(tier),
    }, [
      el('span', { class: 'merge-collect-glyph' }, [mergeIcon(data.sprite, 'merge-sprite')]),
    ]));
  }
  return el('div', { class: 'merge-collection-strip' }, slots);
}

function progress(view) {
  return el('div', { class: 'merge-progress' }, [
    el('div', { class: 'merge-progress-head' }, [
      el('span', { text: view.completed ? 'Island complete!' : 'Collection progress' }),
      el('strong', { text: `${view.highestTier}/${view.maxTier}` }),
    ]),
    el('progress', {
      class: 'merge-progress-native',
      max: String(view.maxTier),
      value: String(view.highestTier),
      'aria-label': `${view.highestTier} of ${view.maxTier} items found`,
    }),
  ]);
}

function infoCard(view) {
  const index = inspect.get(view.eventId);
  if (index === undefined) return null;
  const tier = view.cells[index] || 0;
  if (tier === 0) return null;
  const data = item(tier);
  const next = tier < view.maxTier ? item(tier + 1) : null;
  const reward = view.dominoTurnsByTier[tier] || 0;
  return el('div', { class: 'merge-info', role: 'status' }, [
    el('button', { type: 'button', class: 'merge-info-close', 'data-merge-info-close': '', 'aria-label': 'Close item info' }, [icon('close', 'dr-icon')]),
    el('span', { class: `merge-info-glyph tone-${data.tone}` }, [mergeIcon(data.sprite, 'merge-sprite')]),
    el('div', { class: 'merge-info-copy' }, [
      el('strong', { text: `${data.name} · tier ${tier}` }),
      el('span', { text: next ? `Merge two to make ${next.name} (tier ${tier + 1}).` : 'MAX level — this is the island treasure.' }),
      el('span', { class: 'merge-info-reward', text: tier >= 2 ? `Merge reward: +${formatNumber(reward)} Domino turns` : 'Merge two shells to begin the chain.' }),
    ]),
  ]);
}

function board(view) {
  const chosen = selected.get(view.eventId) ?? -1;
  const marked = fresh.get(view.eventId);
  const cells = view.cells.map((tier, index) => {
    const data = item(tier);
    const classes = ['merge-cell'];
    if (tier > 0) classes.push('filled', `tone-${data.tone}`);
    if (index === chosen) classes.push('selected');
    if (marked?.has(index)) classes.push(marked.get(index));
    return el('button', {
      type: 'button',
      class: classes.join(' '),
      'data-merge-cell': String(index),
      disabled: tier === 0 ? '' : undefined,
      'aria-label': tier > 0 ? `${data.name}, tier ${tier}, value ${tierValue(tier)}` : `Empty island tile ${index + 1}`,
      title: tier > 0 ? `${data.name} · tier ${tier}` : 'Empty tile',
    }, tier > 0 ? [
      el('span', { class: 'merge-item' }, [mergeIcon(data.sprite, 'merge-sprite')]),
      el('span', { class: 'merge-item-tier', text: String(tier) }),
    ] : []);
  });

  return el('div', {
    class: 'merge-board',
    'data-columns': String(view.columns),
    role: 'group',
    'aria-label': `${view.title} board`,
  }, cells);
}

function section(view) {
  const chosen = selected.get(view.eventId) ?? -1;
  const helpOpen = help.has(view.eventId);
  const producerDisabled = view.completed || (!view.cells.includes(0) && !view.hasMove);
  return el('section', { class: 'merge-island', 'data-side-event': view.eventId }, [
    el('div', { class: 'merge-sky' }),
    el('div', { class: 'merge-hud' }, [
      el('button', { type: 'button', class: 'merge-info-button', 'data-merge-help': '', 'aria-expanded': String(helpOpen), 'aria-label': 'Item chain and event help', title: 'Item chain and help' }, ['i']),
      goalPanel(view),
      el('div', { class: 'merge-timer', title: 'Event time left' }, [
        el('span', { class: 'merge-timer-icon' }, [icon('clock', 'dr-icon')]),
        el('span', { 'data-ends-at': view.endsAt, text: untilText(view.endsAt) }),
      ]),
    ]),
    collection(view),
    progress(view),
    el('div', { class: 'merge-board-wrap' }, [board(view), infoCard(view)]),
    helpOpen ? el('div', { class: 'merge-help-card' }, [
      el('strong', { text: 'Item chain' }),
      el('div', { class: 'merge-help-chain' }, Array.from({ length: view.maxTier }, (_, i) => item(i + 1)).map((data, i) =>
        el('span', { class: `merge-help-item tone-${data.tone}` }, [
          mergeIcon(data.sprite, 'merge-sprite'),
          el('small', { text: String(i + 1) }),
        ]))),
      el('span', { class: 'merge-help-note', text: 'Merge two identical items. Higher tiers pay more Domino turns; tier 13 completes the event.' }),
    ]) : null,
    el('div', { class: 'merge-bottom' }, [
      el('div', { class: 'merge-sparks' }, [
        el('span', { class: 'merge-spark-icon' }, [icon('bolt', 'dr-icon')]),
        el('strong', { text: formatNumber(view.sideTurns) }),
        el('small', { text: 'sparks' }),
      ]),
      el('button', {
        type: 'button',
        class: 'merge-producer',
        'data-merge-spawn': '',
        disabled: producerDisabled ? '' : undefined,
        title: 'Spend one spark for a batch of items',
      }, [
        el('span', { class: 'merge-producer-glyph' }, [mergeIcon('gift', 'merge-sprite')]),
        el('span', { class: 'merge-producer-copy' }, [
          el('strong', { text: 'Producer' }),
          el('small', { text: `1 spark · ${view.spawnPerAction ?? 1} item${(view.spawnPerAction ?? 1) === 1 ? '' : 's'}` }),
        ]),
      ]),
      el('div', { class: 'merge-multiplier', title: 'Higher multipliers unlock as the island levels up' }, [
        el('span', { class: 'active', text: 'x1' }),
        el('span', { class: 'locked', text: 'x2' }),
        el('span', { class: 'locked', text: 'x4' }),
      ]),
    ]),
    el('div', { class: 'merge-exchange', 'aria-label': 'Get sparks with Domino turns' }, [
      el('span', { class: 'merge-exchange-label', text: 'Get sparks' }),
      ...[5, 10, 25].map((amount) => el('button', {
        type: 'button',
        class: 'merge-exchange-button',
        'data-merge-exchange': String(amount),
        disabled: view.completed ? '' : undefined,
      }, [
        icon('bolt', 'dr-icon'),
        el('span', { text: `${amount * view.sideTurnsPerDominoTurn} · ${amount}` }),
        icon('token', 'dr-icon'),
      ])),
    ]),
    el('div', { class: 'merge-guide' }, [
      el('span', { class: 'merge-guide-avatar', 'aria-hidden': 'true' }, [mergeIcon('crab', 'merge-sprite')]),
      el('p', { class: 'merge-tip', text: chosen >= 0 ? 'Tap an equal item or drag it onto its twin to merge.' : 'Drag matching items together, or tap one to inspect it.' }),
    ]),
  ]);
}

function render(container, boot) {
  const games = boot.meta?.sideGames?.active ?? [];
  if (games.length === 0) {
    container.replaceChildren(el('div', { class: 'merge-island merge-empty' }, [
      emptyState({ art: 'empty-compass', title: 'Merge Island', text: 'No side-game event is running right now.' }),
    ]));
    return;
  }
  container.replaceChildren(...games.map((view) => section(view)));
}

async function intent(host, path, payload) {
  try {
    return await host.intent(path, payload);
  } catch (error) {
    host.toast(error.message || 'The island rejected that action.', 'error');
    return null;
  }
}

function floatReward(container, eventId, amount) {
  const wrap = container.querySelector(`[data-side-event="${eventId}"] .merge-board-wrap`);
  if (!wrap) return;
  const bubble = el('span', { class: 'merge-float' }, [
    el('span', { text: `+${formatNumber(amount)} turns` }),
    icon('token', 'dr-icon'),
  ]);
  wrap.append(bubble);
  setTimeout(() => bubble.remove(), 1100);
}

async function merge(host, view, from, to) {
  if (from === to || !view.cells[from] || view.cells[from] !== view.cells[to]) {
    selected.set(view.eventId, to);
    inspect.set(view.eventId, to);
    render(host.container, host.boot());
    return;
  }

  const result = await intent(host, MERGE_PATH, { eventId: view.eventId, fromCell: from, toCell: to });
  if (!result) return;
  selected.delete(view.eventId);
  inspect.delete(view.eventId);
  const entries = new Map([[to, 'just-merge']]);
  fresh.set(view.eventId, entries);
  render(host.container, host.boot());
  scheduleFreshClear(host.container, view.eventId, entries);
  if (result.dominoTurnsWon > 0) {
    floatReward(host.container, view.eventId, result.dominoTurnsWon);
  }
  if (result.sideGame.completed) {
    host.toast('Island complete! The treasure is yours.', 'success');
  }
}

function scheduleFreshClear(container, eventId, entries) {
  setTimeout(() => {
    if (fresh.get(eventId) !== entries) return;
    fresh.delete(eventId);
    const root = container.querySelector(`[data-side-event="${eventId}"]`);
    for (const cell of root?.querySelectorAll('.just-spawn, .just-merge') ?? []) {
      cell.classList.remove('just-spawn', 'just-merge');
    }
  }, 620);
}

function tap(host, view, index) {
  if (view.cells[index] === 0) return;
  const chosen = selected.get(view.eventId);
  if (chosen !== undefined && chosen !== index && view.cells[chosen] === view.cells[index]) {
    merge(host, view, chosen, index);
    return;
  }
  selected.set(view.eventId, index);
  inspect.set(view.eventId, index);
  render(host.container, host.boot());
}

function clearDropMarks(container) {
  for (const cell of container.querySelectorAll('.drop-ok, .drop-hover')) {
    cell.classList.remove('drop-ok', 'drop-hover');
  }
  container.classList.remove('merge-dragging');
}

function dropTier(cell) {
  return Number(cell.querySelector('.merge-item-tier')?.textContent || 0);
}

function attachPointer(container) {
  container.addEventListener('pointerdown', (event) => {
    const cell = event.target.closest('[data-merge-cell]');
    const sectionEl = cell?.closest('[data-side-event]');
    if (!cell || cell.disabled || !sectionEl || event.button !== 0) return;
    drag = {
      eventId: sectionEl.dataset.sideEvent,
      from: Number(cell.dataset.mergeCell),
      tier: dropTier(cell),
      x: event.clientX,
      y: event.clientY,
      moved: false,
      pointerId: event.pointerId,
      cell,
      sectionEl,
      ghost: null,
    };
    cell.classList.add('lifting');
    cell.setPointerCapture?.(event.pointerId);
  });

  container.addEventListener('pointermove', (event) => {
    if (!drag || drag.pointerId !== event.pointerId) return;
    if (!drag.moved && Math.hypot(event.clientX - drag.x, event.clientY - drag.y) < 8) return;
    if (!drag.moved) {
      drag.moved = true;
      const tone = [...drag.cell.classList].find((name) => name.startsWith('tone-')) || '';
      const rect = drag.cell.getBoundingClientRect();
      drag.ghost = drag.cell.cloneNode(true);
      drag.ghost.className = `merge-item-ghost ${tone}`;
      drag.ghost.style.width = `${rect.width}px`;
      drag.ghost.style.height = `${rect.height}px`;
      document.body.append(drag.ghost);
      drag.cell.classList.add('dragging');
      drag.cell.classList.remove('lifting');
      container.classList.add('merge-dragging');
      for (const candidate of drag.sectionEl.querySelectorAll('.merge-cell.filled')) {
        if (candidate !== drag.cell && dropTier(candidate) === drag.tier) {
          candidate.classList.add('drop-ok');
        }
      }
    }

    const ghostX = Math.min(window.innerWidth - 28, event.clientX + 18);
    const ghostY = Math.max(30, event.clientY - 38);
    drag.ghost.style.left = `${ghostX}px`;
    drag.ghost.style.top = `${ghostY}px`;
    const target = document.elementFromPoint(event.clientX, event.clientY)?.closest('[data-merge-cell]');
    for (const cell of drag.sectionEl.querySelectorAll('.drop-hover')) {
      if (cell !== target) cell.classList.remove('drop-hover');
    }
    if (target && target !== drag.cell && !target.disabled && dropTier(target) === drag.tier) {
      target.classList.add('drop-hover');
    }
  });

  container.addEventListener('pointerup', (event) => {
    if (!drag || drag.pointerId !== event.pointerId) return;
    const current = drag;
    drag = null;
    current.cell.classList.remove('dragging', 'lifting');
    current.ghost?.remove();
    clearDropMarks(container);
    const host = container._sideHost;
    const view = (host.boot()?.meta?.sideGames?.active ?? []).find((game) => game.eventId === current.eventId);
    if (!view) return;
    if (!current.moved) {
      tap(host, view, current.from);
      return;
    }

    const target = document.elementFromPoint(event.clientX, event.clientY)?.closest('[data-merge-cell]');
    const targetSection = target?.closest('[data-side-event]');
    if (!target || target.disabled || !targetSection || targetSection.dataset.sideEvent !== current.eventId) return;
    if (dropTier(target) !== current.tier) return;
    merge(host, view, current.from, Number(target.dataset.mergeCell));
  });

  container.addEventListener('pointercancel', () => {
    if (!drag) return;
    drag.cell.classList.remove('dragging', 'lifting');
    drag.ghost?.remove();
    clearDropMarks(container);
    drag = null;
  });
}

export default {
  id: 'side-games',
  title: 'Merge Island',
  tip: 'Temporary merge island that exchanges turns with Domino Rush',
  available: (boot) => (boot.meta?.sideGames?.active?.length ?? 0) > 0,
  badge: (boot) => (boot.meta?.sideGames?.active ?? []).reduce((sum, view) => sum + view.sideTurns, 0) || null,
  mount(container) {
    attachPointer(container);
    container.addEventListener('click', async (event) => {
      const host = container._sideHost;
      if (!host) return;
      const sectionEl = event.target.closest('[data-side-event]');
      if (!sectionEl) return;
      const eventId = sectionEl.dataset.sideEvent;
      const view = (host.boot()?.meta?.sideGames?.active ?? []).find((game) => game.eventId === eventId);
      if (!view) return;

      if (event.target.closest('[data-merge-info-close]')) {
        inspect.delete(eventId);
        render(container, host.boot());
        return;
      }
      if (event.target.closest('[data-merge-help]')) {
        if (help.has(eventId)) help.delete(eventId);
        else help.add(eventId);
        render(container, host.boot());
        return;
      }
      const exchange = event.target.closest('[data-merge-exchange]');
      if (exchange) {
        await intent(host, EXCHANGE_PATH, { eventId, dominoTurns: Number(exchange.dataset.mergeExchange) });
        const sparks = container.querySelector(`[data-side-event="${eventId}"] .merge-sparks`);
        if (sparks) {
          sparks.classList.add('sparks-pulse');
          setTimeout(() => sparks.classList.remove('sparks-pulse'), 520);
        }
        return;
      }
      if (event.target.closest('[data-merge-spawn]')) {
        const result = await intent(host, SPAWN_PATH, { eventId });
        if (result) {
          selected.delete(eventId);
          const entries = new Map();
          result.sideGame.cells.forEach((tier, index) => {
            if (tier > 0 && view.cells[index] === 0) entries.set(index, 'just-spawn');
          });
          fresh.set(eventId, entries);
          render(container, host.boot());
          scheduleFreshClear(container, eventId, entries);
          const sparks = container.querySelector(`[data-side-event="${eventId}"] .merge-sparks`);
          if (sparks) {
            sparks.classList.add('sparks-pulse');
            setTimeout(() => sparks.classList.remove('sparks-pulse'), 520);
          }
        }
      }
    });
  },
  update(container, boot, host) {
    container._sideHost = host;
    host.container = container;
    render(container, boot);
    clearInterval(timer);
    timer = setInterval(() => {
      for (const node of container.querySelectorAll('[data-ends-at]')) {
        node.textContent = untilText(node.dataset.endsAt);
      }
    }, 1000);
  },
  closed(container) {
    container._sideHost = null;
    clearInterval(timer);
    timer = null;
    selected.clear();
    inspect.clear();
    help.clear();
    drag = null;
  },
};
