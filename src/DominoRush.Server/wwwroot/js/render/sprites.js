// Offscreen sprite cache for the Canvas 2D adapter: stone faces, particles, glows and shadows are
// rendered once and then drawn as images, which keeps per-frame work to a few drawImage calls.

import { drawIcon, drawSymbol, roundedRect, star } from './symbols.js';
import { hslHex, mix, rgba, shade } from '../shared/color.js';
import { TAU, createRng, hashString } from '../shared/math.js';

export function makeCanvas(width, height) {
  const w = Math.max(1, Math.ceil(width));
  const h = Math.max(1, Math.ceil(height));
  if (typeof OffscreenCanvas === 'function') {
    return new OffscreenCanvas(w, h);
  }
  const canvas = document.createElement('canvas');
  canvas.width = w;
  canvas.height = h;
  return canvas;
}

export class SpriteCache {
  constructor(limit = 400) {
    this.map = new Map();
    this.limit = limit;
  }

  get(key, width, height, draw) {
    let canvas = this.map.get(key);
    if (canvas) {
      this.map.delete(key);
      this.map.set(key, canvas);
      return canvas;
    }
    canvas = makeCanvas(width, height);
    draw(canvas.getContext('2d'), canvas.width, canvas.height);
    this.map.set(key, canvas);
    if (this.map.size > this.limit) {
      this.map.delete(this.map.keys().next().value);
    }
    return canvas;
  }

  clear() {
    this.map.clear();
  }
}

const BUCKETS = [8, 16, 32, 64, 128];

export function bucket(px) {
  for (const size of BUCKETS) {
    if (px <= size) {
      return size;
    }
  }
  return 128;
}

export function particleSprite(cache, shape, color, px) {
  const size = bucket(px);
  return cache.get(`p|${shape}|${color}|${size}`, size, size, (ctx, w) => {
    const r = w / 2;
    ctx.translate(r, r);
    switch (shape) {
      case 'spark': {
        ctx.scale(1, 0.34);
        const g = ctx.createRadialGradient(0, 0, 0, 0, 0, r);
        g.addColorStop(0, '#ffffff');
        g.addColorStop(0.25, color);
        g.addColorStop(1, rgba(color, 0));
        ctx.fillStyle = g;
        ctx.beginPath();
        ctx.arc(0, 0, r, 0, TAU);
        ctx.fill();
        break;
      }
      case 'star': {
        // Sparkle: soft halo, a long thin cross flare and a bright four-point core.
        const g = ctx.createRadialGradient(0, 0, 0, 0, 0, r);
        g.addColorStop(0, rgba(color, 0.7));
        g.addColorStop(0.35, rgba(color, 0.22));
        g.addColorStop(1, rgba(color, 0));
        ctx.fillStyle = g;
        ctx.fillRect(-r, -r, w, w);
        ctx.fillStyle = mix(color, '#ffffff', 0.45);
        star(ctx, 4, r * 0.98, r * 0.07, 0);
        ctx.fill();
        ctx.fillStyle = mix(color, '#ffffff', 0.75);
        star(ctx, 4, r * 0.5, r * 0.12, Math.PI / 4);
        ctx.fill();
        ctx.fillStyle = '#ffffff';
        ctx.beginPath();
        ctx.arc(0, 0, r * 0.14, 0, TAU);
        ctx.fill();
        break;
      }
      case 'ember': {
        const g = ctx.createRadialGradient(0, 0, 0, 0, 0, r);
        g.addColorStop(0, '#ffffff');
        g.addColorStop(0.2, mix(color, '#ffffff', 0.4));
        g.addColorStop(0.5, rgba(color, 0.7));
        g.addColorStop(1, rgba(color, 0));
        ctx.fillStyle = g;
        ctx.beginPath();
        ctx.arc(0, 0, r, 0, TAU);
        ctx.fill();
        break;
      }
      case 'shard': {
        // Gem shard: two facets (light and dark) with a bright edge, so it reads as cut crystal.
        ctx.fillStyle = mix(color, '#ffffff', 0.35);
        ctx.beginPath();
        ctx.moveTo(0, -r * 0.95);
        ctx.lineTo(r * 0.55, r * 0.6);
        ctx.lineTo(r * 0.02, r * 0.68);
        ctx.closePath();
        ctx.fill();
        ctx.fillStyle = shade(color, -0.3);
        ctx.beginPath();
        ctx.moveTo(0, -r * 0.95);
        ctx.lineTo(r * 0.02, r * 0.68);
        ctx.lineTo(-r * 0.5, r * 0.75);
        ctx.closePath();
        ctx.fill();
        ctx.strokeStyle = 'rgba(255,255,255,0.85)';
        ctx.lineWidth = Math.max(0.5, w * 0.04);
        ctx.beginPath();
        ctx.moveTo(0, -r * 0.95);
        ctx.lineTo(r * 0.55, r * 0.6);
        ctx.stroke();
        break;
      }
      case 'coin':
        drawCoinFace(ctx, w * 0.92, color);
        break;
      case 'gem':
        drawIcon(ctx, shape, w * 0.92, color);
        break;
      case 'flake':
        ctx.strokeStyle = color;
        ctx.lineWidth = Math.max(1, w * 0.08);
        ctx.lineCap = 'round';
        for (let i = 0; i < 6; i += 1) {
          ctx.save();
          ctx.rotate((i * TAU) / 6);
          ctx.beginPath();
          ctx.moveTo(0, 0);
          ctx.lineTo(0, -r * 0.9);
          ctx.moveTo(0, -r * 0.5);
          ctx.lineTo(-r * 0.22, -r * 0.72);
          ctx.moveTo(0, -r * 0.5);
          ctx.lineTo(r * 0.22, -r * 0.72);
          ctx.stroke();
          ctx.restore();
        }
        break;
      case 'confetti':
        ctx.fillStyle = color;
        ctx.fillRect(-r, -r * 0.55, w, r * 1.1);
        ctx.fillStyle = 'rgba(255,255,255,0.35)';
        ctx.fillRect(-r, -r * 0.55, w, r * 0.3);
        break;
      case 'dust':
      case 'smoke': {
        const g = ctx.createRadialGradient(0, 0, 0, 0, 0, r);
        g.addColorStop(0, rgba(color, shape === 'smoke' ? 0.5 : 0.6));
        g.addColorStop(1, rgba(color, 0));
        ctx.fillStyle = g;
        ctx.beginPath();
        ctx.arc(0, 0, r, 0, TAU);
        ctx.fill();
        break;
      }
      default: {
        const g = ctx.createRadialGradient(0, 0, 0, 0, 0, r);
        g.addColorStop(0, mix(color, '#ffffff', 0.5));
        g.addColorStop(0.35, color);
        g.addColorStop(1, rgba(color, 0));
        ctx.fillStyle = g;
        ctx.beginPath();
        ctx.arc(0, 0, r, 0, TAU);
        ctx.fill();
      }
    }
  });
}

