// Domino Machine (continuation spec 8.1): six permanent upgrade tracks with level pips, the bonus now and after the next
// level, the Coin cost and an Upgrade button. The server decides costs, levels and bonuses; this screen only shows them.
import { el, formatNumber } from './registry.js';

const ICONS = {
  TurnCapacity: 'machine-icon-capacity',
  DiscoveryLevels: 'machine-icon-discovery',
  ExtraChainReplays: 'machine-icon-chain',
  ExtraLegacySlots: 'machine-icon-legacy',
  RewardBonusBasisPoints: 'machine-icon-reward',
  ExtraShieldCapacity: 'machine-icon-shield',
};

const plural = (n, word) => `${n} ${word}${n === 1 ? '' : 's'}`;

/** Words a track's bonus value for its effect kind. */
export function describeBonus(kind, value) {
  switch (kind) {
    case 'TurnCapacity': return `+${value} turn capacity`;
    case 'DiscoveryLevels': return value === 0 ? 'No early stones' : `Stones unlock ${plural(value, 'level')} earlier`;
    case 'ExtraChainReplays': return `+${plural(value, 'Chain replay')}`;
    case 'ExtraLegacySlots': return `+${plural(value, 'Legacy slot')}`;
    case 'RewardBonusBasisPoints': return `+${(value / 100).toLocaleString('en-US', { maximumFractionDigits: 2 })}% TOPPLE Coins`;
    case 'ExtraShieldCapacity': return `+${plural(value, 'shield')} capacity`;
    default: return `${kind} ${value}`;
  }
}

function pips(level, max) {
  if (max > 12) {
    return el('span', { class: 'machine-level-text', text: `Lv ${level} / ${max}` });
  }
  const row = el('span', { class: 'level-pips', role: 'img', 'aria-label': `Level ${level} of ${max}` });
  for (let i = 0; i < max; i++) {
    row.append(el('span', { class: i < level ? 'pip pip-on' : 'pip' }));
  }
  return row;
}

function trackCard(track, host) {
  const next = track.bonusNext === null || track.bonusNext === undefined ? null : describeBonus(track.effectKind, track.bonusNext);
  const card = el('div', { class: 'machine-card card-paper', 'data-track': track.id }, [
    el('div', { class: 'machine-card-head' }, [
      el('span', { class: `machine-icon ${ICONS[track.effectKind] || ''}`, 'aria-hidden': 'true' }),
      el('strong', { class: 'machine-card-name', text: track.displayName }),
    ]),
    pips(track.level, track.maxLevel),
    el('p', { class: 'machine-bonus' }, [
      el('span', { class: 'machine-bonus-now', text: describeBonus(track.effectKind, track.bonusNow) }),
      next ? el('span', { class: 'machine-bonus-arrow', 'aria-hidden': 'true', text: ' → ' }) : null,
      next ? el('span', { class: 'machine-bonus-next' }, [el('span', { class: 'visually-hidden', text: ', next level: ' }), next]) : null,
    ]),
  ]);

  if (track.blocked === 'MaxLevel') {
    card.append(el('p', { class: 'machine-done', text: 'Maximum level' }));
    return card;
  }
  if (track.blocked === 'MaxCapacity') {
    card.append(el('p', { class: 'machine-done', text: 'Turn capacity is at its maximum' }));
    return card;
  }

  const button = el('button', {
    type: 'button',
    class: 'primary small',
    disabled: !track.affordable,
    'aria-label': `Upgrade ${track.displayName} to level ${track.level + 1} for ${formatNumber(track.nextCost)} Coins`,
  }, [el('span', { class: 'coin-token', 'aria-hidden': 'true' }), ` ${formatNumber(track.nextCost)}`]);
  button.addEventListener('click', async () => {
    button.disabled = true;
    try {
      const result = await host.intent('/api/v1/machine/upgrade', { trackId: track.id });
      const extra = result.capacityGained > 0 ? ` (+${result.capacityGained} turn capacity)` : '';
      host.toast(`${track.displayName} upgraded to level ${result.level}${extra}.`, 'success');
    } catch (error) {
      host.toast(error.message, 'error');
      button.disabled = false;
    }
  });
  card.append(el('div', { class: 'machine-card-foot' }, [button]));
  return card;
}

export default {
  id: 'machine',
  title: 'Machine',
  available: (boot) => Boolean(boot.meta && boot.meta.machine),

  badge(boot) {
    const affordable = boot.meta.machine.tracks.filter((t) => t.affordable).length;
    return affordable > 0 ? affordable : null;
  },

  mount(container) {
    container.append(
      el('div', { class: 'machine-head' }, [
        el('span', { class: 'machine-power' }),
        el('p', { class: 'feature-note', text: 'Permanent upgrades paid with Coins. Each level helps a little less than the one before, and every track has a cap.' }),
      ]),
      el('div', { class: 'machine-grid' }),
    );
  },

  update(container, boot, host) {
    const machine = boot.meta.machine;
    container.querySelector('.machine-power').textContent = `Machine Power ${formatNumber(machine.power)}`;
    const focused = document.activeElement && document.activeElement.closest && document.activeElement.closest('[data-track]');
    const focusId = focused ? focused.dataset.track : null;
    const grid = container.querySelector('.machine-grid');
    grid.replaceChildren(...machine.tracks.map((track) => trackCard(track, host)));
    if (focusId) {
      const again = grid.querySelector(`[data-track="${focusId}"] button`);
      if (again && !again.disabled) {
        again.focus();
      }
    }
  },
};
