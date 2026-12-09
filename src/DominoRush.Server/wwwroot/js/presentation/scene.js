// Scene model: the stones on the track and their animated pose. Holds no rendering code.
//
// Falling uses a small geometric contact model instead of a physics engine: a stone tips until its
// right face touches the neighbour, then leans on it while the neighbour falls, so the chain ends in
// a convincing staircase with the last stone flat on the track. Start times come only from the
// saved timeline; the model decides how a fall looks, never whether or when a stone counts.

import { clamp, clamp01, ease, settle } from '../shared/math.js';
import { presetFor } from './theme.js';

const HALF_PI = Math.PI / 2;
const TABLE_STEPS = 180;
const LAND_AT = 0.62;
const HAND_ARC = 0.15;

/**
 * Smallest clockwise lean angle (from vertical) at which a stone whose pivot is the origin touches
 * its right neighbour, which pivots at (spacing, 0) and is already tilted by phi.
 */
export function contactAngle(phi, width, height, spacing) {
  const c = Math.cos(phi);
  const s = Math.sin(phi);
  const corner = (x, y) => [spacing + x * c + y * s, -x * s + y * c];
  const points = [corner(-width, 0), corner(-width, height), corner(0, height), corner(0, 0)];
  let best = HALF_PI;
  const consider = (px, py) => {
    if (px >= 0 && py >= -1e-9) {
      const angle = Math.atan2(px, Math.max(0, py));
      if (angle < best) {
        best = angle;
      }
    }
  };
  for (const [px, py] of points) {
    if (px * px + py * py <= height * height + 1e-12) {
      consider(px, py);
    }
  }
  for (let i = 0; i < 4; i += 1) {
    const [ax, ay] = points[i];
    const [bx, by] = points[(i + 1) % 4];
    const dx = bx - ax;
    const dy = by - ay;
    const a = dx * dx + dy * dy;
    const b = 2 * (ax * dx + ay * dy);
    const k = ax * ax + ay * ay - height * height;
    const disc = b * b - 4 * a * k;
    if (a === 0 || disc < 0) {
      continue;
    }
    const root = Math.sqrt(disc);
    for (const t of [(-b - root) / (2 * a), (-b + root) / (2 * a)]) {
      if (t >= 0 && t <= 1) {
        consider(ax + dx * t, ay + dy * t);
      }
    }
  }
  return Math.min(best, HALF_PI);
}

function createEntity() {
  return {
    instanceId: '',
    definitionId: '',
    position: 0,
    visualToken: '',
    isMystery: false,
    rarity: '',
    preset: null,
    x: 0,
    roll: 0,
    yaw: 0,
    pitch: 0,
    lift: 0,
    offsetX: 0,
    offsetZ: 0,
    scaleX: 1,
    scaleY: 1,
    alpha: 1,
    glow: 0,
    glowColor: '#ffffff',
    frost: 0,
    rainbow: 0,
    highlight: 0,
    revealedIcon: null,
    revealedColor: null,
    entry: null,
    landQuiet: false,
    sink: 0,
    sinkStarted: false,
    seed: 0,
    pulse: null,
    shimmerPeriod: 0,
  };
}

export class Scene {
  constructor(theme) {
    this.theme = theme;
    this.width = theme.stone.width;
    this.height = theme.stone.height;
    this.depth = theme.stone.depth;
    this.spacing = theme.stone.spacing;
    this.stones = [];
    this.byId = new Map();
    this.pool = [];
    this.landed = [];
    this.sunk = [];
    this.reducedMotion = false;
    this.topple = null;
    this.reset = null;
    this.table = new Float64Array(TABLE_STEPS + 1);
    for (let i = 0; i <= TABLE_STEPS; i += 1) {
      this.table[i] = contactAngle((i / TABLE_STEPS) * HALF_PI, this.width, this.height, this.spacing);
    }
    this.uprightContact = this.table[0];
    let fixed = HALF_PI;
    for (let i = 0; i < 200; i += 1) {
      fixed = this.lean(fixed);
    }
    this.fixedLean = fixed;
  }

