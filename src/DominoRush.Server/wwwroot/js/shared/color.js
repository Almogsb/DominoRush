// @ts-check
// Color helpers for theme colors. Results are cached because Canvas 2D takes colors as strings and
// the renderer asks for the same few shades every frame.

const HEX = /^#(?:[0-9a-f]{3}|[0-9a-f]{6})$/i;
const rgbCache = new Map();
const stringCache = new Map();
const MAX_CACHE = 4096;

export function isHexColor(value) {
  return typeof value === 'string' && HEX.test(value);
}

export function parseHex(hex) {
  let cached = rgbCache.get(hex);
  if (cached) {
    return cached;
  }
  let text = isHexColor(hex) ? hex.slice(1) : 'ffffff';
  if (text.length === 3) {
    text = text[0] + text[0] + text[1] + text[1] + text[2] + text[2];
  }
  cached = Object.freeze({
    r: parseInt(text.slice(0, 2), 16),
    g: parseInt(text.slice(2, 4), 16),
    b: parseInt(text.slice(4, 6), 16),
  });
  if (rgbCache.size > MAX_CACHE) {
    rgbCache.clear();
  }
  rgbCache.set(hex, cached);
  return cached;
}

function toHex(r, g, b) {
  const part = (v) => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, '0');
  return `#${part(r)}${part(g)}${part(b)}`;
}

function remember(key, make) {
  let value = stringCache.get(key);
  if (value === undefined) {
    if (stringCache.size > MAX_CACHE) {
      stringCache.clear();
    }
    value = make();
    stringCache.set(key, value);
  }
  return value;
}

/** rgba() string; alpha is quantized to 1/64 steps so the cache stays small. */
export function rgba(hex, alpha) {
  const a = Math.max(0, Math.min(64, Math.round(alpha * 64)));
  return remember(`${hex}|${a}`, () => {
    const c = parseHex(hex);
    return `rgba(${c.r},${c.g},${c.b},${(a / 64).toFixed(3)})`;
  });
}

/** amount in [-1, 1]: negative darkens towards black, positive lightens towards white. */
export function shade(hex, amount) {
  const q = Math.round(Math.max(-1, Math.min(1, amount)) * 32);
  return remember(`s${hex}|${q}`, () => {
    const c = parseHex(hex);
    const t = q / 32;
    return t >= 0
      ? toHex(c.r + (255 - c.r) * t, c.g + (255 - c.g) * t, c.b + (255 - c.b) * t)
      : toHex(c.r * (1 + t), c.g * (1 + t), c.b * (1 + t));
  });
}

export function mix(hexA, hexB, t) {
  const q = Math.round(Math.max(0, Math.min(1, t)) * 32);
  return remember(`m${hexA}|${hexB}|${q}`, () => {
    const a = parseHex(hexA);
    const b = parseHex(hexB);
    const k = q / 32;
    return toHex(a.r + (b.r - a.r) * k, a.g + (b.g - a.g) * k, a.b + (b.b - a.b) * k);
  });
}

/** Hue in degrees, quantized to 10 degree steps for the cache. */
export function hue(degrees, saturation = 90, lightness = 62) {
  const h = (((Math.round(degrees / 10) * 10) % 360) + 360) % 360;
  return remember(`h${h}|${saturation}|${lightness}`, () => `hsl(${h} ${saturation}% ${lightness}%)`);
}

/** HSL (degrees, percent, percent) to a #rrggbb color. */
export function hslHex(degrees, saturation, lightness) {
  const h = ((degrees % 360) + 360) % 360;
  const s = Math.max(0, Math.min(100, saturation)) / 100;
  const l = Math.max(0, Math.min(100, lightness)) / 100;
  const c = (1 - Math.abs(2 * l - 1)) * s;
  const x = c * (1 - Math.abs(((h / 60) % 2) - 1));
  const m = l - c / 2;
  const [r, g, b] = h < 60 ? [c, x, 0] : h < 120 ? [x, c, 0] : h < 180 ? [0, c, x] : h < 240 ? [0, x, c] : h < 300 ? [x, 0, c] : [c, 0, x];
  return toHex((r + m) * 255, (g + m) * 255, (b + m) * 255);
}
