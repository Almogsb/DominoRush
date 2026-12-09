// Procedural scenery for the Canvas 2D adapter: far mountains and a castle silhouette (directions,
// like the sky), and decorations standing on the ground (trees, bushes, flowers, rocks, crystals,
// lanterns and posts along the track). Everything is drawn with paths and gradients into cached
// sprites; no image files.
//
// Placement is a pure function of a cell index along the track and the environment, so the layout
// is the same on every load and every replay. Decorations are drawn before the track and the
// stones and are kept clear of them: the far side band stays behind the track, and the near side
// band (between the side camera and the track) only shows while the camera looks along the track
// (first person), where it stands beside the track instead of in front of it.
// Read-only with respect to the frame; no clock (time comes from the frame) and no global random.

import {
  NEAR_PLANE, azimuthAt, depthOf, direction, distanceOf, planeRangeX, project, projectDirection,
} from '../shared/projection.js';
import { mix, rgba, shade } from '../shared/color.js';
import { DEG, TAU, clamp01, createRng } from '../shared/math.js';
import { makeCanvas } from './sprites.js';

const CELL = 1.25;
const TALL = ['tree', 'pine', 'palm', 'deadTree', 'pillar', 'crystal', 'mushroom'];
const SMALL = ['bush', 'flowers', 'rock', 'crystal', 'mushroom'];
// World height and width / height of every kind (tall variants for the far band).
const SIZE = Object.freeze({
  tree: [1.9, 0.78], pine: [2.1, 0.56], palm: [2.3, 0.85], deadTree: [1.7, 0.75], pillar: [1.6, 0.34],
  crystal: [1.0, 0.7], mushroom: [0.9, 0.85], bush: [0.5, 1.6], flowers: [0.26, 1.5], rock: [0.36, 1.5],
  lantern: [0.56, 0.36], post: [0.42, 0.3], torch: [0.6, 0.36],
});
const KIND_INDEX = Object.freeze(Object.fromEntries(Object.keys(SIZE).map((k, i) => [k, i])));
const BUCKETS = [32, 64, 128, 256];
const GLOWING = new Set(['lantern', 'torch', 'mushroom', 'crystal']);
const MAX_ITEMS = 360;
const MAX_CELLS = 512;
// Directional landmarks: a castle seen in first person and a watchtower seen from the side.
const LANDMARKS = Object.freeze([
  Object.freeze({ azimuth: 58 * DEG, width: 0.16, towers: 5 }),
  Object.freeze({ azimuth: -17 * DEG, width: 0.05, towers: 1 }),
]);

function tri(x) {
  const f = (((x / TAU) % 1) + 1) % 1;
  return 1 - 2 * Math.abs(f - 0.5);
}

/** Stable integer seed for a cell and a salt (no strings, no allocation). */
function cellSeed(cell, salt) {
  let h = Math.imul(cell ^ 0x9e3779b9, 0x85ebca6b) ^ Math.imul(salt + 0x632be5ab, 0xc2b2ae35);
  h ^= h >>> 16;
  h = Math.imul(h, 0x7feb352d);
  h ^= h >>> 15;
  return h >>> 0;
}

function saltOf(text) {
  let h = 2166136261;
  for (let i = 0; i < text.length; i += 1) {
    h = Math.imul(h ^ text.charCodeAt(i), 16777619);
  }
  return h >>> 0;
}

export class Scenery {
  constructor() {
    this.envKey = null;
    this.cells = new Map();
    this.sprites = new Map();
    this.items = Array.from({ length: MAX_ITEMS }, () => ({ d: null, distance: 0, x: 0, y: 0, k: 1, alpha: 1 }));
    this.order = [];
    this.range = [0, 0];
    this.point = { x: 0, y: 0, k: 1, depth: 1 };
    this.dir = [0, 0, 0];
    this.tall = [];
    this.small = [];
  }

  /** Called when the environment changes: drops cached layout and sprites. */
  setEnvironment(env, key) {
    if (key === this.envKey) {
      return;
    }
    this.envKey = key;
    this.cells.clear();
    this.sprites.clear();
    this.tall = (env.decorations || []).filter((k) => TALL.includes(k));
    this.small = (env.decorations || []).filter((k) => SMALL.includes(k));
    this.salt = saltOf(key);
  }