  /** Lean angle of a stone resting on a neighbour tilted by phi (table lookup). */
  lean(phi) {
    const f = clamp(phi / HALF_PI, 0, 1) * TABLE_STEPS;
    const i = Math.min(TABLE_STEPS - 1, Math.floor(f));
    return this.table[i] + (this.table[i + 1] - this.table[i]) * (f - i);
  }

  stoneX(position) {
    return position * this.spacing;
  }

  pivotX(position) {
    return position * this.spacing + this.width / 2;
  }

  /** World point of a stone in its current pose; lx/ly are local offsets from the pivot. */
  pointOf(entity, lx, ly, out) {
    const c = Math.cos(entity.roll);
    const s = Math.sin(entity.roll);
    const sink = entity.sink * this.height;
    out.x = this.pivotX(entity.position) + entity.offsetX + lx * c + ly * s;
    out.y = entity.lift - sink - lx * s + ly * c;
    out.z = entity.offsetZ;
    return out;
  }

  center(entity, out) {
    return this.pointOf(entity, -this.width / 2, this.height / 2, out);
  }

  top(entity, out) {
    return this.pointOf(entity, -this.width / 2, this.height, out);
  }

  acquire(view) {
    const entity = this.pool.pop() || createEntity();
    const preset = presetFor(this.theme, view.visualToken, view.isMystery === true);
    Object.assign(entity, createEntity(), {
      instanceId: view.instanceId,
      definitionId: view.definitionId,
      position: view.position,
      visualToken: view.visualToken,
      isMystery: view.isMystery === true,
      rarity: view.rarity || '',
      preset,
      x: this.stoneX(view.position),
      seed: (view.position * 0.6180339) % 1,
    });
    for (const idle of preset.idle) {
      if (idle.component === 'pulse') {
        entity.pulse = idle;
      } else if (idle.component === 'shimmer') {
        entity.shimmerPeriod = idle.periodMs;
      }
    }
    return entity;
  }

  clear() {
    for (const entity of this.stones) {
      this.pool.push(entity);
    }
    this.stones.length = 0;
    this.byId.clear();
    this.topple = null;
    this.reset = null;
  }

  sameStones(views) {
    if (views.length !== this.stones.length) {
      return false;
    }
    for (let i = 0; i < views.length; i += 1) {
      if (views[i].instanceId !== this.stones[i].instanceId) {
        return false;
      }
    }
    return true;
  }

  setStones(views) {
    this.clear();
    for (const view of views) {
      this.add(view, null);
    }
  }

  add(view, entry) {
    const existing = this.byId.get(view.instanceId);
    if (existing) {
      return existing;
    }
    const entity = this.acquire(view);
    entity.entry = entry;
    if (entry) {
      entity.alpha = 0;
    }
    this.byId.set(entity.instanceId, entity);
    this.stones.push(entity);
    this.stones.sort((a, b) => a.position - b.position);
    return entity;
  }

  /** Building view: removes stones that left, adds new ones (animated only when asked). */
  sync(views, entryFor) {
    const wanted = new Set(views.map((v) => v.instanceId));
    if (this.stones.some((s) => !wanted.has(s.instanceId))) {
      const keep = this.stones.filter((s) => wanted.has(s.instanceId));
      for (const entity of this.stones) {
        if (!wanted.has(entity.instanceId)) {
          this.byId.delete(entity.instanceId);
          this.pool.push(entity);
        }
      }
      this.stones = keep;
    }
    for (const view of views) {
      if (!this.byId.has(view.instanceId)) {
        this.add(view, entryFor ? entryFor(view) : null);
      }
    }
  }

