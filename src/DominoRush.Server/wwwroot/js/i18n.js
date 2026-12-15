// The localization foundation (D-12, I18N-01): one catalogue, `{name}` interpolation, plural forms,
// an RTL-aware `dir` and a pseudo-locale that makes a missed translation visible. Strings are applied as
// text, never as HTML. The shipped catalogue is English; adding a locale is adding an object, and the
// pseudo-locale needs no translation at all.

const CATALOGS = {
  en: {
    'app.title': 'Domino Rush',
    'status.loading': 'Loading the board...',
    'status.noScript': 'Domino Rush needs JavaScript to play. Turn it on in this browser and reload the page; nothing is lost.',
    'status.signedOut.dev': 'Enter a player name above and press Play as.',
    'status.signedOut.oidc': 'Signing in with the configured identity provider...',
    'offline.title': 'You are offline',
    'offline.note': 'The board is saved on the server. Reconnect to keep stacking.',
    'offline.retry': 'Try again',
    'offline.reconnecting': 'Reconnecting...',
    'offline.online': 'You are back online.',
    'topple.label': 'TOPPLE!',
    'topple.stones.one': '{count} stone',
    'topple.stones.other': '{count} stones',
    'place.hint': 'HOLD = AUTO',
    'place.description': 'Press to place one stone. Hold to place automatically.',
    'place.descriptionAuto': 'Press to stop placing automatically.',
  },
  // A locale may start as a direction stub: unsupported keys fall back to English per key.
  ar: {},
};

const RTL = new Set(['ar', 'arc', 'ckb', 'fa', 'he', 'ks', 'ps', 'sd', 'ug', 'ur', 'yi']);
export const DEFAULT_LOCALE = 'en';
export const PSEUDO_LOCALE = 'en-x-pseudo';

let current = DEFAULT_LOCALE;

/** `EN-us` -> `en`; an unsupported tag falls back to English (never to an undefined catalogue). */
export function normalizeLocale(tag) {
  if (typeof tag !== 'string') {
    return DEFAULT_LOCALE;
  }

  const trimmed = tag.trim().toLowerCase().replaceAll('_', '-');
  if (trimmed === PSEUDO_LOCALE) {
    return PSEUDO_LOCALE;
  }

  const base = trimmed.split('-')[0];
  return CATALOGS[base] ? base : DEFAULT_LOCALE;
}

export function isRtl(tag) {
  return RTL.has(normalizeLocale(tag).split('-')[0]);
}

export function currentLocale() {
  return current;
}

/** Sets the locale and the document language/direction; returns the applied tag. */
export function setLocale(tag) {
  current = normalizeLocale(tag);
  if (typeof document !== 'undefined' && document.documentElement) {
    document.documentElement.lang = current === PSEUDO_LOCALE ? 'en-x-pseudo' : current;
    document.documentElement.dir = isRtl(current) ? 'rtl' : 'ltr';
  }
  return current;
}

/** `{name}` placeholders; an unknown key returns the key so a missing string is visible, not a crash. */
export function t(key, vars = {}, locale = current) {
  let text = lookup(key, locale);
  const values = vars || {};
  text = text.replace(/\{([a-zA-Z0-9_]+)\}/g, (whole, name) =>
    Object.prototype.hasOwnProperty.call(values, name) ? String(values[name]) : whole);
  return text;
}

/** Plural selection (`one`/`other` for English); a key without plural forms falls back to `t`. */
export function tn(key, count, vars = {}, locale = current) {
  const plural = lookupOptional(`${key}.other`, locale) ? `${key}.${count === 1 ? 'one' : 'other'}` : key;
  return t(plural, { ...vars, count }, locale);
}

/** Applies `data-i18n` text to a subtree. Values are text, so a catalogue can never inject markup. */
export function applyTranslations(root, locale = current) {
  if (!root || typeof root.querySelectorAll !== 'function') {
    return 0;
  }

  let applied = 0;
  for (const node of root.querySelectorAll('[data-i18n]')) {
    const key = node.getAttribute('data-i18n');
    if (!key) {
      continue;
    }

    node.textContent = t(key, {}, locale);
    applied++;
  }
  return applied;
}

function lookup(key, locale) {
  if (locale === PSEUDO_LOCALE) {
    return `[!! ${lookupOptional(key, DEFAULT_LOCALE) || key} !!]`;
  }

  return lookupOptional(key, locale) ?? lookupOptional(key, DEFAULT_LOCALE) ?? key;
}

function lookupOptional(key, locale) {
  const base = locale === PSEUDO_LOCALE ? DEFAULT_LOCALE : locale;
  const catalogue = CATALOGS[base];
  return catalogue && Object.prototype.hasOwnProperty.call(catalogue, key) ? catalogue[key] : undefined;
}