  /** Seeded decorations of one cell; cached, so a cell is laid out once per environment. */
  cell(index, env) {
    let list = this.cells.get(index);
    if (list) {
      return list;
    }
    list = [];
    const rng = createRng(cellSeed(index, this.salt));
    const x0 = index * CELL;
    const density = env.decorDensity;
    const add = (kind, x, z, scale, near) => {
      list.push({ kind, k: KIND_INDEX[kind], x, z, scale, near, variant: Math.floor(rng.next() * 3), flip: rng.next() < 0.5, phase: rng.next() * TAU });
    };
    for (const near of [false, true]) {
      const side = near ? 1 : -1;
      if (this.tall.length > 0) {
        for (let i = 0; i < 2; i += 1) {
          if (rng.next() < 0.5 * density) {
            const z = near ? rng.range(2.4, 7.5) : -rng.range(2.3, 3.4);
            add(rng.pick(this.tall), x0 + rng.range(0, CELL), z, rng.range(0.8, 1.25), near);
          }
        }
      }
      if (this.small.length > 0) {
        for (let i = 0; i < 3; i += 1) {
          if (rng.next() < 0.55 * density) {
            const kind = rng.pick(this.small);
            const tall = kind === 'crystal' || kind === 'mushroom';
            const z = side * rng.range(tall ? 1.25 : 0.95, near ? 2.2 : 1.8);
            add(kind, x0 + rng.range(0, CELL), z, tall ? rng.range(0.4, 0.65) : rng.range(0.75, 1.3), near);
          }
        }
      }
    }
    if (env.edge !== 'none' && (index & 1) === 0) {
      // Track-side lights between two stone slots, on both edges.
      add(env.edge, x0 + 0.31, -0.68, 1, false);
      add(env.edge, x0 + 0.31, 0.68, 1, true);
    }
    // Farthest first within a cell is not needed: the frame sorts every visible item.
    if (this.cells.size >= MAX_CELLS) {
      this.cells.delete(this.cells.keys().next().value);
    }
    this.cells.set(index, list);
    return list;
  }

  /**
   * Draws the decorations of the visible cells, far to near, fading with fog and with the camera
   * heading for the near band. `fog(distance)` is the renderer's fog curve.
   */
  draw(ctx, view, env, quality, camera, far, fog, time, reducedMotion, dpr) {
    this.order.length = 0;
    if (!(quality.decorations > 0) || !(env.decorDensity > 0)) {
      return;
    }
    planeRangeX(view, 0, far, this.range);
    const first = Math.floor((this.range[0] - 5) / CELL);
    const last = Math.ceil((this.range[1] + 5) / CELL);
    if (!(last >= first) || last - first > 400) {
      return;
    }
    const yaw = Math.abs(camera.yawDeg || 0);
    const nearFade = clamp01((yaw - 35) / 30);
    const reduced = quality.decorations < 2;
    const order = this.order;
    order.length = 0;
    const h = view.height;
    for (let c = first; c <= last; c += 1) {
      const list = this.cell(c, env);
      for (let i = 0; i < list.length; i += 1) {
        const d = list[i];
        if (d.near && nearFade <= 0.01) {
          continue;
        }
        // Medium quality keeps one decoration in two and skips flowers.
        if (reduced && (d.kind === 'flowers' || (i & 1) === 1)) {
          continue;
        }
        const depth = depthOf(view, d.x, 0, d.z);
        if (depth < NEAR_PLANE * 4) {
          continue;
        }
        const distance = distanceOf(view, d.x, 0, d.z);
        if (distance > far) {
          continue;
        }
        project(view, d.x, 0, d.z, this.point);
        const size = SIZE[d.kind];
        const height = size[0] * d.scale * this.point.k;
        const width = height * size[1];
        if (height < 3 || this.point.x + width < 0 || this.point.x - width > view.width || this.point.y - height > h || this.point.y < -h) {
          continue;
        }
        let alpha = 1 - fog(distance);
        if (d.near) {
          alpha *= nearFade;
        }
        // Never let one decoration fill the view (a tree right beside the eye), and fade what is
        // closer than the stone in front of the eye.
        // The size fade is short so a tree is either solid or gone, never a large see-through ghost.
        alpha *= clamp01((0.95 * h - height) / (0.2 * h)) * clamp01((distance - 2.4) / 0.4);
        if (alpha <= 0.02 || order.length >= MAX_ITEMS) {
          continue;
        }
        const item = this.items[order.length];
        item.d = d;
        item.distance = distance;
        item.x = this.point.x;
        item.y = this.point.y;
        item.k = height;
        item.alpha = alpha;
        order.push(item);
      }
    }
    order.sort((p, q) => q.distance - p.distance);
    const motion = !reducedMotion;
    for (const item of order) {
      const d = item.d;
      const height = item.k;
      const width = height * SIZE[d.kind][1];
      const sprite = this.sprite(d, height * dpr, env);
      // Gentle sway for foliage, deterministic from the frame time.
      const sway = motion && (d.kind === 'tree' || d.kind === 'palm' || d.kind === 'pine') ? Math.sin(time * 0.0012 + d.phase) * 0.025 : 0;
      ctx.globalAlpha = item.alpha;
      if (sway !== 0 || d.flip) {
        ctx.setTransform(dpr * (d.flip ? -1 : 1), 0, dpr * sway, dpr, item.x * dpr, item.y * dpr);
        ctx.drawImage(sprite, -width / 2, -height, width, height);
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      } else {
        ctx.drawImage(sprite, item.x - width / 2, item.y - height, width, height);
      }
      if (GLOWING.has(d.kind) && height > 6) {
        this.glow(ctx, d, item, height, env, time, motion);
      }
    }
    ctx.globalAlpha = 1;
  }