  updateEntries(now) {
    this.landed.length = 0;
    for (const entity of this.stones) {
      const e = entity.entry;
      if (!e) {
        continue;
      }
      const u = e.duration <= 0 ? 1 : clamp01((now - e.start) / e.duration);
      if (this.reducedMotion || e.duration <= 0 || e.fade) {
        entity.alpha = e.duration <= 0 ? 1 : ease.outQuad(u);
        if (u >= 1 && !e.landed) {
          e.landed = true;
          entity.landQuiet = true;
          this.landed.push(entity);
        }
      } else if (u < LAND_AT) {
        const p = u / LAND_AT;
        if (e.from) {
          // First-person placement: the stone comes from the player's hand at the side of the view,
          // face turned towards the eye, and is set down in the front slot.
          const keep = 1 - ease.outCubic(Math.min(1, p / 0.85));
          const turn = 1 - ease.outCubic(p);
          entity.offsetX = e.from.x * keep;
          entity.offsetZ = e.from.z * keep;
          entity.lift = e.from.y * (1 - p) + Math.sin(p * Math.PI) * HAND_ARC;
          entity.yaw = e.hold.yaw * turn;
          entity.pitch = e.hold.pitch * turn;
          entity.roll = e.hold.roll * turn;
          entity.scaleX = 1;
          entity.scaleY = 1;
          entity.alpha = clamp01(p * 5);
        } else {
          entity.offsetX = (1 - ease.outQuad(p)) * 1.4;
          entity.lift = (1 - ease.inQuad(p)) * 2 + Math.sin(p * Math.PI) * 0.3;
          entity.yaw = (1 - ease.outCubic(p)) * 0.7;
          entity.pitch = -(1 - ease.outCubic(p)) * 0.4;
          entity.scaleX = 0.82 + 0.18 * ease.outQuad(p);
          entity.scaleY = entity.scaleX;
          entity.alpha = clamp01(p * 3);
        }
      } else {
        if (!e.landed) {
          e.landed = true;
          entity.landQuiet = false;
          this.landed.push(entity);
        }
        const k = settle((u - LAND_AT) / (1 - LAND_AT), 2.5, 4.5);
        entity.offsetX = 0;
        entity.offsetZ = 0;
        entity.lift = 0;
        entity.yaw = 0;
        entity.pitch = 0;
        entity.roll = 0;
        entity.alpha = 1;
        entity.scaleY = 1 - 0.16 * k;
        entity.scaleX = 1 + 0.1 * k;
      }
      if (u >= 1) {
        entity.entry = null;
        entity.scaleX = 1;
        entity.scaleY = 1;
        entity.alpha = 1;
      }
    }
  }

  /** Prepares falls from a cue script: start times in presentation milliseconds. */
  beginTopple(falls, fallDurationMs) {
    const n = this.stones.length;
    const starts = new Float64Array(n);
    for (let i = 0; i < n; i += 1) {
      starts[i] = falls[i] ? falls[i].atMs : Infinity;
    }
    const rest = new Float64Array(n);
    if (n > 0) {
      rest[n - 1] = HALF_PI;
      for (let i = n - 2; i >= 0; i -= 1) {
        rest[i] = this.lean(rest[i + 1]);
      }
    }
    for (const entity of this.stones) {
      entity.entry = null;
      entity.offsetX = 0;
      entity.offsetZ = 0;
      entity.lift = 0;
      entity.yaw = 0;
      entity.pitch = 0;
      entity.scaleX = 1;
      entity.scaleY = 1;
      entity.alpha = 1;
      entity.roll = 0;
    }
    this.topple = { starts, rest, fall: Math.max(1, fallDurationMs), front: -1, settled: false };
  }

  /** Index of the stone whose fall started most recently (the wave front). */
  get front() {
    return this.topple ? this.topple.front : -1;
  }