export function glowSprite(cache, color) {
  return cache.get(`g|${color}`, 128, 128, (ctx, w) => {
    const r = w / 2;
    const g = ctx.createRadialGradient(r, r, 0, r, r, r);
    g.addColorStop(0, rgba(color, 0.9));
    g.addColorStop(0.3, rgba(color, 0.4));
    g.addColorStop(1, rgba(color, 0));
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, w, w);
  });
}

export function shadowSprite(cache, color = '#080418') {
  return cache.get(`shadow|${color}`, 64, 64, (ctx, w) => {
    const r = w / 2;
    const g = ctx.createRadialGradient(r, r, 0, r, r, r);
    g.addColorStop(0, rgba(color, 0.6));
    g.addColorStop(0.6, rgba(color, 0.25));
    g.addColorStop(1, rgba(color, 0));
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, w, w);
  });
}

/** Ambient occlusion where a stone touches the track: a dark core with a short, soft falloff. */
export function aoSprite(cache, color = '#080418') {
  return cache.get(`ao|${color}`, 64, 64, (ctx, w) => {
    const r = w / 2;
    const g = ctx.createRadialGradient(r, r, 0, r, r, r);
    g.addColorStop(0, rgba(shade(color, -0.5), 0.85));
    g.addColorStop(0.5, rgba(shade(color, -0.5), 0.7));
    g.addColorStop(0.78, rgba(color, 0.25));
    g.addColorStop(1, rgba(color, 0));
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, w, w);
  });
}

/** Procedural cartoon cloud: overlapping puffs on a flat base, shaded towards the bottom. */
export function cloudSprite(cache, variant, color, shadeColor) {
  return cache.get(`cloud|${variant}|${color}|${shadeColor}`, 256, 120, (ctx, w, h) => {
    const rng = createRng(101 + variant * 7);
    const count = 5 + (variant % 3);
    const body = ctx.createLinearGradient(0, h * 0.2, 0, h * 0.9);
    body.addColorStop(0, color);
    body.addColorStop(0.55, color);
    body.addColorStop(1, shadeColor);
    ctx.fillStyle = body;
    ctx.beginPath();
    for (let i = 0; i < count; i += 1) {
      const t = (i + 0.5) / count;
      const r = h * (0.2 + 0.14 * Math.sin(t * Math.PI) + rng.range(0, 0.04));
      const x = w * (0.2 + 0.6 * t) + rng.range(-5, 5);
      const y = h * 0.62 - r * 0.3 + rng.range(-3, 3);
      ctx.moveTo(x + r, y);
      ctx.arc(x, y, r, 0, TAU);
    }
    ctx.fill();
    roundedRect(ctx, w * 0.12, h * 0.56, w * 0.76, h * 0.28, h * 0.14);
    ctx.fill();
  });
}

export function iconSprite(cache, icon, color, px) {
  const size = bucket(px * 1.15);
  return cache.get(`i|${icon}|${color}|${size}`, size, size, (ctx, w) => {
    ctx.translate(w / 2, w / 2);
    drawIcon(ctx, icon, w * 0.9, color);
  });
}