  /** Light of lanterns, torches, glowing mushrooms and crystals (additive, flickers with time). */
  glow(ctx, d, item, height, env, time, motion) {
    const flicker = motion ? 0.8 + 0.2 * Math.sin(time * (d.kind === 'torch' ? 0.019 : 0.004) + d.phase * 5) : 0.9;
    const color = d.kind === 'crystal' || d.kind === 'mushroom' ? env.accent : env.lantern;
    const lift = d.kind === 'lantern' ? 0.78 : d.kind === 'torch' ? 0.86 : 0.55;
    const r = height * (d.kind === 'crystal' ? 0.55 : 0.42);
    ctx.globalCompositeOperation = 'lighter';
    ctx.globalAlpha = item.alpha * (d.kind === 'crystal' ? 0.25 : 0.45) * flicker;
    ctx.drawImage(this.halo(color), item.x - r, item.y - height * lift - r, r * 2, r * 2);
    ctx.globalCompositeOperation = 'source-over';
  }

  halo(color) {
    const key = `halo|${color}`;
    let canvas = this.sprites.get(key);
    if (!canvas) {
      canvas = makeCanvas(64, 64);
      const g2 = canvas.getContext('2d');
      const g = g2.createRadialGradient(32, 32, 0, 32, 32, 32);
      g.addColorStop(0, rgba(color, 0.9));
      g.addColorStop(0.35, rgba(color, 0.35));
      g.addColorStop(1, rgba(color, 0));
      g2.fillStyle = g;
      g2.fillRect(0, 0, 64, 64);
      this.sprites.set(key, canvas);
    }
    return canvas;
  }

  sprite(d, px, env) {
    let b = 0;
    while (b < BUCKETS.length - 1 && BUCKETS[b] < px) {
      b += 1;
    }
    const key = d.k * 100 + d.variant * 10 + b;
    let canvas = this.sprites.get(key);
    if (!canvas) {
      const h = BUCKETS[b];
      const w = Math.max(8, Math.round(h * SIZE[d.kind][1]));
      canvas = makeCanvas(w, h);
      const ctx = canvas.getContext('2d');
      paintDecoration(ctx, d.kind, d.variant, w, h, env);
      this.sprites.set(key, canvas);
    }
    return canvas;
  }
}

// ---- Far landscape -------------------------------------------------------------------------------

/** Mountain range behind the hills: sharp peaks with snow (or lava) caps; turns with the heading. */
export function drawMountains(ctx, view, env, scratch) {
  if (!(env.mountainHeight > 0)) {
    return;
  }
  const w = view.width;
  const left = azimuthAt(view, -60);
  const right = azimuthAt(view, w + 60);
  const steps = Math.max(24, Math.ceil(w / 8));
  const dir = scratch.dir;
  const p = scratch.point;
  let minY = Infinity;
  let maxY = -Infinity;
  let started = false;
  ctx.beginPath();
  for (let i = 0; i <= steps; i += 1) {
    const a = left + ((right - left) * i) / steps;
    const u = a - view.lateral * 0.0012;
    const m = 0.5 * tri(u * 4.1 + 0.7) + 0.3 * tri(u * 9.3 + 2.1) + 0.2 * Math.abs(Math.sin(u * 17.7 + 4.2));
    const elevation = 0.03 + 0.075 * env.mountainHeight * m * m;
    direction(a, elevation, dir);
    if (!projectDirection(view, dir[0], dir[1], dir[2], p)) {
      continue;
    }
    if (started) {
      ctx.lineTo(p.x, p.y);
    } else {
      ctx.moveTo(p.x, p.y);
      started = true;
    }
    minY = Math.min(minY, p.y);
    maxY = Math.max(maxY, p.y);
  }
  if (!started) {
    return;
  }
  for (const a of [right, left]) {
    direction(a, -0.02, dir);
    if (projectDirection(view, dir[0], dir[1], dir[2], p)) {
      ctx.lineTo(p.x, p.y);
      maxY = Math.max(maxY, p.y);
    }
  }
  ctx.closePath();
  const base = maxY;
  const g = ctx.createLinearGradient(0, minY, 0, Math.max(minY + 1, base));
  g.addColorStop(0, env.mountainSnow);
  g.addColorStop(0.16, mix(env.mountainSnow, env.mountains, 0.5));
  g.addColorStop(0.3, env.mountains);
  g.addColorStop(1, mix(env.mountains, env.fog, 0.55));
  ctx.fillStyle = g;
  ctx.fill();
  ctx.strokeStyle = rgba(shade(env.mountains, -0.25), 0.5);
  ctx.lineWidth = 1;
  ctx.stroke();
}

