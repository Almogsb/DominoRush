// Daily gift and login streak (continuation spec 6). Owned by the daily gift and notifications track.
// The server decides the day, the rewards and the streak; this screen only shows the committed view and sends the claim.
import { el, formatNumber } from './registry.js';

const CLAIM_PATH = '/api/v1/daily/claim';
const COUNTDOWN_MS = 30_000;

let countdown = null;

function rewardItems(rewards, turns) {
  const items = rewards.map((reward) => {
    const kind = reward.rewardType === 'Gems' ? 'gem' : reward.rewardType === 'Coins' ? 'coin' : 'other';
    return el('li', { class: `daily-reward daily-reward-${kind}` }, [
      el('span', { class: `daily-icon daily-icon-${kind}`, 'aria-hidden': 'true' }),
      el('span', { class: 'daily-amount', text: formatNumber(reward.amount) }),
      el('span', { class: 'visually-hidden', text: ` ${reward.rewardType}` }),
    ]);
  });
  if (turns > 0) {
    items.push(el('li', { class: 'daily-reward daily-reward-turn' }, [
      el('span', { class: 'daily-icon daily-icon-turn', 'aria-hidden': 'true' }),
      el('span', { class: 'daily-amount', text: formatNumber(turns) }),
      el('span', { class: 'visually-hidden', text: ' turns' }),
    ]));
  }
  return items;
}

function describe(rewards, turns) {
  const parts = rewards.map((r) => `${formatNumber(r.amount)} ${r.rewardType}`);
  if (turns > 0) {
    parts.push(`${formatNumber(turns)} turn${turns === 1 ? '' : 's'}`);
  }
  return parts.join(', ');
}

/** "in 5 h 12 min" until a server time; the server decides when the gift opens, this is only a hint. */
function untilText(iso) {
  const ms = Date.parse(iso) - Date.now();
  if (!Number.isFinite(ms) || ms <= 0) {
    return 'soon';
  }
  const minutes = Math.ceil(ms / 60_000);
  const hours = Math.floor(minutes / 60);
  return hours > 0 ? `in ${hours} h ${minutes % 60} min` : `in ${minutes} min`;
}

function clockText(iso) {
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleString(undefined, { weekday: 'short', hour: '2-digit', minute: '2-digit' });
}

function streakText(daily) {
  if (daily.claimedToday) {
    return daily.streak === 1 ? 'Streak: 1 day. Come back tomorrow to keep it going!' : `Streak: ${formatNumber(daily.streak)} days in a row. See you tomorrow!`;
  }
  if (daily.streakBroken) {
    return 'Your last streak ended. Claim today to start a new one at day 1.';
  }
  if (!daily.streakContinues) {
    return 'Claim a gift every day: each day of the week gives more, and day 7 opens a chest.';
  }
  const kept = daily.missedDays > 0
    ? ` You missed ${daily.missedDays} day${daily.missedDays === 1 ? '' : 's'}: claiming now uses grace and keeps your streak.`
    : '';
  return `Streak: ${formatNumber(daily.streak)} day${daily.streak === 1 ? '' : 's'}.${kept}`;
}

function graceText(daily) {
  const allowance = daily.streakGraceDays === 0
    ? 'Miss a day and the streak restarts at day 1.'
    : `You may miss ${daily.streakGraceDays} day${daily.streakGraceDays === 1 ? '' : 's'} in a row without losing the streak.`;
  const used = daily.graceUsed > 0 ? ` Grace days used in this streak: ${daily.graceUsed}.` : '';
  const expires = daily.streakExpiresAt && !daily.streakBroken ? ` Keep it by claiming before ${clockText(daily.streakExpiresAt)}.` : '';
  return allowance + used + expires;
}

function renderButton(container, daily) {
  const button = container.querySelector('.daily-claim');
  const when = container.querySelector('.daily-when');
  button.disabled = !daily.canClaim || button.dataset.busy === 'true';
  button.textContent = daily.canClaim ? `Claim day ${daily.todayDay}` : 'Claimed today';
  when.textContent = daily.canClaim ? 'Your gift is ready.' : `Next gift ${untilText(daily.nextClaimAt)} (${clockText(daily.nextClaimAt)}).`;
}

