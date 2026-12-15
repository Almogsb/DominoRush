// Temporary side games (ADR-0038): the active event board, turn exchange and merge actions.
// The server owns the rules; this screen only sends intents and draws the committed bootstrap.
import { el, formatNumber } from './registry.js';

const EXCHANGE_PATH = '/api/v1/side-games/exchange';
const SPAWN_PATH = '/api/v1/side-games/spawn';
const MERGE_PATH = '/api/v1/side-games/merge';
const selected = new Map();

function untilText(iso) {
  const ms = Date.parse(iso) - Date.now();
  if (!Number.isFinite(ms) || ms <= 0) return 'ended';
  const minutes = Math.floor(ms / 60000);
  const days = Math.floor(minutes / 1440);
  const hours = Math.floor((minutes % 1440) / 60);
  if (days > 0) return `${days}d ${hours}h left`;
  return `${hours}h ${minutes % 60}m left`;
}

function tierValue(tier) {
  return tier > 0 ? 2 ** tier : 0;
}

function board(view, host) {
  const chosen = selected.get(view.eventId) ?? -1;
  const cells = view.cells.map((tier, index) => {
    const classes = ['side-cell'];
    if (tier > 0) classes.push(`side-tier-${tier}`);
    if (index === chosen) classes.push('side-selected');
    return el('button', {
      type: 'button',
      class: classes.join(' '),
      'data-side-cell': String(index),
      disabled: tier === 0 ? '' : undefined,
      'aria-label': tier > 0 ? `Cell ${index + 1}, tier ${tier}, value ${tierValue(tier)}` : `Cell ${index + 1}, empty`,
      title: tier > 0 ? `Tier ${tier} (${tierValue(tier)})` : 'Empty',
    }, tier > 0 ? [el('span', { class: 'side-piece', text: String(tierValue(tier)) })] : []);
  });
  return el('div', {
    class: 'side-board',
    style: `grid-template-columns: repeat(${view.columns}, minmax(0, 1fr));`,
    role: 'grid',
    'aria-label': `${view.title} board`,
  }, cells);
}

function section(view, host) {
  const selectedIndex = selected.get(view.eventId) ?? -1;
  return el('section', { class: 'side-game', 'data-side-event': view.eventId }, [
    el('div', { class: 'side-head' }, [
      el('div', {}, [
        el('h3', { text: view.title }),
        el('p', { class: 'side-muted', text: `${view.kind} event · ${untilText(view.endsAt)}` }),
      ]),
      el('div', { class: 'side-turns' }, [
        el('span', { class: 'side-turns-value', text: formatNumber(view.sideTurns) }),
        el('span', { class: 'side-muted', text: ' side turns' }),
      ]),
    ]),
    el('div', { class: 'side-actions' }, [
      el('button', { type: 'button', class: 'btn', 'data-side-spawn': '', disabled: view.completed || view.hasMove === false && view.cells.every((c) => c > 0) ? '' : undefined }, ['Spawn']),
      ...[5, 10, 25].map((amount) => el('button', {
        type: 'button',
        class: 'btn btn-secondary',
        'data-side-exchange': String(amount),
      }, [`+${amount * view.sideTurnsPerDominoTurn} turns (${amount} Domino)`])),
    ]),
    board(view, host),
    el('p', {
      class: 'side-muted',
      text: selectedIndex >= 0
        ? `Selected cell ${selectedIndex + 1}; pick an equal piece to merge.`
        : 'Pick two equal pieces to merge. Spawn costs one side turn.',
    }),
    el('div', { class: 'side-stats' }, [
      el('span', { text: `Highest tier ${view.highestTier}` }),
      el('span', { text: `${formatNumber(view.merges)} merges` }),
      el('span', { text: `${formatNumber(view.dominoTurnsEarned)} Domino turns earned` }),
      view.completed ? el('span', { class: 'side-done', text: 'Complete' }) : el('span'),
    ]),
  ]);
}

function render(container, boot) {
  const games = boot.meta?.sideGames?.active ?? [];
  if (games.length === 0) {
    container.replaceChildren(el('p', { class: 'side-muted', text: 'No side-game event is running right now.' }));
    return;
  }

  container.replaceChildren(
    el('p', {
      class: 'side-muted',
      text: 'Domino turns buy side turns; merges pay Domino turns.',
    }),
    ...games.map((view) => section(view, null)));
}

export default {
  id: 'side-games',
  title: 'Side games',
  tip: 'Temporary merge events that exchange turns with Domino Rush',
  available: (boot) => (boot.meta?.sideGames?.active?.length ?? 0) > 0,
  badge: (boot) => (boot.meta?.sideGames?.active ?? []).reduce((sum, view) => sum + view.sideTurns, 0) || null,
  mount(container) {
    container.addEventListener('click', async (event) => {
      const host = container._sideHost;
      if (!host) return;
      const exchange = event.target.closest('[data-side-exchange]');
      const spawn = event.target.closest('[data-side-spawn]');
      const cell = event.target.closest('[data-side-cell]');
      const sectionEl = event.target.closest('[data-side-event]');
      if (!sectionEl) return;
      const eventId = sectionEl.dataset.sideEvent;
      const view = (host.boot()?.meta?.sideGames?.active ?? []).find((item) => item.eventId === eventId);
      if (!view) return;

      try {
        if (exchange) {
          await host.intent(EXCHANGE_PATH, { eventId, dominoTurns: Number(exchange.dataset.sideExchange) });
          selected.delete(eventId);
        } else if (spawn) {
          await host.intent(SPAWN_PATH, { eventId });
        } else if (cell && !cell.disabled) {
          const index = Number(cell.dataset.sideCell);
          const chosen = selected.get(eventId);
          if (chosen === undefined || chosen === index) {
            selected.set(eventId, index);
            render(container, host.boot());
            return;
          }
          if (view.cells[chosen] !== view.cells[index]) {
            selected.set(eventId, index);
            render(container, host.boot());
            return;
          }
          await host.intent(MERGE_PATH, { eventId, fromCell: chosen, toCell: index });
          selected.delete(eventId);
        }
      } catch (error) {
        host.toast(error.message || 'The side game rejected that action.', 'error');
      }
    });
  },
  update(container, boot, host) {
    container._sideHost = host;
    render(container, boot);
  },
  closed(container) {
    container._sideHost = null;
    selected.clear();
  },
};