/** Castle and watchtower silhouettes on the horizon, hazed like distant shapes. */
export function drawLandmarks(ctx, view, env, scratch) {
  if (!env.castle) {
    return;
  }
  const dir = scratch.dir;
  const p = scratch.point;
  for (const mark of LANDMARKS) {
    direction(mark.azimuth - view.lateral * 0.002, 0.012, dir);
    if (!projectDirection(view, dir[0], dir[1], dir[2], p)) {
      continue;
    }
    const width = mark.width * p.k;
    if (p.x + width < 0 || p.x - width > view.width || width < 4) {
      continue;
    }
    const color = mix(env.silhouette, env.fog, 0.25);
    const light = env.silhouetteLight;
    ctx.save();
    ctx.translate(p.x, p.y);
    const u = width / 10;
    const towers = mark.towers;
    for (let i = 0; i < towers; i += 1) {
      const center = towers === 1 ? 0 : (i / (towers - 1) - 0.5) * 8 * u;
      const tall = towers === 1 ? 9 * u : (i === Math.floor(towers / 2) ? 8.5 : i % 2 === 0 ? 5.5 : 6.5) * u;
      const tw = (towers === 1 ? 2.2 : i === Math.floor(towers / 2) ? 2.2 : 1.6) * u;
      ctx.fillStyle = color;
      ctx.fillRect(center - tw / 2, -tall, tw, tall + u);
      // Conical roof and a pennant.
      ctx.beginPath();
      ctx.moveTo(center - tw * 0.65, -tall);
      ctx.lineTo(center, -tall - tw * 1.3);
      ctx.lineTo(center + tw * 0.65, -tall);
      ctx.closePath();
      ctx.fillStyle = shade(color, -0.15);
      ctx.fill();
      ctx.strokeStyle = shade(color, -0.2);
      ctx.lineWidth = Math.max(0.5, u * 0.12);
      ctx.beginPath();
      ctx.moveTo(center, -tall - tw * 1.3);
      ctx.lineTo(center, -tall - tw * 1.9);
      ctx.stroke();
      ctx.fillStyle = env.accent;
      ctx.beginPath();
      ctx.moveTo(center, -tall - tw * 1.9);
      ctx.lineTo(center + tw * 0.6, -tall - tw * 1.75);
      ctx.lineTo(center, -tall - tw * 1.6);
      ctx.closePath();
      ctx.fill();
      // Lit windows.
      ctx.fillStyle = rgba(light, 0.85);
      ctx.fillRect(center - u * 0.18, -tall * 0.72, u * 0.36, u * 0.5);
      if (tall > 7 * u) {
        ctx.fillRect(center - u * 0.18, -tall * 0.45, u * 0.36, u * 0.5);
      }
    }
    if (towers > 1) {
      // Curtain wall with crenellations between the towers.
      ctx.fillStyle = color;
      ctx.fillRect(-4 * u, -3.4 * u, 8 * u, 3.4 * u + u);
      for (let x = -4 * u; x < 4 * u; x += u * 0.8) {
        ctx.fillRect(x, -3.9 * u, u * 0.45, u * 0.5);
      }
      ctx.fillStyle = shade(color, -0.3);
      ctx.beginPath();
      ctx.arc(0, -0.2 * u, u * 0.9, Math.PI, 0);
      ctx.lineTo(u * 0.9, u);
      ctx.lineTo(-u * 0.9, u);
      ctx.closePath();
      ctx.fill();
    }
    ctx.restore();
  }
}

// ---- Decoration sprites (base at the bottom centre) -----------------------------------------------

function outline(ctx, w) {
  ctx.lineJoin = 'round';
  ctx.lineCap = 'round';
  ctx.lineWidth = Math.max(1, w * 0.025);
}

