// Same-origin API client. Every user intent gets one idempotency key; a retry reuses the
// exact same key and body, so the server can never apply the intent twice.
//
// Identity (ADR-0013, ADR-0035): the server resolves the player of every request itself. The dev-users mode names
// its dev player in X-Dev-User (local pilots and load tests). The oidc mode authenticates with the HttpOnly session
// cookie the browser sends automatically; a mutating request adds the readable CSRF cookie as X-CSRF-Token. No token
// ever lives in JavaScript.

const TIMEOUT_MS = 10000;
const DEV_USER_PATTERN = /^[a-z0-9_-]{1,32}$/;

let devUser = null;

/** A dev player name as the server stores it: 1-32 lower-case letters, digits, '-' or '_'. */
export function isValidDevUser(name) {
  return typeof name === 'string' && DEV_USER_PATTERN.test(name);
}

/** dev-users mode: every request names this dev player; null stops sending the header. */
export function setDevUser(name) {
  if (name !== null && !isValidDevUser(name)) {
    throw new TypeError('A dev player name is 1-32 lower-case letters, digits, "-" or "_".');
  }
  devUser = name;
}

export class ApiError extends Error {
  constructor(status, code, message, retryable, details) {
    super(message);
    this.status = status;
    this.code = code;
    this.retryable = retryable;
    this.details = details ?? null;
  }
}

export function newIdempotencyKey() {
  if (typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
}

/** The readable CSRF cookie is the second half of the double submit (ADR-0035). */
function csrfToken() {
  const match = document.cookie.match(/(?:^|;\s*)dr_csrf=([^;]+)/);
  return match ? decodeURIComponent(match[1]) : null;
}

function identityHeaders(method) {
  const headers = {};
  if (devUser) {
    headers['X-Dev-User'] = devUser;
  }
  if (method !== 'GET' && method !== 'HEAD') {
    const token = csrfToken();
    if (token) {
      headers['X-CSRF-Token'] = token;
    }
  }
  return headers;
}

async function request(method, path, body, idempotencyKey) {
  const headers = { Accept: 'application/json', ...identityHeaders(method) };
  const controller = new AbortController();
  // The timeout covers the whole exchange, including reading the body, so no wait is unbounded.
  const timer = setTimeout(() => controller.abort(), TIMEOUT_MS);
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }
  if (idempotencyKey) {
    headers['Idempotency-Key'] = idempotencyKey;
  }

  try {
    let response;
    try {
      response = await fetch(path, {
        method,
        headers,
        body: body === undefined ? undefined : JSON.stringify(body),
        cache: 'no-store',
        credentials: 'same-origin',
        signal: controller.signal,
      });
    } catch (error) {
      throw transportError(error);
    }

    let data = null;
    let complete = true;
    try {
      data = await response.json();
    } catch (error) {
      if (error && error.name === 'AbortError') {
        throw transportError(error);
      }
      complete = false;
    }

    if (!response.ok) {
      const error = (data && data.error) || {};
      // 429 (rate limited) was refused before the handler ran, so resending the same request later is safe.
      throw new ApiError(response.status, error.code || 'HttpError', error.message || `HTTP ${response.status}`,
        response.status >= 500 || response.status === 429, error.details);
    }
    if (!complete || data === null) {
      // The intent may already be committed, so only a retry with the same key is safe.
      throw new ApiError(response.status, 'IncompleteResponse', 'The server response was incomplete.', true);
    }
    return data;
  } finally {
    clearTimeout(timer);
  }
}

function transportError(error) {
  const timedOut = error && error.name === 'AbortError';
  return new ApiError(0, timedOut ? 'Timeout' : 'NetworkError',
    timedOut ? 'The server did not answer in time.' : 'The server is unreachable.', true);
}

export const api = {
  bootstrap: () => request('GET', '/api/v1/bootstrap'),
  submit: (intent) => request(intent.method || 'POST', intent.path, intent.body, intent.key),
  submitWithRetry: (intent) => submitWithRetry(api, intent),
  // Dev sandbox shortcuts (revision checked); only a server started with --dev maps them.
  dev: (path, body) => request('POST', path, body),
  // Read-only endpoints of the feature screens (attack log, season, leaderboard); the server picks the player.
  read: (path) => request('GET', path),
};

const RETRY_DELAYS_MS = [400, 1200];
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

/** Sends one intent; a lost answer is resent with the same key and body, so the server applies it at most once. */
export async function submitWithRetry(client, intent, wait = sleep) {
  for (let attempt = 0; ; attempt++) {
    try {
      return await client.submit(intent);
    } catch (error) {
      if (!(error instanceof ApiError) || !error.retryable || attempt >= RETRY_DELAYS_MS.length) {
        throw error;
      }
      await wait(RETRY_DELAYS_MS[attempt]);
    }
  }
}

export function placeIntent(expectedRevision) {
  return { kind: 'place', path: '/api/v1/place', key: newIdempotencyKey(), body: { expectedRevision } };
}

export function toppleIntent(expectedRevision, sequenceId, animationMode) {
  return { kind: 'topple', path: '/api/v1/topple', key: newIdempotencyKey(), body: { expectedRevision, sequenceId, animationMode } };
}

/** Phase 4: spend Charge on one capacity upgrade. */
export function upgradeIntent(expectedRevision) {
  return { kind: 'upgrade', path: '/api/v1/upgrades/capacity', key: newIdempotencyKey(), body: { expectedRevision } };
}

/** Phase 4: the whole new Legacy loadout; allowed only while the active sequence is empty. */
export function loadoutIntent(expectedRevision, items) {
  return { kind: 'loadout', method: 'PUT', path: '/api/v1/legacy-loadout', key: newIdempotencyKey(), body: { expectedRevision, items: [...items] } };
}

// Domino Rush 2.0: the endless line and the attack side game. The client sends intents only.

/** One STRIKE: the server draws one tile per bet step, resolves its reactions and advances the line. */
export function lineKnockIntent(expectedRevision, bet = 1) {
  return { kind: 'line-knock', path: '/api/v1/line/knock', key: newIdempotencyKey(), body: { expectedRevision, bet } };
}

/** Start an attack against a real rival and one of its visible tower zones. */
export function attackStartIntent(expectedRevision, targetId, zoneId, revengeOf) {
  const body = { expectedRevision };
  if (targetId) {
    body.targetId = targetId;
  }
  if (zoneId) {
    body.zoneId = zoneId;
  }
  if (revengeOf) {
    body.revengeOf = revengeOf;
  }
  return { kind: 'attack-start', path: '/api/v1/attack/start', key: newIdempotencyKey(), body };
}

/** Submit the attack's elapsed tap (ms); the server judges the zone. */
export function attackSubmitIntent(expectedRevision, sessionId, tapMs) {
  return { kind: 'attack-submit', path: '/api/v1/attack/submit', key: newIdempotencyKey(), body: { expectedRevision, sessionId, tapMs } };
}

export function towerUpgradeIntent(expectedRevision, zoneId) {
  return { kind: 'tower-upgrade', path: '/api/v1/tower/upgrade', key: newIdempotencyKey(), body: { expectedRevision, zoneId } };
}

export function towerRepairIntent(expectedRevision, zoneId) {
  return { kind: 'tower-repair', path: '/api/v1/tower/repair', key: newIdempotencyKey(), body: { expectedRevision, zoneId } };
}

export function towerCollectIntent(expectedRevision) {
  return { kind: 'tower-collect', path: '/api/v1/tower/collect', key: newIdempotencyKey(), body: { expectedRevision } };
}