export default {
  id: 'daily',
  title: 'Daily gift',
  available: (boot) => Boolean(boot.meta && boot.meta.daily),
  badge: (boot) => (boot.meta && boot.meta.daily && boot.meta.daily.canClaim ? '!' : null),

  mount(container, host) {
    const button = el('button', { type: 'button', class: 'primary daily-claim', text: 'Claim' });
    button.addEventListener('click', async () => {
      button.dataset.busy = 'true';
      button.disabled = true;
      try {
        const result = await host.intent(CLAIM_PATH);
        const lost = result.turnsOffered - result.turnsGranted;
        const chest = result.chestName ? `${result.chestName}! ` : '';
        const full = lost > 0 ? ` (turn wallet full: ${result.turnsGranted} of ${result.turnsOffered} turns fit)` : '';
        const given = describe(result.granted, result.turnsGranted) || 'nothing new';
        host.toast(`${chest}Day ${result.day} gift: +${given}.${full}`, 'success');
        if (result.streakReset) {
          host.toast('A new streak starts today.', 'info');
        } else if (result.graceDaysUsed > 0) {
          host.toast(`Grace used: your ${result.streak}-day streak is safe.`, 'info');
        }
      } catch (error) {
        host.toast(error.message, 'error');
      } finally {
        delete button.dataset.busy;
        const boot = host.boot();
        if (boot && boot.meta && boot.meta.daily) {
          renderButton(container, boot.meta.daily);
        }
      }
    });

    container.append(
      el('div', { class: 'daily-head' }, [
        el('div', { class: 'daily-streak', role: 'status' }, [
          el('span', { class: 'daily-streak-count', text: '0' }),
          el('span', { class: 'daily-streak-label', text: 'day streak' }),
        ]),
        el('p', { class: 'daily-streak-text' }),
      ]),
      el('ol', { class: 'daily-calendar', 'aria-label': 'Seven-day gift calendar' }),
      el('div', { class: 'daily-action' }, [button, el('p', { class: 'daily-when', 'aria-live': 'polite' })]),
      el('p', { class: 'feature-note daily-grace' }),
    );
  },

  update(container, boot) {
    const daily = boot.meta.daily;
    container.querySelector('.daily-streak-count').textContent = formatNumber(daily.streak);
    container.querySelector('.daily-streak-label').textContent = 'day streak';
    container.querySelector('.daily-streak-text').textContent = streakText(daily);
    container.querySelector('.daily-grace').textContent = graceText(daily);

    const calendar = container.querySelector('.daily-calendar');
    calendar.replaceChildren(...daily.days.map((day) => {
      const status = day.status.toLowerCase();
      const label = { claimed: 'claimed', today: daily.canClaim ? 'ready today' : 'claimed today', upcoming: 'upcoming' }[status] || status;
      const tile = el('li', {
        class: `daily-day daily-${status}${day.chestName ? ' daily-chest' : ''}`,
        'aria-label': `Day ${day.day}, ${label}: ${describe(day.rewards, day.turns)}${day.chestName ? `, ${day.chestName}` : ''}`,
      }, [
        el('span', { class: 'daily-day-title', text: `Day ${day.day}` }),
        day.chestName ? el('span', { class: 'daily-chest-art', 'aria-hidden': 'true' }) : null,
        day.chestName ? el('span', { class: 'daily-chest-name', text: day.chestName }) : null,
        el('ul', { class: 'daily-rewards', 'aria-hidden': 'true' }, rewardItems(day.rewards, day.turns)),
        status === 'claimed' || (status === 'today' && daily.claimedToday)
          ? el('span', { class: 'daily-check', 'aria-hidden': 'true' })
          : null,
        status === 'today' && daily.canClaim ? el('span', { class: 'daily-today-tag', text: 'Today' }) : null,
      ]);
      return tile;
    }));
    renderButton(container, daily);
  },

  // The countdown text runs only while the screen is open.
  opened(container, host) {
    clearInterval(countdown);
    countdown = setInterval(() => {
      const boot = host.boot();
      if (boot && boot.meta && boot.meta.daily && !document.hidden) {
        if (!boot.meta.daily.canClaim && Date.parse(boot.meta.daily.nextClaimAt) <= Date.now()) {
          host.refresh(true);
          return;
        }
        renderButton(container, boot.meta.daily);
      }
    }, COUNTDOWN_MS);
  },

  closed() {
    clearInterval(countdown);
    countdown = null;
  },
};
