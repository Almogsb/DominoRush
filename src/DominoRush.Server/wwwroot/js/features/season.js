// Monthly adventure (continuation spec 6, 7): quests, reward track, login collection, completion and relic, leaderboard.
// Draws only what the server committed (boot.meta.season and GET /api/v1/season/current); every claim is an intent.
import { el, formatNumber } from './registry.js';
import { emptyState, errorState, loadingState } from '../ui/art.js';

const PERIODS = [
  ['Daily', 'Daily quests', 'dailyResetAt'],
  ['Weekly', 'Weekly quests', 'weeklyResetAt'],
  ['Monthly', 'Season quests', null],
];

const COUNTDOWN_MS = 30000;

/** golden-temple-2026-11 -> Golden Temple (season ids carry the theme words and the month). */
function seasonName(seasonId) {
  return seasonId.replace(/-\d{4}-\d{2}$/, '').split('-').map((w) => w.charAt(0).toUpperCase() + w.slice(1)).join(' ');
}

function rewardsText(rewards) {
  return (rewards || []).map((r) => `${formatNumber(r.amount)} ${r.rewardType}`).join(' + ');
}

/** "3d 4h", "5h 12m" or "12m" until `target`, from the server time of the bootstrap plus the time since it arrived. */
function remaining(target, serverNow) {
  const ms = Math.max(0, new Date(target).getTime() - serverNow);
  const minutes = Math.floor(ms / 60000);
  const days = Math.floor(minutes / 1440);
  const hours = Math.floor((minutes % 1440) / 60);
  if (days > 0) {
    return `${days}d ${hours}h`;
  }
  return hours > 0 ? `${hours}h ${minutes % 60}m` : `${minutes % 60}m`;
}

function progressBar(value, max, label) {
  const percent = max > 0 ? Math.min(100, Math.round((value / max) * 100)) : 0;
  const bar = el('div', { class: 'season-meter', role: 'progressbar', 'aria-valuemin': 0, 'aria-valuemax': max, 'aria-valuenow': Math.min(value, max), 'aria-label': label }, [
    el('span', { class: 'season-meter-fill' }),
    el('span', { class: 'season-meter-text', text: `${formatNumber(Math.min(value, max))} / ${formatNumber(max)}` }),
  ]);
  bar.firstChild.style.width = `${percent}%`;
  return bar;
}

async function claim(button, host, path, payload, describe) {
  button.disabled = true;
  try {
    const result = await host.intent(path, payload);
    host.toast(describe(result), 'success');
  } catch (error) {
    host.toast(error.message, 'error');
    button.disabled = false;
  }
}

function gained(result) {
  const parts = [];
  if (result.pointsGained > 0) {
    parts.push(`+${formatNumber(result.pointsGained)} season points`);
  }
  if (result.rewards && result.rewards.length > 0) {
    parts.push(`+${rewardsText(result.rewards)}`);
  }
  if (result.relic) {
    parts.push(`relic: ${result.relic.displayName}`);
  }
  return parts.join(', ') || 'Claimed';
}

function claimButton(enabled, claimed, label, onClick) {
  if (claimed) {
    return el('span', { class: 'season-claimed', text: 'Claimed' });
  }
  const button = el('button', { type: 'button', class: enabled ? 'primary small' : 'small', disabled: !enabled, text: label });
  button.addEventListener('click', () => onClick(button));
  return button;
}

function renderHeader(container, season, state) {
  const head = container.querySelector('.season-head');
  head.className = `season-head card-paper season-theme-${season.themeId}`;
  head.replaceChildren(
    el('div', { class: 'season-ribbon' }, [el('span', { class: 'season-ribbon-text', text: season.displayName })]),
    el('div', { class: 'season-head-facts' }, [
      el('span', { class: 'season-pill' }, [el('span', { class: 'season-pill-label', text: 'Season points' }), el('strong', { class: 'season-pill-value', text: formatNumber(season.points) })]),
      el('span', { class: `season-pill${season.endingSoon ? ' season-ending' : ''}` }, [
        el('span', { class: 'season-pill-label', text: 'Ends in' }),
        el('strong', { class: 'season-pill-value season-countdown', 'data-target': season.endsAt, text: remaining(season.endsAt, state.serverNow()) }),
      ]),
    ]),
    el('p', { class: 'feature-note', text: 'Season points come only from quests, so every player has the same targets. Coins, Gems, the Machine, the Empire and relics stay when the season ends.' }),
  );
}