function blob(ctx, x, y, r, fill, light, dark, ink) {
  const g = ctx.createRadialGradient(x - r * 0.35, y - r * 0.4, r * 0.1, x, y, r);
  g.addColorStop(0, light);
  g.addColorStop(0.55, fill);
  g.addColorStop(1, dark);
  ctx.fillStyle = g;
  ctx.beginPath();
  ctx.arc(x, y, r, 0, TAU);
  ctx.fill();
  if (ink) {
    ctx.strokeStyle = ink;
    ctx.stroke();
  }
}

export function paintDecoration(ctx, kind, variant, w, h, env) {
  const rng = createRng(1000 + variant * 77 + kind.length * 13);
  outline(ctx, w);
  const ink = rgba(shade(env.trunk, -0.55), 0.55);
  switch (kind) {
    case 'tree': {
      const trunkW = w * 0.14;
      ctx.fillStyle = env.trunk;
      ctx.beginPath();
      ctx.moveTo(w / 2 - trunkW, h);
      ctx.lineTo(w / 2 - trunkW * 0.45, h * 0.45);
      ctx.lineTo(w / 2 + trunkW * 0.45, h * 0.45);
      ctx.lineTo(w / 2 + trunkW, h);
      ctx.closePath();
      ctx.fill();
      ctx.strokeStyle = ink;
      ctx.stroke();
      const puffs = 4 + variant;
      const leafDark = shade(env.leaf, -0.32);
      for (let i = 0; i < puffs; i += 1) {
        const a = (i / puffs) * TAU + rng.range(-0.3, 0.3);
        const r = w * rng.range(0.2, 0.27);
        blob(ctx, w / 2 + Math.cos(a) * w * 0.2, h * 0.36 + Math.sin(a) * h * 0.14, r, env.leaf, env.leafLight, leafDark, ink);
      }
      blob(ctx, w / 2, h * 0.3, w * 0.28, env.leaf, env.leafLight, leafDark, null);
      if (variant === 2) {
        ctx.fillStyle = env.accent;
        for (let i = 0; i < 5; i += 1) {
          ctx.beginPath();
          ctx.arc(w * rng.range(0.25, 0.75), h * rng.range(0.18, 0.5), w * 0.035, 0, TAU);
          ctx.fill();
        }
      }
      break;
    }
    case 'pine': {
      ctx.fillStyle = env.trunk;
      ctx.fillRect(w * 0.44, h * 0.8, w * 0.12, h * 0.2);
      const tiers = 3 + (variant === 2 ? 1 : 0);
      for (let i = 0; i < tiers; i += 1) {
        const top = h * (0.02 + i * (0.62 / tiers));
        const bottom = h * (0.36 + i * (0.5 / tiers));
        const half = w * (0.24 + i * 0.09);
        const g = ctx.createLinearGradient(w / 2 - half, 0, w / 2 + half, 0);
        g.addColorStop(0, shade(env.pine, 0.18));
        g.addColorStop(1, shade(env.pine, -0.3));
        ctx.fillStyle = g;
        ctx.beginPath();
        ctx.moveTo(w / 2, top);
        ctx.lineTo(w / 2 + half, bottom);
        ctx.quadraticCurveTo(w / 2, bottom - h * 0.04, w / 2 - half, bottom);
        ctx.closePath();
        ctx.fill();
        ctx.strokeStyle = ink;
        ctx.stroke();
        // Light (or snow) on the upper edges of each tier.
        ctx.strokeStyle = rgba(env.leafLight, 0.85);
        ctx.lineWidth = Math.max(1, w * 0.04);
        ctx.beginPath();
        ctx.moveTo(w / 2 - half * 0.7, bottom - (bottom - top) * 0.3);
        ctx.lineTo(w / 2, top + h * 0.01);
        ctx.stroke();
        outline(ctx, w);
      }
      break;
    }
    case 'palm': {
      ctx.strokeStyle = env.trunk;
      ctx.lineWidth = w * 0.09;
      ctx.beginPath();
      ctx.moveTo(w * 0.5, h);
      ctx.quadraticCurveTo(w * (0.38 + variant * 0.05), h * 0.6, w * 0.52, h * 0.22);
      ctx.stroke();
      ctx.strokeStyle = rgba(shade(env.trunk, -0.4), 0.6);
      ctx.lineWidth = Math.max(1, w * 0.015);
      for (let i = 0; i < 9; i += 1) {
        const y = h * (0.3 + i * 0.075);
        ctx.beginPath();
        ctx.moveTo(w * 0.43, y);
        ctx.lineTo(w * 0.56, y - h * 0.01);
        ctx.stroke();
      }
      for (let i = 0; i < 6; i += 1) {
        const a = -Math.PI / 2 + (i - 2.5) * 0.55;
        const len = w * 0.5;
        const ex = w * 0.52 + Math.cos(a) * len;
        const ey = h * 0.22 + Math.sin(a) * len * 0.5 + len * 0.35;
        ctx.fillStyle = i % 2 === 0 ? env.leaf : shade(env.leaf, -0.18);
        ctx.beginPath();
        ctx.moveTo(w * 0.52, h * 0.22);
        ctx.quadraticCurveTo((w * 0.52 + ex) / 2, h * 0.22 - len * 0.35, ex, ey);
        ctx.quadraticCurveTo((w * 0.52 + ex) / 2, h * 0.22 - len * 0.1, w * 0.52, h * 0.24);
        ctx.fill();
      }
      ctx.fillStyle = shade(env.trunk, -0.2);
      for (const dx of [-0.04, 0.03]) {
        ctx.beginPath();
        ctx.arc(w * (0.52 + dx), h * 0.26, w * 0.04, 0, TAU);
        ctx.fill();
      }
      break;
    }
    case 'deadTree': {
      ctx.strokeStyle = env.trunk;
      ctx.lineCap = 'round';
      const branch = (x, y, angle, length, width, depth) => {
        const ex = x + Math.cos(angle) * length;
        const ey = y + Math.sin(angle) * length;
        ctx.lineWidth = width;
        ctx.beginPath();
        ctx.moveTo(x, y);
        ctx.lineTo(ex, ey);
        ctx.stroke();
        if (depth > 0) {
          branch(ex, ey, angle - rng.range(0.3, 0.6), length * 0.68, width * 0.62, depth - 1);
          branch(ex, ey, angle + rng.range(0.3, 0.6), length * 0.62, width * 0.6, depth - 1);
        }
      };
      branch(w / 2, h, -Math.PI / 2, h * 0.36, w * 0.11, 3);
      ctx.fillStyle = rgba(env.lantern, 0.8);
      ctx.beginPath();
      ctx.arc(w / 2, h * 0.94, w * 0.05, 0, TAU);
      ctx.fill();
      break;
    }
    case 'pillar': {
      const pw = w * 0.62;
      const x = (w - pw) / 2;
      const top = h * (variant === 1 ? 0.18 : 0.08);
      const g = ctx.createLinearGradient(x, 0, x + pw, 0);
      g.addColorStop(0, shade(env.rock, 0.25));
      g.addColorStop(0.5, env.rock);
      g.addColorStop(1, shade(env.rock, -0.3));
      ctx.fillStyle = g;
      ctx.fillRect(x, top + h * 0.07, pw, h * 0.86 - top);
      ctx.strokeStyle = rgba(shade(env.rock, -0.4), 0.5);
      for (let i = 1; i < 4; i += 1) {
        ctx.beginPath();
        ctx.moveTo(x + (pw * i) / 4, top + h * 0.08);
        ctx.lineTo(x + (pw * i) / 4, h * 0.92);
        ctx.stroke();
      }
      ctx.fillStyle = shade(env.rock, 0.1);
      ctx.fillRect(0, top, w, h * 0.07);
      ctx.fillRect(w * 0.05, h * 0.92, w * 0.9, h * 0.08);
      ctx.fillStyle = env.accent;
      ctx.fillRect(x, top + h * 0.1, pw, h * 0.03);
      break;
    }
    case 'crystal': {
      const shards = 3 + variant;
      for (let i = 0; i < shards; i += 1) {
        const cx = w * (0.5 + (i - (shards - 1) / 2) * 0.16);
        const tall = h * (i === Math.floor(shards / 2) ? 0.95 : rng.range(0.45, 0.75));
        const half = w * rng.range(0.08, 0.13);
        const lean = rng.range(-0.15, 0.15) * w;
        const g = ctx.createLinearGradient(cx - half, 0, cx + half, 0);
        g.addColorStop(0, mix(env.accent, '#ffffff', 0.55));
        g.addColorStop(0.5, env.accent);
        g.addColorStop(1, shade(env.accent, -0.35));
        ctx.fillStyle = g;
        ctx.globalAlpha = 0.9;
        ctx.beginPath();
        ctx.moveTo(cx - half, h);
        ctx.lineTo(cx - half + lean * 0.5, h - tall * 0.8);
        ctx.lineTo(cx + lean, h - tall);
        ctx.lineTo(cx + half + lean * 0.5, h - tall * 0.8);
        ctx.lineTo(cx + half, h);
        ctx.closePath();
        ctx.fill();
        ctx.globalAlpha = 1;
        ctx.strokeStyle = rgba('#ffffff', 0.6);
        ctx.beginPath();
        ctx.moveTo(cx + lean, h - tall);
        ctx.lineTo(cx, h);
        ctx.stroke();
      }
      break;
    }
    case 'mushroom': {
      ctx.fillStyle = mix(env.leafLight, '#ffffff', 0.4);
      ctx.beginPath();
      ctx.moveTo(w * 0.42, h);
      ctx.quadraticCurveTo(w * 0.38, h * 0.6, w * 0.46, h * 0.45);
      ctx.lineTo(w * 0.56, h * 0.45);
      ctx.quadraticCurveTo(w * 0.62, h * 0.7, w * 0.58, h);
      ctx.closePath();
      ctx.fill();
      const g = ctx.createRadialGradient(w * 0.4, h * 0.25, w * 0.05, w * 0.5, h * 0.4, w * 0.5);
      g.addColorStop(0, mix(env.accent, '#ffffff', 0.5));
      g.addColorStop(1, shade(env.accent, -0.35));
      ctx.fillStyle = g;
      ctx.beginPath();
      ctx.ellipse(w * 0.5, h * 0.46, w * 0.46, h * 0.3, 0, Math.PI, TAU);
      ctx.closePath();
      ctx.fill();
      ctx.strokeStyle = ink;
      ctx.stroke();
      ctx.fillStyle = rgba('#ffffff', 0.75);
      for (let i = 0; i < 4; i += 1) {
        ctx.beginPath();
        ctx.arc(w * rng.range(0.22, 0.78), h * rng.range(0.24, 0.4), w * 0.045, 0, TAU);
        ctx.fill();
      }
      break;
    }
    case 'bush': {
      const leafDark = shade(env.bush, -0.32);
      const light = mix(env.bush, env.leafLight, 0.6);
      for (let i = 0; i < 4; i += 1) {
        const x = w * (0.22 + i * 0.19);
        const r = h * (i === 1 || i === 2 ? 0.48 : 0.36);
        blob(ctx, x, h - r * 0.9, r, env.bush, light, leafDark, ink);
      }
      blob(ctx, w * 0.5, h * 0.5, h * 0.42, env.bush, light, leafDark, null);
      if (variant > 0) {
        for (let i = 0; i < 4 + variant; i += 1) {
          ctx.fillStyle = env.flowerColors[i % env.flowerColors.length];
          ctx.beginPath();
          ctx.arc(w * rng.range(0.15, 0.85), h * rng.range(0.2, 0.7), h * 0.07, 0, TAU);
          ctx.fill();
        }
      }
      break;
    }
    case 'flowers': {
      for (let i = 0; i < 5; i += 1) {
        const x = w * (0.12 + i * 0.19);
        const top = h * rng.range(0.15, 0.45);
        ctx.strokeStyle = shade(env.leaf, -0.2);
        ctx.lineWidth = Math.max(1, w * 0.025);
        ctx.beginPath();
        ctx.moveTo(x, h);
        ctx.quadraticCurveTo(x + w * 0.03, (h + top) / 2, x, top);
        ctx.stroke();
        const color = env.flowerColors[(i + variant) % env.flowerColors.length];
        ctx.fillStyle = color;
        for (let k = 0; k < 5; k += 1) {
          const a = (k / 5) * TAU;
          ctx.beginPath();
          ctx.arc(x + Math.cos(a) * h * 0.09, top + Math.sin(a) * h * 0.09, h * 0.075, 0, TAU);
          ctx.fill();
        }
        ctx.fillStyle = '#ffd166';
        ctx.beginPath();
        ctx.arc(x, top, h * 0.06, 0, TAU);
        ctx.fill();
      }
      break;
    }
    case 'rock': {
      const g = ctx.createLinearGradient(0, 0, w, h);
      g.addColorStop(0, shade(env.rock, 0.3));
      g.addColorStop(0.5, env.rock);
      g.addColorStop(1, env.rockDark);
      ctx.fillStyle = g;
      ctx.beginPath();
      ctx.moveTo(w * 0.04, h);
      ctx.lineTo(w * 0.12, h * (0.45 + variant * 0.08));
      ctx.lineTo(w * 0.36, h * 0.12);
      ctx.lineTo(w * 0.66, h * (0.05 + variant * 0.06));
      ctx.lineTo(w * 0.9, h * 0.4);
      ctx.lineTo(w * 0.97, h);
      ctx.closePath();
      ctx.fill();
      ctx.strokeStyle = rgba(shade(env.rockDark, -0.4), 0.6);
      ctx.stroke();
      ctx.fillStyle = rgba('#ffffff', 0.25);
      ctx.beginPath();
      ctx.moveTo(w * 0.16, h * 0.5);
      ctx.lineTo(w * 0.36, h * 0.16);
      ctx.lineTo(w * 0.5, h * 0.3);
      ctx.closePath();
      ctx.fill();
      break;
    }
    case 'lantern':
    case 'post':
    case 'torch': {
      const postW = w * 0.22;
      const g = ctx.createLinearGradient(w / 2 - postW / 2, 0, w / 2 + postW / 2, 0);
      g.addColorStop(0, shade(env.post, 0.25));
      g.addColorStop(1, shade(env.post, -0.35));
      ctx.fillStyle = g;
      const postTop = kind === 'post' ? h * 0.08 : h * 0.34;
      ctx.fillRect(w / 2 - postW / 2, postTop, postW, h - postTop);
      ctx.strokeStyle = ink;
      ctx.strokeRect(w / 2 - postW / 2, postTop, postW, h - postTop);
      if (kind === 'post') {
        ctx.fillStyle = shade(env.post, -0.2);
        ctx.beginPath();
        ctx.moveTo(w / 2 - postW * 0.7, postTop);
        ctx.lineTo(w / 2, 0);
        ctx.lineTo(w / 2 + postW * 0.7, postTop);
        ctx.closePath();
        ctx.fill();
      } else if (kind === 'lantern') {
        ctx.fillStyle = shade(env.post, -0.3);
        ctx.fillRect(w * 0.18, h * 0.06, w * 0.64, h * 0.05);
        const lg = ctx.createRadialGradient(w / 2, h * 0.2, 0, w / 2, h * 0.2, w * 0.3);
        lg.addColorStop(0, '#ffffff');
        lg.addColorStop(0.5, env.lantern);
        lg.addColorStop(1, shade(env.lantern, -0.25));
        ctx.fillStyle = lg;
        roundedBox(ctx, w * 0.24, h * 0.11, w * 0.52, h * 0.22, w * 0.08);
        ctx.fill();
        ctx.strokeStyle = shade(env.post, -0.45);
        ctx.stroke();
        ctx.beginPath();
        ctx.moveTo(w / 2, h * 0.11);
        ctx.lineTo(w / 2, h * 0.33);
        ctx.stroke();
      } else {
        ctx.fillStyle = shade(env.post, -0.35);
        ctx.fillRect(w * 0.26, h * 0.3, w * 0.48, h * 0.06);
        const fg = ctx.createRadialGradient(w / 2, h * 0.24, 0, w / 2, h * 0.2, w * 0.4);
        fg.addColorStop(0, '#fff6c2');
        fg.addColorStop(0.45, env.lantern);
        fg.addColorStop(1, rgba(env.lantern, 0));
        ctx.fillStyle = fg;
        ctx.beginPath();
        ctx.moveTo(w / 2, 0);
        ctx.quadraticCurveTo(w * 0.85, h * 0.2, w / 2, h * 0.31);
        ctx.quadraticCurveTo(w * 0.15, h * 0.2, w / 2, 0);
        ctx.fill();
      }
      break;
    }
    default:
      break;
  }
}

