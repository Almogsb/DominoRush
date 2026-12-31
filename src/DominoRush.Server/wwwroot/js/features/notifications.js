// In-app notifications and the break reminder (continuation spec 10). Owned by the daily gift and notifications track.
// The server queues messages (caps and quiet hours apply there); this module lists them, announces new unread ones
// with a toast (never the silent quiet-hours ones), marks them read through intents, and runs a gentle break reminder.
import { el, formatNumber } from './registry.js';
import { emptyState } from '../ui/art.js';

const READ_PATH = '/api/v1/notifications/read';
const MAX_TOASTS_PER_RENDER = 2;
const BREAK_CHECK_MS = 30_000;

const ICONS = {
  TurnsFull: 'turns',
  DailyGiftAvailable: 'gift',
  StreakAtRisk: 'streak',
  Attacked: 'attack',
  ShieldConsumed: 'shield',
  SeasonEnding: 'season',
  SeasonStarted: 'season',
  QuestCompleted: 'quest',
};

// Where a message leads: the screen to open from it (only when the screen is offered).
const ACTIONS = {
  DailyGiftAvailable: { feature: 'daily', label: 'Open gift' },
  StreakAtRisk: { feature: 'daily', label: 'Open gift' },
  Attacked: { feature: 'battle', label: 'Revenge' },
  SeasonEnding: { feature: 'season', label: 'Season' },
  SeasonStarted: { feature: 'season', label: 'Season' },
  QuestCompleted: { feature: 'season', label: 'Quests' },
};

let hostRef = null;
let announced = null;
const pace = { startedAt: Date.now(), hiddenAt: null, reminderMinutes: 120, resetMinutes: 15, timer: null };

/** Toasts unread, non-silent messages the player has not seen announced yet; the first render only remembers them. */
function announce(view) {
  const first = announced === null;
  announced = announced || new Set();
  let shown = 0;
  for (const item of [...view.items].reverse()) {
    if (announced.has(item.id)) {
      continue;
    }
    announced.add(item.id);
    if (!first && hostRef && !item.read && !item.silent && shown < MAX_TOASTS_PER_RENDER) {
      hostRef.toast(`${item.title}: ${item.body}`, 'info');
      shown++;
    }
  }
}

/** The break reminder counts continuous play; hiding the game for resetMinutes or longer starts the count again. */
function startBreakReminder() {
  if (pace.timer !== null) {
    return;
  }
  document.addEventListener('visibilitychange', () => {
    const now = Date.now();
    if (document.hidden) {
      pace.hiddenAt = now;
    } else if (pace.hiddenAt !== null) {
      if (now - pace.hiddenAt >= pace.resetMinutes * 60_000) {
        pace.startedAt = now;
      }
      pace.hiddenAt = null;
    }
  });
  pace.timer = setInterval(() => {
    const now = Date.now();
    if (document.hidden || !hostRef || now - pace.startedAt < pace.reminderMinutes * 60_000) {
      return;
    }
    const hours = pace.reminderMinutes / 60;
    const length = Number.isInteger(hours) ? `${hours} hour${hours === 1 ? '' : 's'}` : `${pace.reminderMinutes} minutes`;
    hostRef.toast(`You have been playing for ${length}. Time for a short break? Your turns refill while you rest.`, 'info');
    pace.startedAt = now;
  }, BREAK_CHECK_MS);
}

function ago(iso) {
  const ms = Date.now() - Date.parse(iso);
  if (!Number.isFinite(ms) || ms < 60_000) {
    return 'just now';
  }
  const minutes = Math.floor(ms / 60_000);
  if (minutes < 60) {
    return `${minutes} min ago`;
  }
  const hours = Math.floor(minutes / 60);
  return hours < 24 ? `${hours} h ago` : `${Math.floor(hours / 24)} d ago`;
}

async function markRead(host, notificationId) {
  try {
    await host.intent(READ_PATH, notificationId ? { notificationId } : {});
  } catch (error) {
    host.toast(error.message, 'error');
  }
}

export default {
  id: 'notifications',
  title: 'Inbox',
  available: (boot) => Boolean(boot.meta && boot.meta.notifications),

  // Called on every render, so new messages are announced even while the inbox is closed.
  badge(boot) {
    const view = boot.meta.notifications;
    pace.reminderMinutes = view.breakReminderMinutes;
    pace.resetMinutes = view.breakResetMinutes;
    announce(view);
    return view.unread > 0 ? (view.unread > 9 ? '9+' : String(view.unread)) : null;
  },

  mount(container, host) {
    hostRef = host;
    startBreakReminder();
    const markAll = el('button', { type: 'button', class: 'inbox-mark-all', text: 'Mark all read' });
    markAll.addEventListener('click', async () => {
      markAll.disabled = true;
      await markRead(host, null);
    });
    container.append(
      el('div', { class: 'inbox-head' }, [el('p', { class: 'inbox-summary', role: 'status' }), markAll]),
      el('ol', { class: 'inbox-list' }),
      el('p', { class: 'feature-note inbox-break' }),
    );
  },

  update(container, boot, host) {
    const view = boot.meta.notifications;
    container.querySelector('.inbox-summary').textContent = view.unread > 0
      ? `${formatNumber(view.unread)} unread message${view.unread === 1 ? '' : 's'}`
      : 'All caught up!';
    container.querySelector('.inbox-mark-all').disabled = view.unread === 0;
    container.querySelector('.inbox-break').textContent =
      `A gentle break reminder appears after ${formatNumber(view.breakReminderMinutes)} minutes of continuous play. Messages that arrive at night are kept here quietly.`;

    const list = container.querySelector('.inbox-list');
    list.replaceChildren(...view.items.map((item) => {
      const action = ACTIONS[item.type];
      const children = [
        el('span', { class: `inbox-icon inbox-icon-${ICONS[item.type] || 'note'}`, 'aria-hidden': 'true' }),
        el('div', { class: 'inbox-text' }, [
          el('strong', { class: 'inbox-title', text: item.title }),
          el('span', { class: 'inbox-body', text: item.body }),
          el('span', { class: 'inbox-time', text: `${ago(item.createdAt)}${item.silent ? ', quiet hours' : ''}` }),
        ]),
      ];
      const buttons = [];
      if (action && host && typeof host.open === 'function') {
        const go = el('button', { type: 'button', class: 'inbox-go', text: action.label });
        go.addEventListener('click', () => {
          if (!item.read) {
            markRead(host, item.id);
          }
          host.open(action.feature);
        });
        buttons.push(go);
      }
      if (!item.read) {
        const read = el('button', { type: 'button', class: 'inbox-read', text: 'Read', 'aria-label': `Mark "${item.title}" read` });
        read.addEventListener('click', async () => {
          read.disabled = true;
          await markRead(host, item.id);
        });
        buttons.push(read);
      }
      children.push(el('div', { class: 'inbox-actions' }, buttons));
      return el('li', { class: `inbox-item${item.read ? ' inbox-read-item' : ' inbox-unread'}` }, children);
    }));
    if (view.items.length === 0) {
      list.append(el('li', { class: 'state-li' }, [emptyState({
        art: 'empty-chest',
        title: 'Inbox is empty',
        text: 'Gift, quest and event messages will wait for you here.',
      })]));
    }
  },
};