  updateFalls(t) {
    const tp = this.topple;
    if (!tp || tp.settled) {
      return;
    }
    const n = this.stones.length;
    while (tp.front + 1 < n && tp.starts[tp.front + 1] <= t) {
      tp.front += 1;
    }
    if (tp.front < 0) {
      return;
    }
    const last = n - 1;
    const window = 48;
    const low = Math.max(0, tp.front - window);
    let next = 0;
    for (let i = tp.front; i >= low; i -= 1) {
      const entity = this.stones[i];
      const start = tp.starts[i];
      let angle;
      if (i === last) {
        const u = (t - start) / tp.fall;
        angle = u >= 1
          ? HALF_PI - 0.06 * Math.abs(settle(Math.min(1, (u - 1) * 2.5), 2, 4))
          : HALF_PI * ease.inQuad(clamp01(u));
      } else if (t < tp.starts[i + 1]) {
        // Tipping until the face touches the still upright neighbour, exactly when it starts to fall.
        const span = Math.max(1, tp.starts[i + 1] - start);
        angle = this.uprightContact * ease.inQuad(clamp01((t - start) / span));
      } else {
        angle = this.lean(next);
      }
      entity.roll = angle;
      next = angle;
    }
    for (let i = low - 1; i >= 0; i -= 1) {
      this.stones[i].roll = this.fixedLean;
    }
    if (tp.front === last && t >= tp.starts[last] + tp.fall * 1.6) {
      this.settleFallen();
    }
  }

  /** Final resting pose of every stone (Skip, or the end of a fall). */
  settleFallen() {
    if (!this.topple) {
      this.beginTopple([], 1);
    }
    const tp = this.topple;
    for (let i = 0; i < this.stones.length; i += 1) {
      const entity = this.stones[i];
      entity.roll = tp.rest[i];
      entity.entry = null;
      entity.offsetX = 0;
      entity.offsetZ = 0;
      entity.lift = 0;
      entity.yaw = 0;
      entity.pitch = 0;
      entity.scaleX = 1;
      entity.scaleY = 1;
      entity.alpha = 1;
    }
    tp.front = this.stones.length - 1;
    tp.settled = true;
  }

  beginReset(now, durationMs) {
    this.reset = { start: now, duration: Math.max(1, durationMs) };
    for (const entity of this.stones) {
      entity.sinkStarted = false;
    }
  }

  /** Returns true once every stone has sunk away. */
  updateReset(now) {
    const r = this.reset;
    if (!r) {
      return true;
    }
    this.sunk.length = 0;
    const u = clamp01((now - r.start) / r.duration);
    const n = Math.max(1, this.stones.length);
    for (let i = 0; i < this.stones.length; i += 1) {
      const entity = this.stones[i];
      const delay = (i / n) * 0.4;
      const v = clamp01((u - delay) / 0.6);
      if (v > 0 && !entity.sinkStarted) {
        entity.sinkStarted = true;
        this.sunk.push(entity);
      }
      entity.sink = ease.inQuad(v);
      entity.alpha = 1 - v;
    }
    return u >= 1;
  }

  updateOverlays(dtMs) {
    const dt = dtMs / 1000;
    for (const entity of this.stones) {
      if (entity.glow > 0) {
        entity.glow = Math.max(0, entity.glow - dt / 0.6);
      }
      if (entity.frost > 0) {
        entity.frost = Math.max(0, entity.frost - dt / 1.6);
      }
      if (entity.rainbow > 0) {
        entity.rainbow = Math.max(0, entity.rainbow - dt / 0.9);
      }
      if (entity.highlight > 0) {
        entity.highlight = Math.max(0, entity.highlight - dt / 0.8);
      }
    }
  }

  /** Index range worth drawing for a world x-range; fallen stones reach one height to the right. */
  visibleRange(x0, x1) {
    const n = this.stones.length;
    if (n === 0) {
      return [0, -1];
    }
    const first = clamp(Math.floor((x0 - this.height - this.width) / this.spacing), 0, n - 1);
    const last = clamp(Math.ceil((x1 + this.width) / this.spacing), 0, n - 1);
    return [first, last];
  }

  get animating() {
    if (this.reset || (this.topple && !this.topple.settled && this.topple.front >= 0)) {
      return true;
    }
    for (const entity of this.stones) {
      if (entity.entry || entity.glow > 0 || entity.frost > 0 || entity.rainbow > 0 || entity.highlight > 0) {
        return true;
      }
    }
    return false;
  }
}