/** Round badge with a white symbol: the emblem of an ATTACK charge or a SHIELD gain. */
export function emblemSprite(cache, icon, color, px) {
  const size = bucket(px * 1.1);
  return cache.get(`emblem|${icon}|${color}|${size}`, size, size, (ctx, w) => {
    const r = w * 0.44;
    ctx.translate(w / 2, w / 2);
    const g = ctx.createRadialGradient(-r * 0.3, -r * 0.35, r * 0.1, 0, 0, r);
    g.addColorStop(0, mix(color, '#ffffff', 0.35));
    g.addColorStop(0.6, color);
    g.addColorStop(1, shade(color, -0.45));
    ctx.fillStyle = g;
    ctx.beginPath();
    ctx.arc(0, 0, r, 0, TAU);
    ctx.fill();
    ctx.lineWidth = w * 0.06;
    ctx.strokeStyle = '#ffffff';
    ctx.stroke();
    ctx.lineWidth = w * 0.025;
    ctx.strokeStyle = shade(color, -0.65);
    ctx.beginPath();
    ctx.arc(0, 0, r + w * 0.035, 0, TAU);
    ctx.stroke();
    drawSymbol(ctx, icon, r * 1.45, '#ffffff', shade(color, -0.55));
    ctx.fillStyle = 'rgba(255,255,255,0.35)';
    ctx.beginPath();
    ctx.ellipse(-r * 0.32, -r * 0.5, r * 0.36, r * 0.16, -0.5, 0, TAU);
    ctx.fill();
  });
}

/** Reward coin seen face on: raised rim, embossed star and a diagonal shine. */
function drawCoinFace(ctx, size, color) {
  const r = size * 0.48;
  const rim = ctx.createLinearGradient(-r, -r, r, r);
  rim.addColorStop(0, shade(color, 0.55));
  rim.addColorStop(0.5, color);
  rim.addColorStop(1, shade(color, -0.45));
  ctx.fillStyle = rim;
  ctx.beginPath();
  ctx.arc(0, 0, r, 0, TAU);
  ctx.fill();
  const face = ctx.createRadialGradient(-r * 0.3, -r * 0.35, r * 0.05, 0, 0, r * 0.8);
  face.addColorStop(0, '#fffbe6');
  face.addColorStop(0.4, shade(color, 0.12));
  face.addColorStop(1, shade(color, -0.28));
  ctx.fillStyle = face;
  ctx.beginPath();
  ctx.arc(0, 0, r * 0.78, 0, TAU);
  ctx.fill();
  ctx.save();
  ctx.translate(r * 0.03, r * 0.06);
  ctx.fillStyle = shade(color, -0.45);
  star(ctx, 5, r * 0.44, r * 0.19);
  ctx.fill();
  ctx.restore();
  ctx.fillStyle = shade(color, 0.4);
  star(ctx, 5, r * 0.44, r * 0.19);
  ctx.fill();
  ctx.lineWidth = Math.max(0.6, size * 0.05);
  ctx.strokeStyle = shade(color, -0.6);
  ctx.beginPath();
  ctx.arc(0, 0, r, 0, TAU);
  ctx.stroke();
  ctx.save();
  ctx.beginPath();
  ctx.arc(0, 0, r * 0.78, 0, TAU);
  ctx.clip();
  ctx.rotate(-0.6);
  ctx.fillStyle = 'rgba(255,255,255,0.55)';
  ctx.fillRect(-r, -r * 0.6, r * 2, r * 0.17);
  ctx.fillRect(-r, -r * 0.34, r * 2, r * 0.06);
  ctx.restore();
}

/** Edge of a spinning coin: the thin milled rim seen when the coin turns side on. */
export function coinEdgeSprite(cache, color) {
  return cache.get(`coinEdge|${color}`, 16, 64, (ctx, w, h) => {
    const g = ctx.createLinearGradient(0, 0, w, 0);
    g.addColorStop(0, shade(color, -0.5));
    g.addColorStop(0.45, shade(color, 0.45));
    g.addColorStop(1, shade(color, -0.35));
    ctx.fillStyle = g;
    roundedRect(ctx, 1, 1, w - 2, h - 2, (w - 2) / 2);
    ctx.fill();
    ctx.fillStyle = rgba(shade(color, -0.6), 0.5);
    for (let y = 6; y < h - 6; y += 5) {
      ctx.fillRect(2, y, w - 4, 1.5);
    }
  });
}

/**
 * Soft diagonal highlight band, twice as wide as tall. A stone face draws a square window of it
 * whose offset follows the light, so the gloss slides across the face as the stone turns.
 */
export function glossSprite(cache) {
  return cache.get('gloss', 256, 128, (ctx, w, h) => {
    ctx.setTransform(1, 0, -0.45, 1, h * 0.225, 0);
    const g = ctx.createLinearGradient(w * 0.5 - 70, 0, w * 0.5 + 70, 0);
    g.addColorStop(0, 'rgba(255,255,255,0)');
    g.addColorStop(0.32, 'rgba(255,255,255,0.05)');
    g.addColorStop(0.44, 'rgba(255,255,255,0.75)');
    g.addColorStop(0.52, 'rgba(255,255,255,0.35)');
    g.addColorStop(0.6, 'rgba(255,255,255,0.04)');
    g.addColorStop(0.7, 'rgba(255,255,255,0.3)');
    g.addColorStop(0.74, 'rgba(255,255,255,0.02)');
    g.addColorStop(1, 'rgba(255,255,255,0)');
    ctx.fillStyle = g;
    ctx.fillRect(-w, 0, w * 3, h);
  });
}

