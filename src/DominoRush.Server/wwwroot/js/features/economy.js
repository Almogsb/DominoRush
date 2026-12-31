// Gems screen (continuation spec 5): Gem packs and the newest currency transactions. Coins never become Gems.
import { el, formatNumber } from './registry.js';
import { emptyState } from '../ui/art.js';

const REASONS = {
  Topple: 'TOPPLE',
  AttackReward: 'Attack won',
  AttackLoss: 'Attacked',
  DailyGift: 'Daily gift',
  LoginCollection: 'Login collection',
  MachineUpgrade: 'Machine upgrade',
  EmpireBuild: 'Empire building',
  QuestReward: 'Quest reward',
  SeasonReward: 'Season reward',
  Achievement: 'Achievement',
  GemPackCoins: 'Gem pack',
  GemPackSpend: 'Gem pack',
};

export default {
  id: 'economy',
  title: 'Gems',
  available: (boot) => Boolean(boot.meta && boot.meta.economy),

  mount(container) {
    container.append(
      el('p', { class: 'feature-note', text: 'Gems come from Gem stones, daily gifts and quests. Coins never turn into Gems.' }),
      el('h3', { class: 'feature-subtitle', text: 'Gem packs' }),
      el('div', { class: 'gem-packs' }),
      el('h3', { class: 'feature-subtitle', text: 'Recent wallet changes' }),
      el('ol', { class: 'ledger-list' }),
    );
  },

  update(container, boot, host) {
    const economy = boot.meta.economy;
    const packs = container.querySelector('.gem-packs');
    packs.replaceChildren(...economy.gemPacks.map((pack) => {
      const gives = [pack.coins > 0 ? `${formatNumber(pack.coins)} Coins` : null, pack.turns > 0 ? `${pack.turns} turns` : null].filter(Boolean).join(' + ');
      const button = el('button', { type: 'button', class: 'primary small', disabled: !pack.affordable, text: `${formatNumber(pack.gems)} Gems` });
      button.addEventListener('click', async () => {
        button.disabled = true;
        try {
          const result = await host.intent('/api/v1/economy/gem-pack', { packId: pack.id });
          const gained = [result.coinsGained > 0 ? `${formatNumber(result.coinsGained)} Coins` : null, result.turnsGained > 0 ? `${result.turnsGained} turns` : null];
          host.toast(`${pack.displayName}: +${gained.filter(Boolean).join(' + ')}`, 'success');
        } catch (error) {
          host.toast(error.message, 'error');
        }
      });
      return el('div', { class: 'gem-pack card-paper' }, [
        el('strong', { class: 'gem-pack-name', text: pack.displayName }),
        el('span', { class: 'gem-pack-gives', text: gives }),
        button,
      ]);
    }));
    if (economy.gemPacks.length === 0) {
      packs.append(emptyState({ art: 'empty-compass', title: 'No Gem packs', text: 'No Gem packs in this configuration.' }));
    }

    const list = container.querySelector('.ledger-list');
    list.replaceChildren(...economy.recent.map((t) => el('li', { class: t.amount > 0 ? 'ledger-credit' : 'ledger-debit' }, [
      el('span', { class: 'ledger-reason', text: REASONS[t.reason] || t.reason }),
      el('span', { class: 'ledger-amount', text: `${t.amount > 0 ? '+' : ''}${formatNumber(t.amount)} ${t.currency}` }),
      el('span', { class: 'ledger-balance', text: `= ${formatNumber(t.balanceAfter)}` }),
    ])));
    if (economy.recent.length === 0) {
      list.append(el('li', { class: 'state-li' }, [emptyState({
        art: 'empty-chest',
        title: 'No wallet changes yet',
        text: 'TOPPLE to earn Coins and Gems; every change appears here.',
      })]));
    }
  },
};