function renderQuests(container, season, host, state) {
  const list = container.querySelector('.season-quests');
  const groups = PERIODS.map(([period, title, resetKey]) => {
    const quests = season.quests.filter((q) => q.period === period);
    if (quests.length === 0) {
      return null;
    }
    const reset = resetKey ? el('span', { class: 'season-reset', text: `new in ${remaining(season[resetKey], state.serverNow())}` }) : null;
    return el('section', { class: 'season-quest-group' }, [
      el('h4', { class: 'season-group-title' }, [title, reset]),
      el('ul', { class: 'season-quest-list' }, quests.map((quest) => el('li', { class: `season-quest card-paper${quest.completed ? ' is-complete' : ''}` }, [
        el('div', { class: 'season-quest-text' }, [
          el('strong', { text: quest.description }),
          el('span', { class: 'season-quest-reward', text: [`${formatNumber(quest.points)} points`, rewardsText(quest.rewards)].filter(Boolean).join(' + ') }),
        ]),
        progressBar(quest.progress, quest.target, quest.description),
        claimButton(quest.completed, quest.claimed, 'Claim', (button) =>
          claim(button, host, '/api/v1/season/quest/claim', { questId: quest.questId }, gained)),
      ]))),
    ]);
  }).filter(Boolean);
  list.replaceChildren(...groups);
  if (groups.length === 0) {
    list.append(emptyState({ art: 'empty-compass', title: 'No quests yet', text: 'No quests in this configuration.' }));
  }
}

function renderTrack(container, season, host) {
  const track = container.querySelector('.season-track');
  track.replaceChildren(...season.track.map((tier) => el('div', { class: `season-tier card-paper${tier.reached ? ' is-reached' : ''}` }, [
    el('span', { class: 'season-tier-badge', text: String(tier.tier) }),
    el('strong', { class: 'season-tier-points', text: `${formatNumber(tier.points)} pts` }),
    el('span', { class: 'season-tier-reward', text: rewardsText(tier.rewards) }),
    claimButton(tier.reached, tier.claimed, 'Claim', (button) =>
      claim(button, host, '/api/v1/season/track/claim', { tier: tier.tier }, gained)),
  ])));
}

function renderCollection(container, season, host) {
  const box = container.querySelector('.season-collection');
  const collection = season.collection;
  if (!collection) {
    box.replaceChildren(emptyState({ art: 'empty-chest', title: 'No collection', text: 'This season has no collection.' }));
    return;
  }
  box.replaceChildren(
    el('p', { class: 'feature-note', text: `${collection.displayName}: each daily gift adds one piece (${collection.collected} of ${collection.pieces.length}${collection.collectedToday ? ', today\'s piece is in' : ''}). The full set pays ${rewardsText(collection.rewards)}.` }),
    el('ol', { class: 'season-pieces' }, collection.pieces.map((piece, index) => el('li', {
      class: `season-piece${piece.collected ? ' is-collected' : ''}`,
      title: piece.displayName,
      'aria-label': `${piece.displayName}: ${piece.collected ? 'collected' : 'missing'}`,
    }, [el('span', { class: 'season-piece-mark', text: piece.collected ? '\u2713' : String(index + 1) }), el('span', { class: 'season-piece-name', text: piece.displayName })]))),
    claimButton(collection.complete, collection.claimed, 'Claim set reward', (button) =>
      claim(button, host, '/api/v1/season/collection/claim', {}, gained)),
  );
}

function renderCompletion(container, season, host) {
  const box = container.querySelector('.season-completion');
  const completion = season.completion;
  const relic = season.relic;
  const parts = [];
  if (completion) {
    parts.push(el('div', { class: 'season-completion-card card-paper' }, [
      el('strong', { class: 'season-completion-title', text: `Complete the season at ${formatNumber(completion.points)} points` }),
      el('span', { text: [rewardsText(completion.rewards), relic ? `relic: ${relic.displayName} (${relic.kind})` : null].filter(Boolean).join(' + ') }),
      progressBar(season.points, completion.points, 'Season completion'),
      claimButton(completion.reached, completion.claimed, 'Claim completion', (button) =>
        claim(button, host, '/api/v1/season/complete/claim', {}, gained)),
    ]));
  }
  if (season.linked) {
    parts.push(el('p', { class: 'feature-note', text: season.linked.unlocked
      ? `Unlocked by an earlier season: ${season.linked.displayName} (cosmetic).`
      : `Earn the relic of ${seasonName(season.linked.seasonId)} to unlock ${season.linked.displayName} (cosmetic).` }));
  }
  const relics = season.relics || [];
  parts.push(el('h4', { class: 'season-group-title', text: 'Your relics' }));
  parts.push(relics.length === 0
    ? emptyState({ art: 'empty-chest', title: 'No relics yet', text: 'Complete a season to earn its relic. Relics are permanent and cosmetic only.' })
    : el('ul', { class: 'season-relics' }, relics.map((r) => el('li', { class: 'season-relic' }, [el('strong', { text: r.displayName }), el('span', { text: ` ${r.kind}, ${seasonName(r.seasonId)}` })]))));
  box.replaceChildren(...parts);
}