// ---- Stone faces ---------------------------------------------------------------------------

function finish(ctx, m, w, h, rng) {
  switch (m.finish) {
    case 'metal':
      for (const [y, a] of [[0.18, 0.4], [0.58, 0.22]]) {
        const g = ctx.createLinearGradient(0, h * y, 0, h * (y + 0.16));
        g.addColorStop(0, rgba(m.rim, 0));
        g.addColorStop(0.5, rgba(m.rim, a));
        g.addColorStop(1, rgba(m.rim, 0));
        ctx.fillStyle = g;
        ctx.beginPath();
        ctx.moveTo(0, h * (y + 0.06));
        ctx.lineTo(w, h * y);
        ctx.lineTo(w, h * (y + 0.12));
        ctx.lineTo(0, h * (y + 0.18));
        ctx.closePath();
        ctx.fill();
      }
      break;
    case 'crystal': {
      const cx = w / 2;
      const cy = h / 2;
      const points = [[0, 0], [w, 0], [w, h * 0.5], [w, h], [0, h], [0, h * 0.5]];
      for (let i = 0; i < points.length; i += 1) {
        const [ax, ay] = points[i];
        const [bx, by] = points[(i + 1) % points.length];
        ctx.fillStyle = i % 2 === 0 ? 'rgba(255,255,255,0.16)' : 'rgba(0,0,0,0.1)';
        ctx.beginPath();
        ctx.moveTo(cx, cy);
        ctx.lineTo(ax, ay);
        ctx.lineTo(bx, by);
        ctx.closePath();
        ctx.fill();
      }
      const glint = ctx.createRadialGradient(w * 0.25, h * 0.12, 0, w * 0.25, h * 0.12, w * 0.5);
      glint.addColorStop(0, 'rgba(255,255,255,0.7)');
      glint.addColorStop(1, 'rgba(255,255,255,0)');
      ctx.fillStyle = glint;
      ctx.fillRect(0, 0, w, h);
      // Coloured refractions: pastel prisms where light splits inside the crystal.
      for (const [hueDeg, x, y] of [[320, 0.72, 0.3], [190, 0.25, 0.62], [55, 0.66, 0.82]]) {
        ctx.fillStyle = rgba(hslHex(hueDeg, 95, 75), 0.32);
        ctx.beginPath();
        ctx.moveTo(w * x, h * (y - 0.1));
        ctx.lineTo(w * (x + 0.16), h * (y + 0.04));
        ctx.lineTo(w * (x - 0.1), h * (y + 0.08));
        ctx.closePath();
        ctx.fill();
      }
      break;
    }
    case 'ice': {
      const g = ctx.createLinearGradient(0, 0, 0, h);
      g.addColorStop(0, 'rgba(255,255,255,0.45)');
      g.addColorStop(0.5, 'rgba(255,255,255,0.05)');
      g.addColorStop(1, 'rgba(255,255,255,0.2)');
      ctx.fillStyle = g;
      ctx.fillRect(0, 0, w, h);
      ctx.fillStyle = 'rgba(255,255,255,0.55)';
      for (let i = 0; i < 18; i += 1) {
        ctx.beginPath();
        ctx.arc(rng.range(0, w), rng.range(0, h), rng.range(0.5, 1.6) * (w / 60), 0, TAU);
        ctx.fill();
      }
      break;
    }
    case 'ember': {
      const g = ctx.createRadialGradient(w / 2, h * 0.95, 0, w / 2, h * 0.95, h * 0.7);
      g.addColorStop(0, rgba(m.light, 0.75));
      g.addColorStop(1, rgba(m.light, 0));
      ctx.fillStyle = g;
      ctx.fillRect(0, 0, w, h);
      // Glowing cracks rising from the hot base.
      ctx.save();
      ctx.lineCap = 'round';
      ctx.lineJoin = 'round';
      for (let i = 0; i < 4; i += 1) {
        let x = rng.range(w * 0.1, w * 0.9);
        let y = h * rng.range(0.85, 1);
        ctx.beginPath();
        ctx.moveTo(x, y);
        const steps = 4 + Math.floor(rng.next() * 3);
        for (let k = 0; k < steps; k += 1) {
          x += rng.range(-0.12, 0.12) * w;
          y -= rng.range(0.05, 0.11) * h;
          ctx.lineTo(x, y);
        }
        ctx.strokeStyle = rgba(m.light, 0.35);
        ctx.lineWidth = w * 0.07;
        ctx.stroke();
        ctx.strokeStyle = rgba('#fff4c2', 0.8);
        ctx.lineWidth = w * 0.022;
        ctx.stroke();
      }
      ctx.restore();
      break;
    }
    case 'magic': {
      const g = ctx.createRadialGradient(w / 2, h / 2, 0, w / 2, h / 2, h * 0.5);
      g.addColorStop(0, rgba(m.light, 0.5));
      g.addColorStop(1, rgba(m.light, 0));
      ctx.fillStyle = g;
      ctx.fillRect(0, 0, w, h);
      ctx.fillStyle = rgba('#ffffff', 0.7);
      for (let i = 0; i < 9; i += 1) {
        ctx.save();
        ctx.translate(rng.range(0, w), rng.range(0, h));
        star(ctx, 4, rng.range(0.02, 0.05) * w, 0.008 * w, 0);
        ctx.fill();
        ctx.restore();
      }
      break;
    }
    case 'stone': {
      // Weathered stone: soft blotches, pits and a few hairline cracks.
      for (let i = 0; i < 46; i += 1) {
        ctx.fillStyle = rgba(i % 3 === 0 ? m.light : m.dark, rng.range(0.06, 0.16));
        ctx.beginPath();
        ctx.arc(rng.range(0, w), rng.range(0, h), rng.range(0.03, 0.13) * w, 0, TAU);
        ctx.fill();
      }
      ctx.strokeStyle = rgba(m.edge, 0.35);
      ctx.lineWidth = Math.max(0.8, w * 0.012);
      for (let i = 0; i < 3; i += 1) {
        let x = rng.range(0, w);
        let y = rng.range(0, h);
        ctx.beginPath();
        ctx.moveTo(x, y);
        for (let k = 0; k < 4; k += 1) {
          x += rng.range(-0.15, 0.15) * w;
          y += rng.range(0.03, 0.09) * h;
          ctx.lineTo(x, y);
        }
        ctx.stroke();
      }
      break;
    }
    default:
      break;
  }
}

