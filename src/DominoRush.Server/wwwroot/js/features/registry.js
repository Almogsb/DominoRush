// Feature screens of the continuation spec (battle, Machine, Empire, season, daily gift, notifications, Gems).
// Each feature module draws its own screen from the bootstrap and sends intents through the host below; the server
// decides every result. A module exports { id, title, available(boot), badge?(boot), mount(el, host), update(el, boot, host) }.

import battle from './battle.js';
import machine from './machine.js';
import empire from './empire.js';
import season from './season.js';
import daily from './daily.js';
import notifications from './notifications.js';
import economy from './economy.js';
import sideGames from './side-games.js';
import { icon } from '../ui/art.js';

const FEATURES = [battle, machine, empire, season, daily, notifications, economy, sideGames];
const TOAST_ICONS = { success: 'check', error: 'warning', info: 'sparkle' };

// A lost answer is retried with the same key and body, so the server applies the intent at most once.
const RETRY_DELAYS_MS = [400, 1200];
const TOAST_MS = 2600;
const TOAST_FADE_MS = 180;

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

export function createFeatures({ api, ApiError, newKey, getBoot, refresh, setStatus }) {
  const nav = document.getElementById('feature-nav');
  const layer = document.getElementById('feature-layer');
  const title = document.getElementById('feature-title');
  const body = document.getElementById('feature-body');
  const closeButton = document.getElementById('feature-close');
  const toasts = document.getElementById('toast-stack');
  const entries = new Map();
  let openId = null;
  let returnFocus = null;

  const host = {
    boot: () => getBoot(),
    refresh: (force = true) => refresh(force),
    setStatus,
    newKey,

    /** Short, non-blocking message; never the only place a result is shown. */
    toast(text, kind = 'info', iconId = null) {
      if (!toasts) {
        return;
      }
      while (toasts.children.length >= 2) {
        toasts.firstElementChild.remove();
      }
      const item = document.createElement('div');
      item.className = `toast toast-${kind}`;
      item.append(icon(iconId || TOAST_ICONS[kind] || 'sparkle', 'dr-icon'));
      const label = document.createElement('span');
      label.textContent = text;
      item.append(label);
      toasts.append(item);
      setTimeout(() => {
        item.classList.add('toast-out');
        setTimeout(() => item.remove(), TOAST_FADE_MS);
      }, TOAST_MS);
    },

    open,
    close,

    /**
     * Sends an intent with a new idempotency key and the current revision, retries a lost answer with the same key,
     * and reloads the bootstrap afterwards so every screen shows the committed state.
     */
    async intent(path, payload = {}) {
      const boot = getBoot();
      if (!boot) {
        throw new Error('The game state is not loaded yet.');
      }
      const key = newKey();
      const requestBody = { expectedRevision: boot.revision, ...payload };
      for (let attempt = 0; ; attempt++) {
        try {
          const result = await api.submit({ kind: 'meta', path, key, body: requestBody });
          await refresh(true);
          return result;
        } catch (error) {
          if (error instanceof ApiError && error.retryable && attempt < RETRY_DELAYS_MS.length) {
            await sleep(RETRY_DELAYS_MS[attempt]);
            continue;
          }
          if (error instanceof ApiError && (error.status === 409 || error.status === 422)) {
            await refresh(true);
          }
          throw error;
        }
      }
    },

    read: (path) => api.read(path),
  };

  for (const feature of FEATURES) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = `feature-tab feature-tab-${feature.id}`;
    button.dataset.feature = feature.id;
    button.dataset.tip = feature.tip || feature.title;
    button.hidden = true;
    const label = document.createElement('span');
    label.className = 'feature-tab-label';
    label.textContent = feature.title;
    const badge = document.createElement('span');
    badge.className = 'feature-badge';
    badge.hidden = true;
    button.append(label, badge);
    button.addEventListener('click', () => open(feature.id));
    nav.append(button);

    const container = document.createElement('div');
    container.className = `feature-screen feature-${feature.id}`;
    container.hidden = true;
    body.append(container);
    entries.set(feature.id, { feature, button, badge, container, mounted: false });
  }

  closeButton.addEventListener('click', close);
  layer.addEventListener('click', (event) => {
    if (event.target === layer) {
      close();
    }
  });
  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape' && openId) {
      close();
    }
  });

  function open(id) {
    const entry = entries.get(id);
    if (!entry || entry.button.hidden) {
      return;
    }
    returnFocus = document.activeElement;
    openId = id;
    for (const other of entries.values()) {
      other.container.hidden = other !== entry;
      other.button.classList.toggle('active', other === entry);
    }
    title.textContent = entry.feature.title;
    layer.dataset.feature = id;
    layer.hidden = false;
    const boot = getBoot();
    if (boot) {
      entry.feature.update(entry.container, boot, host);
    }
    if (typeof entry.feature.opened === 'function') {
      entry.feature.opened(entry.container, host);
    }
    closeButton.focus();
  }

  function close() {
    if (!openId) {
      return;
    }
    const entry = entries.get(openId);
    if (entry && typeof entry.feature.closed === 'function') {
      entry.feature.closed(entry.container, host);
    }
    openId = null;
    layer.hidden = true;
    delete layer.dataset.feature;
    for (const other of entries.values()) {
      other.button.classList.remove('active');
    }
    if (returnFocus && typeof returnFocus.focus === 'function') {
      returnFocus.focus();
    }
  }

  /** Called on every render with the committed bootstrap. */
  function update(boot) {
    let any = false;
    for (const entry of entries.values()) {
      const available = Boolean(boot && entry.feature.available(boot));
      entry.button.hidden = !available;
      any = any || available;
      if (!available) {
        if (openId === entry.feature.id) {
          close();
        }
        continue;
      }
      const badge = typeof entry.feature.badge === 'function' ? entry.feature.badge(boot) : null;
      entry.badge.hidden = !badge;
      entry.badge.textContent = badge ? String(badge) : '';
      if (!entry.mounted) {
        entry.feature.mount(entry.container, host);
        entry.mounted = true;
      }
      // Hidden screens are refreshed when they open.
      if (openId === entry.feature.id) {
        entry.feature.update(entry.container, boot, host);
      }
    }
    nav.hidden = !any;
  }

  return { update, host, isOpen: () => openId !== null, open };
}

/** Small DOM helper shared by the feature modules. */
export function el(tag, props = {}, children = []) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (key === 'class') {
      node.className = value;
    } else if (key === 'text') {
      node.textContent = value;
    } else if (key.startsWith('on') && typeof value === 'function') {
      node.addEventListener(key.slice(2).toLowerCase(), value);
    } else if (value === true) {
      node.setAttribute(key, '');
    } else if (value !== false && value !== null && value !== undefined) {
      node.setAttribute(key, String(value));
    }
  }
  for (const child of [].concat(children)) {
    if (child !== null && child !== undefined && child !== false) {
      node.append(child instanceof Node ? child : document.createTextNode(String(child)));
    }
  }
  return node;
}

export function formatNumber(value) {
  return Number(value || 0).toLocaleString('en-US');
}
