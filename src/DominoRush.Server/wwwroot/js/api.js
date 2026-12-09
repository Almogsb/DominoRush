// Same-origin API client. Every user intent gets one idempotency key; a retry reuses the
// exact same key and body, so the server can never apply the intent twice.
//
// Identity (ADR-0013): the server resolves the player of every request itself. In the dev-users mode each request
// names its dev player in the X-Dev-User header (local pilots and load tests); in the jwt mode it carries an access
// token from a pluggable token provider. The local mode sends neither. Tokens live in memory only, never in storage.

const TIMEOUT_MS = 10000;
const DEV_USER_PATTERN = /^[a-z0-9_-]{1,32}$/;

let devUser = null;
let tokenProvider = null;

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

/**
 * jwt mode: `provider({ forceRefresh })` resolves to an access token of the approved identity provider, or null when
 * nobody is signed in. Signing in belongs to that provider's own approved client, which this build does not have.
 */
export function setTokenProvider(provider) {
  tokenProvider = typeof provider === 'function' ? provider : null;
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

async function request(method, path, body, idempotencyKey) {
  try {
    return await send(method, path, body, idempotencyKey, false);
  } catch (error) {
    // An expired token is refreshed once. The retry repeats the exact request (same key and body), so it is safe.
    if (error instanceof ApiError && error.status === 401 && tokenProvider && error.details && error.details.reason === 'expired') {
      return send(method, path, body, idempotencyKey, true);
    }
    throw error;
  }
}

async function identityHeaders(forceRefresh) {
  const headers = {};
  if (devUser) {
    headers['X-Dev-User'] = devUser;
  }
  if (tokenProvider) {
    let token = null;
    try {
      token = await tokenProvider({ forceRefresh });
    } catch {
      // No token: the server answers 401 and the page explains that sign-in is needed.
    }
    if (typeof token === 'string' && token.length > 0) {
      headers.Authorization = `Bearer ${token}`;
    }
  }
  return headers;
}

async function send(method, path, body, idempotencyKey, forceRefresh) {
  const headers = { Accept: 'application/json', ...(await identityHeaders(forceRefresh)) };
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
      throw new ApiError(response.status, 'IncompleteResponse', 'The local server response was incomplete.', true);
    }
    return data;
  } finally {
    clearTimeout(timer);
  }
}

function transportError(error) {
  const timedOut = error && error.name === 'AbortError';
  return new ApiError(0, timedOut ? 'Timeout' : 'NetworkError',
    timedOut ? 'The local server did not answer in time.' : 'The local server is unreachable.', true);
}

export const api = {
  bootstrap: () => request('GET', '/api/v1/bootstrap'),
  submit: (intent) => request(intent.method || 'POST', intent.path, intent.body, intent.key),
  replay: (runId) => request('GET', `/api/v1/topples/${encodeURIComponent(runId)}`),
  // Dev sandbox shortcuts (revision checked); only a server started with --dev maps them.
  dev: (path, body) => request('POST', path, body),
  // Read-only endpoints of the feature screens (attack log, season, leaderboard); the server picks the player.
  read: (path) => request('GET', path),
};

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