function pattern(ctx, m, w, h, rng) {
  ctx.save();
  ctx.lineCap = 'round';
  const u = w / 60;
  switch (m.pattern) {
    case 'sparkle':
      ctx.fillStyle = rgba(m.rim, 0.75);
      for (let i = 0; i < 7; i += 1) {
        ctx.save();
        ctx.translate(rng.range(w * 0.1, w * 0.9), rng.range(h * 0.05, h * 0.95));
        star(ctx, 4, rng.range(2, 4.5) * u, 0.7 * u, 0);
        ctx.fill();
        ctx.restore();
      }
      break;
    case 'facets':
      ctx.strokeStyle = rgba(m.rim, 0.35);
      ctx.lineWidth = 1.2 * u;
      for (let i = 0; i < 5; i += 1) {
        ctx.beginPath();
        ctx.moveTo(rng.range(0, w), 0);
        ctx.lineTo(rng.range(0, w), h);
        ctx.stroke();
      }
      break;
    case 'bolts':
      ctx.strokeStyle = rgba(m.light, 0.4);
      ctx.lineWidth = 2 * u;
      for (let i = 0; i < 3; i += 1) {
        const x = rng.range(w * 0.15, w * 0.85);
        const y = rng.range(h * 0.1, h * 0.8);
        ctx.beginPath();
        ctx.moveTo(x, y);
        ctx.lineTo(x - 4 * u, y + 8 * u);
        ctx.lineTo(x + 2 * u, y + 8 * u);
        ctx.lineTo(x - 2 * u, y + 16 * u);
        ctx.stroke();
      }
      break;
    case 'embers':
      for (let i = 0; i < 12; i += 1) {
        ctx.fillStyle = rgba(i % 2 === 0 ? m.light : m.rim, 0.55);
        ctx.beginPath();
        ctx.arc(rng.range(0, w), rng.range(h * 0.3, h), rng.range(0.8, 2.2) * u, 0, TAU);
        ctx.fill();
      }
      break;
    case 'frost':
      ctx.strokeStyle = 'rgba(255,255,255,0.55)';
      ctx.lineWidth = 1.2 * u;
      for (const [x, y, a] of [[0, 0, 0.8], [w, 0, 2.4], [0, h, -0.8], [w, h, -2.4]]) {
        for (let k = 0; k < 3; k += 1) {
          const angle = a + (k - 1) * 0.35;
          const length = rng.range(10, 18) * u;
          ctx.beginPath();
          ctx.moveTo(x, y);
          ctx.lineTo(x + Math.cos(angle) * length, y + Math.sin(angle) * length);
          ctx.stroke();
        }
      }
      break;
    case 'waves':
      ctx.strokeStyle = rgba(m.light, 0.35);
      ctx.lineWidth = 1.5 * u;
      for (let i = 1; i <= 4; i += 1) {
        ctx.beginPath();
        ctx.arc(w / 2, -h * 0.05, i * h * 0.17, 0.15 * Math.PI, 0.85 * Math.PI);
        ctx.stroke();
      }
      break;
    case 'rainbow':
      for (let i = 0; i < 7; i += 1) {
        ctx.fillStyle = rgba(hslHex(i * 50, 95, 65), 0.3);
        ctx.beginPath();
        ctx.moveTo(-w + i * w * 0.4, h);
        ctx.lineTo(-w + i * w * 0.4 + w * 0.2, h);
        ctx.lineTo(i * w * 0.4 + w * 0.2, 0);
        ctx.lineTo(i * w * 0.4, 0);
        ctx.closePath();
        ctx.fill();
      }
      break;
    case 'swirl':
      ctx.strokeStyle = rgba(m.light, 0.4);
      ctx.lineWidth = 1.6 * u;
      ctx.beginPath();
      for (let i = 0; i <= 80; i += 1) {
        const t = i / 80;
        const a = t * TAU * 2.2;
        const r = t * w * 0.48;
        const x = w / 2 + Math.cos(a) * r;
        const y = h / 2 + Math.sin(a) * r * 1.6;
        if (i === 0) {
          ctx.moveTo(x, y);
        } else {
          ctx.lineTo(x, y);
        }
      }
      ctx.stroke();
      break;
    case 'links':
      ctx.strokeStyle = rgba(m.light, 0.3);
      ctx.lineWidth = 1.4 * u;
      for (let i = 0; i < 6; i += 1) {
        roundedRect(ctx, w * 0.3, i * h * 0.17 + h * 0.02, w * 0.4, h * 0.12, w * 0.2);
        ctx.stroke();
      }
      break;
    case 'inlay': {
      // Gold inlay in old stone: a notched frame with diamonds at the middle of each side.
      const inset = w * 0.17;
      const notch = w * 0.08;
      ctx.lineJoin = 'miter';
      ctx.beginPath();
      ctx.moveTo(inset + notch, inset);
      ctx.lineTo(w - inset - notch, inset);
      ctx.lineTo(w - inset, inset + notch);
      ctx.lineTo(w - inset, h - inset - notch);
      ctx.lineTo(w - inset - notch, h - inset);
      ctx.lineTo(inset + notch, h - inset);
      ctx.lineTo(inset, h - inset - notch);
      ctx.lineTo(inset, inset + notch);
      ctx.closePath();
      ctx.strokeStyle = rgba(m.edge, 0.55);
      ctx.lineWidth = 3.4 * u;
      ctx.stroke();
      ctx.strokeStyle = m.rim;
      ctx.lineWidth = 1.8 * u;
      ctx.stroke();
      for (const [x, y] of [[w / 2, inset], [w / 2, h - inset], [inset, h / 2], [w - inset, h / 2]]) {
        ctx.beginPath();
        ctx.moveTo(x, y - 4 * u);
        ctx.lineTo(x + 4 * u, y);
        ctx.lineTo(x, y + 4 * u);
        ctx.lineTo(x - 4 * u, y);
        ctx.closePath();
        ctx.fillStyle = m.rim;
        ctx.fill();
        ctx.strokeStyle = rgba(m.edge, 0.6);
        ctx.lineWidth = 0.8 * u;
        ctx.stroke();
      }
      break;
    }
    case 'slashes':
      // Three glowing claw slashes: aggressive energy across the face.
      for (let i = 0; i < 3; i += 1) {
        const x = w * (0.2 + i * 0.27);
        ctx.beginPath();
        ctx.moveTo(x + w * 0.12, h * 0.06);
        ctx.quadraticCurveTo(x - w * 0.02, h * 0.5, x - w * 0.16, h * 0.94);
        ctx.strokeStyle = rgba(m.dark, 0.5);
        ctx.lineWidth = 5 * u;
        ctx.stroke();
        ctx.strokeStyle = rgba(m.light, 0.55);
        ctx.lineWidth = 2 * u;
        ctx.stroke();
      }
      break;
    case 'rivets': {
      // Riveted steel plate: a rivet row along every side.
      const inset = w * 0.12;
      const across = 3;
      const down = Math.max(3, Math.round((h / w) * 3));
      const rivet = (x, y) => {
        ctx.fillStyle = rgba(m.edge, 0.45);
        ctx.beginPath();
        ctx.arc(x + 0.6 * u, y + 0.9 * u, 2.6 * u, 0, TAU);
        ctx.fill();
        const g = ctx.createRadialGradient(x - u, y - u, 0, x, y, 2.6 * u);
        g.addColorStop(0, '#ffffff');
        g.addColorStop(1, m.light);
        ctx.fillStyle = g;
        ctx.beginPath();
        ctx.arc(x, y, 2.4 * u, 0, TAU);
        ctx.fill();
      };
      for (let i = 0; i <= across; i += 1) {
        const x = inset + ((w - inset * 2) * i) / across;
        rivet(x, inset);
        rivet(x, h - inset);
      }
      for (let i = 1; i < down; i += 1) {
        const y = inset + ((h - inset * 2) * i) / down;
        rivet(inset, y);
        rivet(w - inset, y);
      }
      break;
    }
    default:
      break;
  }
  ctx.restore();
}

