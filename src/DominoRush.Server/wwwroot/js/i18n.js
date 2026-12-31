// The localization foundation (D-12, I18N-01): one catalogue, `{name}` interpolation, plural forms,
// an RTL-aware `dir` and a pseudo-locale that makes a missed translation visible. Strings are applied as
// text, never as HTML. The shipped catalogue is English; adding a locale is adding an object, and the
// pseudo-locale needs no translation at all.

const CATALOGS = {
  en: {
    'app.title': 'Domino Rush',
    'status.loading': 'Loading the board...',
    'boot.title': 'Domino Rush',
    'boot.loading': 'Loading the board...',
    'boot.retry': 'Try again',
    'boot.error': 'Could not load the game: {message}',
    'status.noScript': 'Domino Rush needs JavaScript to play. Turn it on in this browser and reload the page; nothing is lost.',
    'status.signedOut.dev': 'Enter a player name in the Pilot box, then press Play as.',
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
    // HUD
    'hud.coins': 'Coins',
    'hud.gems': 'Gems',
    'hud.charge': 'Charge',
    'hud.turns': 'Turns',
    // Dev
    'dev.title': 'DEV sandbox',
    'dev.note': 'Dev config and dev player only; the real game is untouched.',
    'dev.player': 'Player',
    'dev.playAs': 'Play as',
    'dev.hint': '1-32 letters, digits, - or _. Each name is its own player, remembered in this tab.',
    'dev.amount': 'Amount',
    'dev.addTurns': 'Add turns',
    'dev.placeN': 'Place N',
    'dev.refill': 'Refill turns',
    'dev.place10': '+10 stones',
    'dev.place50': '+50 stones',
    'dev.oddsParams': 'Odds and parameters',
    // Line
    'line.streak': 'Streak',
    'line.multiplier': 'Multiplier',
    'line.tokens': 'Tokens',
    'line.shields': 'Shields',
    'line.turns': 'Turns',
    'line.tower': 'Tower',
    'line.raid': 'Raid',
    'line.upgrades': 'Upgrades',
    'line.build': 'Build',
    'line.daily': 'Daily',
    'line.season': 'Season',
    'line.merge': 'Merge',
    'line.shop': 'Shop',
    'line.armed': 'ATTACK ARMED',
    // Strike
    'strike.label': 'STRIKE',
    'strike.hint': 'Press to strike the next stone. Hold to strike automatically.',
    'strike.multiplier': 'Bet multiplier x1',
    // FT
    'fte.title': 'Meet Rocco!',
    'fte.intro': 'Rocco is your line buddy. He will show you the first three taps.',
    'fte.next': 'Next',
    'fte.skip': 'Skip',
    // Rail
    'rail.level': 'Level',
    'rail.cards': 'Cards',
    'rail.perfect': 'Perfect',
    'rail.bonus': 'Bonus',
    'rail.settings': 'Settings',
    // Console
    'console.place': 'PLACE',
    'console.holdAuto': 'HOLD = AUTO',
    'console.placeDesc': 'Press to place one stone. Hold to place automatically.',
    'console.topple': 'TOPPLE',
    'console.retry': 'Retry',
    'console.dismiss': 'Dismiss',
    // Panels
    'panel.levelAndUpgrades': 'Level and upgrades',
    'panel.upgrade': 'Upgrade',
    'panel.perfectTopple': 'Perfect Topple',
    'panel.freezeBank': 'Freeze bank',
    'panel.legacyCards': 'Legacy cards',
    'panel.cardsHelp1': 'Cards work only in your slots.',
    'panel.cardsHelp2': 'Legacy stones (5+ stone TOPPLE) give cards.',
    'panel.cardsHelp3': 'Copies level a card up, without end.',
    'panel.slots': 'Slots',
    'panel.yourCards': 'Your cards',
    'panel.sequencePreview': 'Sequence preview',
    'panel.guaranteed': 'Guaranteed',
    'panel.possibleBonus': 'Possible bonus',
    'panel.sound': 'Sound effects',
    'panel.graphics': 'Graphics',
    'panel.qualityAuto': 'Auto',
    'panel.qualityHigh': 'High',
    'panel.qualityMedium': 'Medium',
    'panel.qualityLow': 'Low',
    'panel.animation': 'Animation',
    'panel.settingsNeverChange': 'Settings never change results.',
    // Dialogs
    'dialog.toppleSummary': 'Topple summary',
    'dialog.continue': 'Continue',
    // Sequence panel
    'sequence.allStones': 'All stones',
  },
  // A locale may start as a direction stub: unsupported keys fall back to English per key.
  ar: {
    'app.title': 'Domino Rush',
    'offline.title': 'أنت غير متصل',
    'offline.note': 'يتم حفظ اللوحة على الخادم. أعد الاتصال للحفاظ على التراكب.',
    'offline.retry': 'حاول مرة أخرى',
    'offline.reconnecting': 'إعادة الاتصال...',
    'offline.online': 'أنت متصل الآن',
    'topple.label': 'إسقاط!',
    'place.hint': 'الضغط لتثبيت',
    'strike.label': 'الضربة',
    'line.streak': 'الترا',
    'line.multiplier': 'المضاعف',
    'line.shields': 'الدروع',
    'line.tower': 'البرج',
    'line.raid': 'الحملة',
    'line.upgrades': 'التحسينات',
    'line.build': 'بناء',
    'line.daily': 'اليومي',
    'line.season': 'الموسم',
    'line.shop': 'المتجر',
    'rail.settings': 'الإعدادات',
    'console.place': 'وضع',
    'console.topple': 'الإسقاط',
  },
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