function roundedBox(ctx, x, y, w, h, r) {
  ctx.beginPath();
  ctx.moveTo(x + r, y);
  ctx.arcTo(x + w, y, x + w, y + h, r);
  ctx.arcTo(x + w, y + h, x, y + h, r);
  ctx.arcTo(x, y + h, x, y, r);
  ctx.arcTo(x, y, x + w, y, r);
  ctx.closePath();
}

/** Slowly turning soft rays around the sun (High quality). */
export function drawSunRays(ctx, x, y, radius, color, time, motion) {
  const turnAngle = motion ? time * 0.00004 : 0;
  ctx.save();
  ctx.translate(x, y);
  ctx.rotate(turnAngle);
  ctx.globalCompositeOperation = 'lighter';
  const g = ctx.createRadialGradient(0, 0, radius * 0.8, 0, 0, radius * 5);
  g.addColorStop(0, rgba(color, 0.32));
  g.addColorStop(1, rgba(color, 0));
  ctx.fillStyle = g;
  for (let i = 0; i < 12; i += 1) {
    const a = (i / 12) * TAU;
    ctx.beginPath();
    ctx.moveTo(0, 0);
    ctx.arc(0, 0, radius * 5, a - 0.07, a + 0.07);
    ctx.closePath();
    ctx.fill();
  }
  ctx.restore();
}