function medallion(ctx, m, w, h) {
  const r = w * 0.4;
  const g = ctx.createRadialGradient(w / 2 - r * 0.3, h / 2 - r * 0.3, r * 0.1, w / 2, h / 2, r);
  g.addColorStop(0, mix(m.base, m.light, 0.65));
  g.addColorStop(1, mix(m.base, m.dark, 0.25));
  ctx.fillStyle = g;
  ctx.beginPath();
  ctx.arc(w / 2, h / 2, r, 0, TAU);
  ctx.fill();
  ctx.lineWidth = Math.max(1.5, w * 0.04);
  ctx.strokeStyle = rgba(m.rim, 0.9);
  ctx.stroke();
  ctx.lineWidth = Math.max(1, w * 0.02);
  ctx.strokeStyle = rgba(m.edge, 0.5);
  ctx.beginPath();
  ctx.arc(w / 2, h / 2, r * 1.06, 0, TAU);
  ctx.stroke();
}

const faceCache = new WeakMap();

/** Base fill of a face, shaped by the finish: chrome bands for metal, a hot base for ember, and so on. */
function bodyFill(ctx, m, w, h) {
  let g;
  switch (m.finish) {
    case 'metal':
      g = ctx.createLinearGradient(0, 0, w * 0.35, h);
      g.addColorStop(0, m.light);
      g.addColorStop(0.1, mix(m.light, m.rim, 0.5));
      g.addColorStop(0.3, m.base);
      g.addColorStop(0.47, m.dark);
      g.addColorStop(0.6, m.base);
      g.addColorStop(0.84, mix(m.base, m.light, 0.6));
      g.addColorStop(1, m.base);
      break;
    case 'ice':
      g = ctx.createLinearGradient(0, 0, w * 0.2, h);
      g.addColorStop(0, mix(m.light, '#ffffff', 0.4));
      g.addColorStop(0.45, m.base);
      g.addColorStop(1, mix(m.base, m.dark, 0.55));
      break;
    case 'ember':
      g = ctx.createLinearGradient(0, 0, 0, h);
      g.addColorStop(0, m.dark);
      g.addColorStop(0.55, m.base);
      g.addColorStop(1, mix(m.base, m.light, 0.6));
      break;
    case 'magic':
      g = ctx.createRadialGradient(w * 0.5, h * 0.45, 0, w * 0.5, h * 0.5, h * 0.62);
      g.addColorStop(0, mix(m.base, m.light, 0.35));
      g.addColorStop(0.55, m.base);
      g.addColorStop(1, m.dark);
      break;
    case 'stone':
      g = ctx.createLinearGradient(0, 0, w * 0.5, h);
      g.addColorStop(0, mix(m.base, m.light, 0.35));
      g.addColorStop(0.6, m.base);
      g.addColorStop(1, mix(m.base, m.dark, 0.45));
      break;
    default:
      g = ctx.createLinearGradient(0, 0, w * 0.4, h);
      g.addColorStop(0, m.light);
      g.addColorStop(0.32, m.base);
      g.addColorStop(1, m.dark);
  }
  return g;
}

