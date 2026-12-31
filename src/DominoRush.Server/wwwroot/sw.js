// Domino Rush service worker: an offline shell and a cache-first fast path for the versioned static
// assets. The server replaces VERSION with a build hash and adds the current ?v= fingerprint to every
// css/js/visual shell URL, so a release installs a fresh cache, the page shows an update toast, and
// activating deletes every older cache.
//
// Boundaries: never cache /api/ (player state), /auth/ (session and tokens) or /dev/ (sandbox). A
// navigation is cached only when it is the game shell, never an auth or error page.

const VERSION = 'v1';
const CACHE = `domino-rush-shell-${VERSION}`;
const CACHEABLE = ['/css/', '/js/', '/visual/', '/icons/'];
const EXCLUDED = ['/api/', '/auth/', '/dev/'];

const SHELL = [
  '/',
  '/index.html',
  '/offline.html',
  '/manifest.webmanifest',
  '/css/app.css',
  '/css/combos.css',
  '/css/progression.css',
  '/css/features.css',
  '/css/features/battle.css',
  '/css/features/daily.css',
  '/css/features/machine.css',
  '/css/features/empire.css',
  '/css/features/season.css',
  '/css/layout.css',
  '/css/theme-2.0.css',
  '/css/line.css',
  '/css/premium.css',
  '/css/offline.css',
  '/visual/theme.default.json',
  '/visual/ui/art.svg',
  '/visual/ui/merge-items.svg',
  '/js/app.js',
  '/js/api.js',
  '/js/pwa.js',
  '/js/offline.js',
  '/js/i18n.js',
  '/js/fonts.js',
  '/js/ui/art.js',
  '/js/features/registry.js',
  '/js/features/battle.js',
  '/js/features/machine.js',
  '/js/features/empire.js',
  '/js/features/empire-scene.js',
  '/js/features/season.js',
  '/js/features/daily.js',
  '/js/features/notifications.js',
  '/js/features/economy.js',
  '/js/features/side-games.js',
  '/js/line/line-mode.js',
  '/js/line/line-page.js',
  '/js/line/line-scene.js',
  '/js/line/tower-page.js',
  '/js/line/tower-scene.js',
  '/js/line/tower-scene-2d.js',
  '/js/line/gfx3d.js',
  '/js/line/attack-page.js',
  '/js/line/attack-scene.js',
  '/js/line/settings-page.js',
  '/js/line/rocco.js',
  '/visual/vendor/three.module.min.js',
  '/images/ui/icons.svg',
  '/images/merge/board.svg',
  '/js/presentation/camera.js',
  '/js/presentation/cues.js',
  '/js/presentation/director.js',
  '/js/presentation/effects.js',
  '/js/presentation/hud.js',
  '/js/presentation/particles.js',
  '/js/presentation/quality.js',
  '/js/presentation/scene.js',
  '/js/presentation/theme.js',
  '/js/render/canvas2d-renderer.js',
  '/js/render/contract.js',
  '/js/render/scenery.js',
  '/js/render/sequence-strip.js',
  '/js/render/sprites.js',
  '/js/render/symbols.js',
  '/js/render/webaudio-sound.js',
  '/js/render/webgl2-renderer.js',
  '/js/shared/color.js',
  '/js/shared/math.js',
  '/js/shared/particle-format.js',
  '/js/shared/projection.js',
  '/js/shared/vocabulary.js',
  '/js/ui/auto-place.js',
  '/js/ui/panel-sheets.js',
  '/js/ui/sequence-panel.js',
  '/js/ui/tooltip.js',
  '/icons/icon-192.png',
  '/icons/icon-512.png',
  '/icons/icon-maskable-512.png',
  '/icons/apple-touch-icon-180.png',
  '/icons/favicon.ico',
];

self.addEventListener('install', (event) => {
  event.waitUntil(
    caches
      .open(CACHE)
      // reload bypasses the HTTP cache: the shell is always the bytes the server has now.
      .then((cache) => cache.addAll(SHELL.map((url) => new Request(url, { cache: 'reload' }))))
      .then(() => self.skipWaiting()),
  );
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches
      .keys()
      .then((keys) => Promise.all(keys.filter((key) => key !== CACHE).map((key) => caches.delete(key))))
      .then(() => self.clients.claim()),
  );
});

self.addEventListener('message', (event) => {
  if (event.data && event.data.type === 'SKIP_WAITING') {
    self.skipWaiting();
  }
});

self.addEventListener('fetch', (event) => {
  const request = event.request;
  if (request.method !== 'GET') {
    return;
  }

  const url = new URL(request.url);
  if (url.origin !== self.location.origin || EXCLUDED.some((prefix) => url.pathname.startsWith(prefix))) {
    return;
  }

  if (request.mode === 'navigate') {
    event.respondWith(networkFirst(request));
    return;
  }

  if (!CACHEABLE.some((prefix) => url.pathname.startsWith(prefix))) {
    return;
  }

  // Modules import each other without ?v=, so after a release only the network has the matching file.
  event.respondWith(url.searchParams.has('v') ? cacheFirst(request) : networkFirstAsset(request));
});

async function networkFirst(request) {
  try {
    const response = await fetch(request);
    if (response.ok && isAppShell(request.url)) {
      const cache = await caches.open(CACHE);
      cache.put('/index.html', response.clone());
    }
    return response;
  } catch {
    const cache = await caches.open(CACHE);
    return (await cache.match('/index.html')) || (await cache.match('/offline.html'));
  }
}

function isAppShell(rawUrl) {
  const url = new URL(rawUrl);
  return url.pathname === '/' || url.pathname === '/index.html';
}

async function networkFirstAsset(request) {
  const cache = await caches.open(CACHE);
  try {
    const response = await fetch(request);
    if (response.ok && response.type === 'basic') {
      cache.put(request, response.clone());
    }
    return response;
  } catch (error) {
    const cached = await cache.match(request);
    if (cached) {
      return cached;
    }
    throw error;
  }
}

async function cacheFirst(request) {
  // The search string is part of the key: the ?v= fingerprint distinguishes builds, so a stale entry
  // can never answer a request for the current one.
  const cached = await caches.match(request);
  if (cached) {
    return cached;
  }

  const response = await fetch(request);
  if (response.ok && response.type === 'basic') {
    const cache = await caches.open(CACHE);
    cache.put(request, response.clone());
  }
  return response;
}


