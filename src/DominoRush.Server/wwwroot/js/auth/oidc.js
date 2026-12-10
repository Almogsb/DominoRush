// Browser OIDC authorization-code + PKCE client. The provider is configuration, never a secret: the
// client id, scopes and redirect are public. Tokens live in sessionStorage for this tab; a refresh token
// is used once when the API reports an expired access token.

const TOKEN_KEY = 'dominoRush.oidc.token';
const PENDING_KEY = 'dominoRush.oidc.pending';
const REFRESH_SKEW_MS = 60_000;

export function base64Url(bytes) {
  let binary = '';
  for (const byte of bytes) {
    binary += String.fromCharCode(byte);
  }
  return btoa(binary).replaceAll('+', '-').replaceAll('/', '_').replaceAll('=', '');
}

export function randomString(bytes = 32) {
  const value = new Uint8Array(bytes);
  crypto.getRandomValues(value);
  return base64Url(value);
}

export async function pkceChallenge(verifier) {
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(verifier));
  return base64Url(new Uint8Array(digest));
}

export function parseCallback(search) {
  const params = new URLSearchParams(search.startsWith('?') ? search : `?${search}`);
  return {
    code: params.get('code'),
    state: params.get('state'),
    error: params.get('error'),
    errorDescription: params.get('error_description'),
  };
}

export function buildAuthorizeUrl(config, request) {
  const url = new URL(config.authorizationEndpoint);
  const params = new URLSearchParams({
    response_type: 'code',
    client_id: config.clientId,
    redirect_uri: request.redirectUri,
    scope: (config.scopes ?? ['openid']).join(' '),
    state: request.state,
    nonce: request.nonce,
    code_challenge: request.challenge,
    code_challenge_method: 'S256',
  });
  url.search = params.toString();
  return url.toString();
}

export function absoluteRedirect(config, location) {
  return new URL(config.redirectUri, location.origin).toString();
}

export async function discover(config, fetchImpl = fetch) {
  if (config.authorizationEndpoint && config.tokenEndpoint) {
    return config;
  }
  if (!config.issuer) {
    throw new Error('The OIDC client has no issuer or explicit endpoints.');
  }
  const response = await fetchImpl(`${config.issuer.replace(/\/+$/, '')}/.well-known/openid-configuration`, { credentials: 'omit' });
  if (!response.ok) {
    throw new Error(`OIDC discovery failed with HTTP ${response.status}.`);
  }
  const metadata = await response.json();
  if (!metadata.authorization_endpoint || !metadata.token_endpoint) {
    throw new Error('OIDC discovery did not return the authorization and token endpoints.');
  }
  return { ...config, authorizationEndpoint: metadata.authorization_endpoint, tokenEndpoint: metadata.token_endpoint };
}

export async function begin(config, { storage = sessionStorage, location = window.location, fetchImpl = fetch } = {}) {
  const resolved = await discover(config, fetchImpl);
  const verifier = randomString(48);
  const state = randomString(24);
  const nonce = randomString(24);
  const redirectUri = absoluteRedirect(resolved, location);
  const challenge = await pkceChallenge(verifier);
  storage.setItem(PENDING_KEY, JSON.stringify({ state, verifier, nonce, redirectUri }));
  location.assign(buildAuthorizeUrl(resolved, { state, nonce, challenge, redirectUri }));
}

function saveTokens(payload, storage) {
  const expiresAt = Date.now() + Math.max(0, Number(payload.expires_in ?? 300)) * 1000;
  storage.setItem(TOKEN_KEY, JSON.stringify({
    accessToken: payload.access_token,
    refreshToken: payload.refresh_token ?? null,
    expiresAt,
  }));
}

export async function complete(config, { search = window.location.search, storage = sessionStorage, location = window.location, fetchImpl = fetch } = {}) {
  const callback = parseCallback(search);
  if (callback.error) {
    throw new Error(callback.errorDescription || callback.error);
  }
  const pending = JSON.parse(storage.getItem(PENDING_KEY) ?? 'null');
  if (!callback.code || !pending || callback.state !== pending.state) {
    throw new Error('The sign-in response is missing its code or state.');
  }
  const resolved = await discover(config, fetchImpl);
  const body = new URLSearchParams({
    grant_type: 'authorization_code',
    code: callback.code,
    redirect_uri: pending.redirectUri,
    client_id: resolved.clientId,
    code_verifier: pending.verifier,
  });
  const response = await fetchImpl(resolved.tokenEndpoint, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body,
    credentials: 'omit',
  });
  if (!response.ok) {
    throw new Error(`The token endpoint refused the code with HTTP ${response.status}.`);
  }
  saveTokens(await response.json(), storage);
  storage.removeItem(PENDING_KEY);
  location.replace('/');
}

export function savedToken(storage = sessionStorage) {
  try {
    const value = JSON.parse(storage.getItem(TOKEN_KEY) ?? 'null');
    return value && typeof value.accessToken === 'string' ? value : null;
  } catch {
    return null;
  }
}

export function signOut(storage = sessionStorage) {
  storage.removeItem(TOKEN_KEY);
  storage.removeItem(PENDING_KEY);
}

export async function currentToken({ forceRefresh = false } = {}) {
  const saved = savedToken();
  if (!saved) {
    return null;
  }
  if (!forceRefresh && saved.expiresAt - REFRESH_SKEW_MS > Date.now()) {
    return saved.accessToken;
  }
  if (!saved.refreshToken) {
    return forceRefresh ? null : saved.accessToken;
  }
  const config = await (await fetch('/auth/oidc.json', { credentials: 'omit' })).json();
  const resolved = await discover(config);
  const response = await fetch(resolved.tokenEndpoint, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      grant_type: 'refresh_token',
      refresh_token: saved.refreshToken,
      client_id: resolved.clientId,
    }),
    credentials: 'omit',
  });
  if (!response.ok) {
    signOut();
    return null;
  }
  saveTokens(await response.json(), sessionStorage);
  return savedToken()?.accessToken ?? null;
}

export async function tokenProvider(options) {
  return currentToken(options);
}