function faceSymbol(ctx, preset, w, h, revealedIcon, revealedColor) {
  const m = preset.material;
  const symbol = preset.symbol;
  if (revealedIcon) {
    medallion(ctx, m, w, h);
    ctx.save();
    ctx.translate(w / 2, h / 2);
    drawIcon(ctx, revealedIcon, w * 0.62, revealedColor || '#ffd166');
    ctx.restore();
  } else if (symbol.layout === 'double') {
    ctx.lineWidth = Math.max(1, w * 0.035);
    ctx.strokeStyle = rgba(m.edge, 0.7);
    ctx.beginPath();
    ctx.moveTo(w * 0.16, h / 2);
    ctx.lineTo(w * 0.84, h / 2);
    ctx.stroke();
    ctx.strokeStyle = rgba(m.rim, 0.6);
    ctx.beginPath();
    ctx.moveTo(w * 0.16, h / 2 + ctx.lineWidth);
    ctx.lineTo(w * 0.84, h / 2 + ctx.lineWidth);
    ctx.stroke();
    for (const y of [0.26, 0.74]) {
      ctx.save();
      ctx.translate(w / 2, h * y);
      drawSymbol(ctx, symbol.shape, w * 0.58, symbol.color, symbol.accent);
      ctx.restore();
    }
  } else {
    medallion(ctx, m, w, h);
    ctx.save();
    ctx.translate(w / 2, h / 2);
    drawSymbol(ctx, symbol.shape, w * 0.62, symbol.color, symbol.accent);
    ctx.restore();
  }
}

/**
 * Face art of a preset; revealedIcon replaces the symbol after a Mystery reveal. A tile (body false)
 * is a rounded card with its own bevel; a body face (body true) fills the flat face of a modelled
 * stone edge to edge, because the stone's rounded edges are geometry around it.
 */
