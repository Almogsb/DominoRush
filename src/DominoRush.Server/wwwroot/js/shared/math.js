// @ts-check
// Deterministic math helpers shared by the presentation layer and the rendering adapters.
// Nothing here reads a clock or a global random source: visuals that need variation use a seeded
// stream, so a saved run replays with exactly the same look.

export const TAU = Math.PI * 2;
export const DEG = Math.PI / 180;

export function clamp(value, min, max) {
  return value < min ? min : value > max ? max : value;
}

export function clamp01(value) {
  return value < 0 ? 0 : value > 1 ? 1 : value;
}

export function lerp(a, b, t) {
  return a + (b - a) * t;
}

/** Frame-rate independent exponential approach towards a target; never overshoots. */
export function damp(current, target, stiffness, dtSeconds) {
  return target + (current - target) * Math.exp(-stiffness * dtSeconds);
}

export const ease = Object.freeze({
  linear: (t) => t,
  inQuad: (t) => t * t,
  outQuad: (t) => t * (2 - t),
  inOutQuad: (t) => (t < 0.5 ? 2 * t * t : -1 + (4 - 2 * t) * t),
  inCubic: (t) => t * t * t,
  outCubic: (t) => {
    const u = t - 1;
    return u * u * u + 1;
  },
  inOutCubic: (t) => (t < 0.5 ? 4 * t * t * t : 1 + 4 * (t - 1) * (t - 1) * (t - 1)),
  inSine: (t) => 1 - Math.cos((t * Math.PI) / 2),
  outSine: (t) => Math.sin((t * Math.PI) / 2),
  outBack: (t) => {
    const s = 1.70158;
    const u = t - 1;
    return u * u * ((s + 1) * u + s) + 1;
  },
});

/** Damped oscillation for squash and settle: 0 at both ends, strongest near the start. */
export function settle(t, frequency = 3, decay = 5) {
  if (t <= 0 || t >= 1) {
    return 0;
  }
  return Math.sin(t * Math.PI * frequency) * Math.exp(-decay * t);
}

/** FNV-1a 32-bit hash; derives stable visual seeds from run and stone ids. */
export function hashString(text) {
  let hash = 0x811c9dc5;
  for (let i = 0; i < text.length; i += 1) {
    hash ^= text.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193);
  }
  return hash >>> 0;
}

/** Seeded mulberry32 stream. Purely cosmetic: it never decides anything about the game. */
export function createRng(seed) {
  let state = seed >>> 0;
  const next = () => {
    state = (state + 0x6d2b79f5) >>> 0;
    let t = state;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
  return {
    next,
    range: (min, max) => min + (max - min) * next(),
    int: (min, maxInclusive) => min + Math.floor(next() * (maxInclusive - min + 1)),
    pick: (items) => items[Math.floor(next() * items.length) % items.length],
    sign: () => (next() < 0.5 ? -1 : 1),
  };
}

/** Smooth deterministic pseudo-noise in [-1, 1] for shakes and flicker. */
export function wobble(t, seed = 0) {
  return Math.sin(t * 1.7 + seed) * 0.5 + Math.sin(t * 3.1 + seed * 1.3) * 0.3 + Math.sin(t * 5.3 + seed * 2.1) * 0.2;
}