function renderLeaderboard(container, board) {
  const box = container.querySelector('.season-leaderboard');
  if (!board) {
    box.replaceChildren(loadingState('Loading the leaderboard...', 'loading-medallion'));
    return;
  }
  const row = (entry) => el('tr', { class: entry.isYou ? 'is-you' : '' }, [
    el('td', { class: 'season-rank', text: `#${entry.rank}` }),
    el('td', { text: entry.name }),
    el('td', { class: 'season-points', text: formatNumber(entry.points) }),
  ]);
  const rows = board.entries.map(row);
  if (!board.entries.some((e) => e.isYou)) {
    rows.push(el('tr', { class: 'season-gap' }, [el('td', { colspan: 3, text: '\u22ef' })]), row(board.you));
  }
  const parts = [
    el('table', { class: 'season-table' }, [
      el('caption', { class: 'feature-note', text: `Top ${board.size}: ${formatNumber(board.players)} ${board.players === 1 ? 'player' : 'players'} this season` }),
      el('thead', {}, [el('tr', {}, [el('th', { scope: 'col', text: 'Rank' }), el('th', { scope: 'col', text: 'Player' }), el('th', { scope: 'col', text: 'Points' })])]),
      el('tbody', {}, rows),
    ]),
  ];
  if (board.practiceRivals && board.practiceRivals.length > 0) {
    parts.push(
      el('h4', { class: 'season-group-title', text: 'Practice rivals (not ranked)' }),
      el('ul', { class: 'season-rivals' }, board.practiceRivals.map((r) => el('li', {}, [el('span', { text: r.name }), el('strong', { text: `${formatNumber(r.points)} pts` })]))),
    );
  }
  box.replaceChildren(...parts);
}

export default {
  id: 'season',
  title: 'Season',
  available: (boot) => Boolean(boot.meta && boot.meta.season),
  badge: (boot) => (boot.meta && boot.meta.season && boot.meta.season.claimable) || null,

  mount(container) {
    const state = { board: null, timer: null, serverAt: Date.now(), clientAt: Date.now() };
    state.serverNow = () => state.serverAt + (Date.now() - state.clientAt);
    container.seasonState = state;
    container.append(
      el('div', { class: 'season-head card-paper' }),
      el('h3', { class: 'feature-subtitle', text: 'Quests' }),
      el('div', { class: 'season-quests' }),
      el('h3', { class: 'feature-subtitle', text: 'Reward track' }),
      el('div', { class: 'season-track' }),
      el('h3', { class: 'feature-subtitle', text: 'Login collection' }),
      el('div', { class: 'season-collection' }),
      el('h3', { class: 'feature-subtitle', text: 'Season completion' }),
      el('div', { class: 'season-completion' }),
      el('h3', { class: 'feature-subtitle', text: 'Leaderboard' }),
      el('div', { class: 'season-leaderboard', 'aria-live': 'polite' }),
    );
  },

  update(container, boot, host) {
    const season = boot.meta.season;
    const state = container.seasonState;
    if (boot.serverTime) {
      state.serverAt = new Date(boot.serverTime).getTime();
      state.clientAt = Date.now();
    }
    renderHeader(container, season, state);
    renderQuests(container, season, host, state);
    renderTrack(container, season, host);
    renderCollection(container, season, host);
    renderCompletion(container, season, host);
    renderLeaderboard(container, state.board && state.board.seasonId === season.seasonId ? state.board.leaderboard : null);
  },

  async opened(container, host) {
    const state = container.seasonState;
    clearInterval(state.timer);
    // The countdown only ticks while the screen is open.
    state.timer = setInterval(() => {
      for (const node of container.querySelectorAll('.season-countdown')) {
        node.textContent = remaining(node.dataset.target, state.serverNow());
      }
    }, COUNTDOWN_MS);
    const loadLeaderboard = async () => {
      const box = container.querySelector('.season-leaderboard');
      box.replaceChildren(loadingState('Loading the leaderboard...', 'loading-medallion'));
      try {
        const current = await host.read('/api/v1/season/current');
        state.board = { seasonId: current.season.seasonId, leaderboard: current.leaderboard };
        renderLeaderboard(container, current.leaderboard);
      } catch (error) {
        box.replaceChildren(errorState(`The leaderboard is not available: ${error.message}`, {
          title: 'Leaderboard unavailable',
          onRetry: () => { loadLeaderboard(); },
        }));
      }
    };
    await loadLeaderboard();
  },

  closed(container) {
    clearInterval(container.seasonState.timer);
    container.seasonState.timer = null;
  },
};