export function faceSprite(preset, width, height, revealedIcon = null, revealedColor = null, body = false) {
  let variants = faceCache.get(preset);
  if (!variants) {
    variants = new Map();
    faceCache.set(preset, variants);
  }
  const key = `${body ? 'b' : 't'}${width}x${height}|${revealedIcon || ''}|${revealedColor || ''}`;
  let canvas = variants.get(key);
  if (canvas) {
    return canvas;
  }
  canvas = makeCanvas(width, height);
  const ctx = canvas.getContext('2d');
  const w = canvas.width;
  const h = canvas.height;
  const m = preset.material;
  const r = w * 0.2;
  const rng = createRng(hashString(preset.label + m.pattern));

  if (body) {
    ctx.fillStyle = bodyFill(ctx, m, w, h);
    ctx.fillRect(0, 0, w, h);
    finish(ctx, m, w, h, rng);
    pattern(ctx, m, w, h, rng);
    // Engraved frame: a dark groove with a light lower lip, like a carved domino face.
    const inset = w * 0.09;
    const groove = Math.max(1, w * 0.028);
    ctx.lineWidth = groove;
    roundedRect(ctx, inset + groove * 0.8, inset + groove * 0.8, w - inset * 2, h - inset * 2, w * 0.12);
    ctx.strokeStyle = rgba(m.rim, 0.55);
    ctx.stroke();
    roundedRect(ctx, inset, inset, w - inset * 2, h - inset * 2, w * 0.12);
    ctx.strokeStyle = rgba(m.edge, 0.5);
    ctx.stroke();
    // Light catches the top lip; the base sits in contact shadow.
    const top = ctx.createLinearGradient(0, 0, 0, h * 0.06);
    top.addColorStop(0, rgba(m.rim, 0.6));
    top.addColorStop(1, rgba(m.rim, 0));
    ctx.fillStyle = top;
    ctx.fillRect(0, 0, w, h * 0.06);
    const ao = ctx.createLinearGradient(0, h * 0.8, 0, h);
    ao.addColorStop(0, 'rgba(0,0,0,0)');
    ao.addColorStop(1, 'rgba(0,0,0,0.24)');
    ctx.fillStyle = ao;
    ctx.fillRect(0, h * 0.8, w, h * 0.2);
    faceSymbol(ctx, preset, w, h, revealedIcon, revealedColor);
    variants.set(key, canvas);
    return canvas;
  }

  roundedRect(ctx, 1, 1, w - 2, h - 2, r);
  ctx.fillStyle = bodyFill(ctx, m, w, h);
  ctx.fill();

  ctx.save();
  roundedRect(ctx, 1, 1, w - 2, h - 2, r);
  ctx.clip();
  finish(ctx, m, w, h, rng);
  pattern(ctx, m, w, h, rng);
  ctx.restore();

  const bevel = ctx.createLinearGradient(0, 0, w, h);
  bevel.addColorStop(0, rgba(m.rim, 0.95));
  bevel.addColorStop(0.45, rgba(m.rim, 0.12));
  bevel.addColorStop(1, rgba(m.dark, 0.9));
  ctx.lineWidth = Math.max(1.5, w * 0.05);
  roundedRect(ctx, w * 0.07, w * 0.07, w - w * 0.14, h - w * 0.14, r * 0.7);
  ctx.strokeStyle = bevel;
  ctx.stroke();

  ctx.lineWidth = Math.max(1.5, w * 0.035);
  roundedRect(ctx, 1, 1, w - 2, h - 2, r);
  ctx.strokeStyle = m.edge;
  ctx.stroke();

  faceSymbol(ctx, preset, w, h, revealedIcon, revealedColor);
  variants.set(key, canvas);
  return canvas;
}

export function frostSprite(cache, width, height) {
  return cache.get(`frost|${width}x${height}`, width, height, (ctx, w, h) => {
    roundedRect(ctx, 1, 1, w - 2, h - 2, w * 0.2);
    ctx.clip();
    const g = ctx.createLinearGradient(0, 0, w, h);
    g.addColorStop(0, 'rgba(235,250,255,0.85)');
    g.addColorStop(0.5, 'rgba(190,235,255,0.35)');
    g.addColorStop(1, 'rgba(235,250,255,0.75)');
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, w, h);
    const rng = createRng(77);
    ctx.strokeStyle = 'rgba(255,255,255,0.9)';
    ctx.lineWidth = Math.max(1, w / 50);
    for (let i = 0; i < 14; i += 1) {
      const x = rng.range(0, w);
      const y = rng.range(0, h);
      const a = rng.range(0, TAU);
      const l = rng.range(w * 0.15, w * 0.4);
      ctx.beginPath();
      ctx.moveTo(x, y);
      ctx.lineTo(x + Math.cos(a) * l, y + Math.sin(a) * l);
      ctx.stroke();
    }
  });
}

export function rainbowSprite(cache, width, height) {
  return cache.get(`rainbow|${width}x${height}`, width, height, (ctx, w, h) => {
    roundedRect(ctx, 1, 1, w - 2, h - 2, w * 0.2);
    ctx.clip();
    const g = ctx.createLinearGradient(0, 0, w * 0.6, h);
    for (let i = 0; i <= 6; i += 1) {
      g.addColorStop(i / 6, hslHex(i * 60, 95, 62));
    }
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, w, h);
  });
}
