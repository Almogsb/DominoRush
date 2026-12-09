// Effect system: a registry of reusable effect components composed by the visual theme.
// A stone preset lists components with parameters (for example burst + rays + glow), so a new stone
// type is added by configuration. Every effect writes into fixed pools; emission is scaled by the
// quality tier and by how full the pools already are, so heavy moments degrade gracefully.
// Effects are cosmetic: they read positions and write pixels-to-be, never game state.

import { ParticleFlag, ParticlePool, paletteIndex, shapeIndex } from './particles.js';
import { DEG, TAU, clamp } from '../shared/math.js';
import { hslHex } from '../shared/color.js';

const RAINBOW = Array.from({ length: 12 }, (_, i) => hslHex(i * 30, 95, 65));

class PrimitivePool {
  constructor(size, make) {
    this.items = Array.from({ length: size }, make);
    this.cursor = 0;
  }

  /** First free item; when all are busy the oldest is recycled unless recycle is false. */
  acquire(recycle = true) {
    const length = this.items.length;
    for (let n = 0; n < length; n += 1) {
      const index = (this.cursor + n) % length;
      const item = this.items[index];
      if (!item.active) {
        this.cursor = (index + 1) % length;
        return item;
      }
    }
    if (!recycle || length === 0) {
      return null;
    }
    const item = this.items[this.cursor];
    this.cursor = (this.cursor + 1) % length;
    return item;
  }

  update(dt) {
    for (const item of this.items) {
      if (item.active) {
        item.age += dt;
        if (item.age >= item.life) {
          item.active = false;
        }
      }
    }
  }

  get activeCount() {
    let count = 0;
    for (const item of this.items) {
      if (item.active) {
        count += 1;
      }
    }
    return count;
  }

  clear() {
    for (const item of this.items) {
      item.active = false;
    }
  }
}

const basic = () => ({ active: false, age: 0, life: 1, x: 0, y: 0, z: 0 });

const registry = new Map();

/** Registers a reusable effect component: fn(effects, spec, ctx). */
export function registerComponent(name, fn) {
  registry.set(name, fn);
}

export function componentNames() {
  return Array.from(registry.keys());
}

export class Effects {
  constructor(theme) {
    this.theme = theme;
    this.particles = new ParticlePool(0);
    this.overlay = new ParticlePool(0);
    this.rings = new PrimitivePool(24, () => ({ ...basic(), radius: 1, width: 0.05, color: '#ffffff', plane: 'screen', inward: false }));
    this.glows = new PrimitivePool(32, () => ({ ...basic(), radius: 1, color: '#ffffff', intensity: 1 }));
    this.rays = new PrimitivePool(12, () => ({ ...basic(), count: 8, length: 1, width: 0.06, colors: ['#ffffff'], seed: 0 }));
    this.arcs = new PrimitivePool(32, () => ({ ...basic(), bx: 0, by: 0, bz: 0, color: '#ffffff', seed: 0, radius: 0.6, link: false }));
    this.beams = new PrimitivePool(16, () => ({ ...basic(), bx: 0, by: 0, bz: 0, color: '#ffffff', seed: 0 }));
    this.flashes = new PrimitivePool(4, () => ({ ...basic(), color: '#ffffff', alpha: 0.2 }));
    this.banners = new PrimitivePool(3, () => ({ ...basic(), text: '', items: [], color: '#ffffff' }));
    this.popups = new PrimitivePool(28, () => ({ ...basic(), text: '', icon: 'star', color: '#ffffff', big: false }));
    this.flights = new PrimitivePool(40, () => ({ ...basic(), sx: 0, sy: 0, cx: 0, cy: 0, tx: 0, ty: 0, icon: 'coin', color: '#ffd166', rewardType: '', share: 0 }));
    // Emblems: a symbol that pops in the world (attack charge, shield gain). Domes: translucent shield bubbles.
    this.emblems = new PrimitivePool(8, () => ({ ...basic(), icon: 'star', color: '#ffffff', size: 0.4 }));
    this.domes = new PrimitivePool(6, () => ({ ...basic(), radius: 1, color: '#7cc8ff', pulses: 2 }));
    this.quality = theme.quality.high;
    this.maxPopups = 28;
    this.maxFlights = 40;
    this.scratch = {};
    /** Called once per flight when it reaches its target (or is delivered early). */
    this.onFlightArrived = null;
    this.setQuality(theme.quality.high);
  }

  setQuality(quality) {
    this.quality = quality;
    this.particles.resize(quality.maxParticles);
    this.overlay.resize(quality.maxOverlayParticles);
    this.maxPopups = Math.min(this.popups.items.length, quality.maxPopups);
    this.maxFlights = Math.min(this.flights.items.length, quality.maxFlyingIcons);
  }

  /** Emission count after quality, intensity and current load are applied. */
  scaled(count, intensity = 1, pool = this.particles) {
    if (pool.capacity === 0) {
      return 0;
    }
    const requested = Number.isFinite(count) ? count : 8;
    const load = pool.count / pool.capacity;
    const headroom = Math.max(0, 1 - load * load);
    return Math.max(0, Math.round(requested * this.quality.effectScale * clamp(intensity, 0.2, 2) * headroom));
  }

  play(list, ctx) {
    for (const spec of list) {
      const component = registry.get(spec.component);
      if (component) {
        component(this, spec, ctx);
      }
    }
  }

  update(dtMs) {
    const dt = dtMs / 1000;
    this.particles.update(dt);
    this.overlay.update(dt);
    this.rings.update(dt);
    this.glows.update(dt);
    this.rays.update(dt);
    this.arcs.update(dt);
    this.beams.update(dt);
    this.flashes.update(dt);
    this.banners.update(dt);
    this.popups.update(dt);
    this.emblems.update(dt);
    this.domes.update(dt);
    for (const flight of this.flights.items) {
      if (flight.active) {
        flight.age += dt;
        if (flight.age >= flight.life) {
          this.deliver(flight);
        }
      }
    }
  }

  deliver(flight) {
    flight.active = false;
    if (this.onFlightArrived) {
      this.onFlightArrived(flight);
    }
  }

  /** Delivers every flight still in the air (Skip, completion), so displayed values stay exact. */
  deliverAll() {
    for (const flight of this.flights.items) {
      if (flight.active) {
        this.deliver(flight);
      }
    }
  }

  get activeFlights() {
    return this.flights.activeCount;
  }

  /** Clears transient visuals. Flights must be delivered first by the caller. */
  clear() {
    this.particles.clear();
    this.overlay.clear();
    this.rings.clear();
    this.glows.clear();
    this.rays.clear();
    this.arcs.clear();
    this.beams.clear();
    this.flashes.clear();
    this.banners.clear();
    this.popups.clear();
    this.emblems.clear();
    this.domes.clear();
  }

  popup(x, y, z, text, icon, color, big) {
    if (this.popups.activeCount >= this.maxPopups) {
      // Recycle the oldest popup instead of growing.
      let oldest = null;
      for (const item of this.popups.items) {
        if (item.active && (!oldest || item.age / item.life > oldest.age / oldest.life)) {
          oldest = item;
        }
      }
      if (oldest) {
        oldest.active = false;
      }
    }
    const p = this.popups.acquire();
    Object.assign(p, { active: true, age: 0, life: big ? 1.5 : 1.0, x, y, z, text, icon, color, big });
    return p;
  }

  banner(text, items, color, lifeMs) {
    const b = this.banners.acquire();
    Object.assign(b, { active: true, age: 0, life: lifeMs / 1000, text, items, color });
    return b;
  }

  /** Screen-space flight to a HUD anchor; returns false when the flight budget is exhausted. */
  flight(sx, sy, tx, ty, icon, color, lifeMs, rewardType, share, delayMs) {
    if (this.flights.activeCount >= this.maxFlights) {
      return false;
    }
    const f = this.flights.acquire(false);
    if (!f) {
      return false;
    }
    const mx = (sx + tx) / 2;
    const lift = Math.max(60, Math.abs(tx - sx) * 0.25);
    Object.assign(f, {
      active: true, age: -(delayMs || 0) / 1000, life: lifeMs / 1000,
      sx, sy, cx: mx + (sx - tx) * 0.15, cy: Math.min(sy, ty) - lift, tx, ty, icon, color, rewardType, share,
    });
    return true;
  }

  emit(pool, values) {
    const p = this.scratch;
    p.x = values.x;
    p.y = values.y;
    p.z = values.z;
    p.vx = values.vx;
    p.vy = values.vy;
    p.vz = values.vz;
    p.gravity = values.gravity;
    p.drag = values.drag;
    p.life = values.life;
    p.size = values.size;
    p.grow = values.grow;
    p.rot = values.rot;
    p.spin = values.spin;
    p.phase = values.phase;
    p.delay = values.delay;
    p.tx = values.tx;
    p.ty = values.ty;
    p.tz = values.tz;
    p.color = paletteIndex(values.color);
    p.shape = shapeIndex(values.shape);
    p.flags = values.flags;
    return pool.emit(p);
  }
}

// ---- Reusable components -------------------------------------------------------------------

const V = {};

function radial(fx, s, c, overrides) {
  const n = fx.scaled(s.count, c.intensity);
  const colors = s.colors || [c.preset.glow];
  const shape = s.shape || 'circle';
  const angle = (overrides.angle ?? s.angle ?? 90) * DEG;
  const spread = (overrides.spread ?? s.spread ?? 360) * DEG;
  const bounce = shape === 'coin' || shape === 'gem' ? ParticleFlag.Bounce : 0;
  for (let i = 0; i < n; i += 1) {
    const a = angle + (c.rng.next() - 0.5) * spread;
    const speed = (s.speed ?? 2) * c.rng.range(0.55, 1.15) * (0.85 + 0.15 * c.intensity);
    V.x = c.x + c.rng.range(-0.08, 0.08);
    V.y = c.y + c.rng.range(-0.1, 0.1);
    V.z = c.z + c.rng.range(-0.1, 0.1);
    V.vx = Math.cos(a) * speed;
    V.vy = Math.sin(a) * speed;
    V.vz = c.rng.range(-0.6, 0.6);
    V.gravity = s.gravity ?? 0;
    V.drag = s.drag ?? 1.2;
    V.life = ((s.lifeMs ?? 600) / 1000) * c.rng.range(0.7, 1.1);
    V.size = (s.size ?? 0.08) * c.rng.range(0.7, 1.3) * (shape === 'smoke' ? 1 : Math.sqrt(c.intensity));
    V.grow = shape === 'smoke' || shape === 'dust' ? 2.2 : 0.35;
    V.rot = c.rng.range(0, TAU);
    V.spin = c.rng.range(-6, 6);
    V.phase = c.rng.range(0, TAU);
    V.delay = 0;
    V.tx = undefined;
    V.ty = undefined;
    V.tz = undefined;
    V.color = c.rng.pick(colors);
    V.shape = shape;
    // Coins spin about their vertical axis while they fly (the renderer shows the rim side on).
    V.flags = (s.additive ? ParticleFlag.Additive : 0) | bounce
      | (shape === 'confetti' ? ParticleFlag.Flip | ParticleFlag.Sway : 0) | (shape === 'coin' ? ParticleFlag.Flip : 0);
    fx.emit(fx.particles, V);
  }
}

registerComponent('burst', (fx, s, c) => radial(fx, s, c, {}));

registerComponent('fountain', (fx, s, c) => radial(fx, s, c, { angle: s.angle ?? 90, spread: s.spread === 360 || s.spread === undefined ? 50 : s.spread }));

registerComponent('sparkle', (fx, s, c) => {
  const n = fx.scaled(s.count, c.intensity);
  const colors = s.colors || ['#ffffff'];
  for (let i = 0; i < n; i += 1) {
    const a = c.rng.range(0, TAU);
    const r = s.radius * Math.sqrt(c.rng.next());
    V.x = c.x + Math.cos(a) * r;
    V.y = c.y + Math.sin(a) * r * 1.2;
    V.z = c.z + 0.2;
    V.vx = 0;
    V.vy = c.rng.range(0.1, 0.4);
    V.vz = 0;
    V.gravity = 0;
    V.drag = 1;
    V.life = (s.lifeMs / 1000) * c.rng.range(0.6, 1);
    V.size = (s.size ?? 0.08) * c.rng.range(0.6, 1.4);
    V.grow = 0.4;
    V.rot = c.rng.range(0, TAU);
    V.spin = c.rng.range(-2, 2);
    V.phase = c.rng.range(0, TAU);
    V.delay = c.rng.range(0, 0.15);
    V.tx = undefined;
    V.ty = undefined;
    V.tz = undefined;
    V.color = c.rng.pick(colors);
    V.shape = 'star';
    V.flags = ParticleFlag.Additive | ParticleFlag.Twinkle;
    fx.emit(fx.particles, V);
  }
});

registerComponent('floatingIcons', (fx, s, c) => {
  const n = Math.max(1, fx.scaled(s.count, c.intensity));
  const colors = s.colors || ['#ffffff'];
  for (let i = 0; i < n; i += 1) {
    const life = (s.lifeMs / 1000) * c.rng.range(0.8, 1.1);
    V.x = c.x + c.rng.range(-0.3, 0.3);
    V.y = c.y + c.rng.range(0, 0.3);
    V.z = c.z + 0.25;
    V.vx = c.rng.range(-0.15, 0.15);
    V.vy = (s.rise ?? 1) / life;
    V.vz = 0;
    V.gravity = 0;
    V.drag = 0.4;
    V.life = life;
    V.size = s.size * c.rng.range(0.8, 1.2);
    V.grow = 0.9;
    V.rot = c.rng.range(-0.3, 0.3);
    V.spin = c.rng.range(-0.8, 0.8);
    V.phase = c.rng.range(0, TAU);
    V.delay = i * 0.08;
    V.tx = undefined;
    V.ty = undefined;
    V.tz = undefined;
    V.color = c.rng.pick(colors);
    V.shape = s.shape || 'gem';
    V.flags = ParticleFlag.Sway;
    fx.emit(fx.particles, V);
  }
});

registerComponent('attract', (fx, s, c) => {
  const n = fx.scaled(s.count, c.intensity);
  const colors = s.colors || [c.preset.glow];
  for (let i = 0; i < n; i += 1) {
    const a = c.rng.range(0, TAU);
    const r = s.radius * c.rng.range(0.7, 1);
    V.x = c.x + Math.cos(a) * r;
    V.y = c.y + Math.sin(a) * r * 0.8;
    V.z = c.z + c.rng.range(-0.2, 0.3);
    V.vx = 0;
    V.vy = 0;
    V.vz = 0;
    V.gravity = 0;
    V.drag = 0;
    V.life = (s.lifeMs / 1000) * c.rng.range(0.7, 1);
    V.size = (s.size ?? 0.06) * c.rng.range(0.7, 1.3);
    V.grow = 0.5;
    V.rot = a;
    V.spin = 0;
    V.phase = 0;
    V.delay = c.rng.range(0, 0.15);
    V.tx = c.x;
    V.ty = c.y;
    V.tz = c.z;
    V.color = c.rng.pick(colors);
    V.shape = s.shape || 'spark';
    V.flags = ParticleFlag.Homing | ParticleFlag.Additive;
    fx.emit(fx.particles, V);
  }
});

registerComponent('swirl', (fx, s, c) => {
  if (s.inward) {
    registry.get('attract')(fx, { ...s, shape: 'star' }, c);
    return;
  }
  const n = fx.scaled(s.count, c.intensity);
  const colors = s.colors || [c.preset.glow];
  for (let i = 0; i < n; i += 1) {
    const a = (i / Math.max(1, n)) * TAU + c.rng.range(-0.2, 0.2);
    const speed = (s.radius / (s.lifeMs / 1000)) * c.rng.range(0.8, 1.3);
    V.x = c.x + Math.cos(a) * 0.15;
    V.y = c.y + Math.sin(a) * 0.15;
    V.z = c.z + 0.2;
    V.vx = (Math.cos(a) - Math.sin(a) * 1.4) * speed;
    V.vy = (Math.sin(a) + Math.cos(a) * 1.4) * speed;
    V.vz = 0;
    V.gravity = 0;
    V.drag = 2.2;
    V.life = (s.lifeMs / 1000) * c.rng.range(0.7, 1);
    V.size = (s.size ?? 0.07) * c.rng.range(0.7, 1.3);
    V.grow = 0.3;
    V.rot = 0;
    V.spin = 3;
    V.phase = c.rng.range(0, TAU);
    V.delay = 0;
    V.tx = undefined;
    V.ty = undefined;
    V.tz = undefined;
    V.color = c.rng.pick(colors);
    V.shape = 'star';
    V.flags = ParticleFlag.Additive | ParticleFlag.Twinkle;
    fx.emit(fx.particles, V);
  }
});

registerComponent('rainbow', (fx, s, c) => {
  const n = fx.scaled(s.count, c.intensity);
  for (let i = 0; i < n; i += 1) {
    const a = (i / Math.max(1, n)) * TAU;
    const speed = (s.radius / (s.lifeMs / 1000)) * 1.6;
    V.x = c.x;
    V.y = c.y;
    V.z = c.z + 0.2;
    V.vx = (Math.cos(a) - Math.sin(a) * 0.8) * speed;
    V.vy = (Math.sin(a) + Math.cos(a) * 0.8) * speed;
    V.vz = 0;
    V.gravity = 0;
    V.drag = 2.4;
    V.life = (s.lifeMs / 1000) * c.rng.range(0.8, 1);
    V.size = (s.size ?? 0.08) * c.rng.range(0.8, 1.2);
    V.grow = 0.2;
    V.rot = 0;
    V.spin = 0;
    V.phase = 0;
    V.delay = 0;
    V.tx = undefined;
    V.ty = undefined;
    V.tz = undefined;
    V.color = RAINBOW[i % RAINBOW.length];
    V.shape = 'circle';
    V.flags = ParticleFlag.Additive;
    fx.emit(fx.particles, V);
  }
});

registerComponent('confetti', (fx, s, c) => {
  const n = fx.scaled(s.count, c.intensity);
  const colors = s.colors || ['#ffffff'];
  const half = c.camera.visibleWidth / 2;
  for (let i = 0; i < n; i += 1) {
    V.x = c.camera.state.focusX + c.rng.range(-half, half);
    V.y = c.camera.state.focusY + c.rng.range(1.2, 2.2);
    V.z = c.camera.state.focusZ + c.rng.range(0, 0.8);
    V.vx = c.rng.range(-0.4, 0.4);
    V.vy = c.rng.range(-0.5, 0.5);
    V.vz = 0;
    V.gravity = 1.6;
    V.drag = 1.4;
    V.life = (s.lifeMs / 1000) * c.rng.range(0.7, 1);
    V.size = c.rng.range(0.05, 0.09);
    V.grow = 1;
    V.rot = c.rng.range(0, TAU);
    V.spin = c.rng.range(-8, 8);
    V.phase = c.rng.range(0, TAU);
    V.delay = c.rng.range(0, 0.3);
    V.tx = undefined;
    V.ty = undefined;
    V.tz = undefined;
    V.color = c.rng.pick(colors);
    V.shape = 'confetti';
    V.flags = ParticleFlag.Flip | ParticleFlag.Sway;
    fx.emit(fx.particles, V);
  }
});

registerComponent('dust', (fx, s, c) => {
  const n = fx.scaled(s.count, c.intensity);
  const colors = s.colors || ['#ffffff'];
  for (let i = 0; i < n; i += 1) {
    const side = i % 2 === 0 ? -1 : 1;
    V.x = c.baseX + side * c.rng.range(0.05, 0.25);
    V.y = 0.03;
    V.z = c.z + c.rng.range(-0.15, 0.2);
    V.vx = side * c.rng.range(0.4, 1.1);
    V.vy = c.rng.range(0.05, 0.35);
    V.vz = c.rng.range(-0.2, 0.2);
    V.gravity = 0.4;
    V.drag = 3;
    V.life = (s.lifeMs / 1000) * c.rng.range(0.7, 1);
    V.size = (s.size ?? 0.1) * c.rng.range(0.7, 1.2);
    V.grow = 2.2;
    V.rot = 0;
    V.spin = 0;
    V.phase = 0;
    V.delay = 0;
    V.tx = undefined;
    V.ty = undefined;
    V.tz = undefined;
    V.color = c.rng.pick(colors);
    V.shape = 'dust';
    V.flags = 0;
    fx.emit(fx.particles, V);
  }
});

registerComponent('rays', (fx, s, c) => {
  const r = fx.rays.acquire();
  Object.assign(r, {
    active: true, age: 0, life: s.lifeMs / 1000, x: c.x, y: c.y, z: c.z + 0.05,
    count: Math.max(3, Math.round((s.count ?? 8) * (0.6 + 0.4 * fx.quality.effectScale))),
    length: (s.length ?? 1) * Math.sqrt(c.intensity), width: s.width ?? 0.06,
    colors: s.colors || [c.preset.glow], seed: c.rng.next() * TAU,
  });
});

registerComponent('ring', (fx, s, c) => {
  const r = fx.rings.acquire();
  Object.assign(r, {
    active: true, age: 0, life: (s.lifeMs ?? 500) / 1000, x: s.plane === 'floor' ? c.baseX : c.x, y: s.plane === 'floor' ? 0.01 : c.y, z: c.z,
    radius: (s.radius ?? 1) * Math.sqrt(c.intensity), width: s.width ?? 0.06, color: s.color ?? c.preset.glow, plane: s.plane ?? 'screen', inward: false,
  });
});

registerComponent('waves', (fx, s, c) => {
  const count = Math.max(1, Math.round(s.count ?? 3));
  const life = (s.lifeMs ?? 800) / 1000;
  for (let i = 0; i < count; i += 1) {
    const r = fx.rings.acquire();
    Object.assign(r, {
      active: true, age: -i * (life / (count + 1)), life, x: c.x, y: c.y, z: c.z,
      radius: s.radius ?? 1, width: s.width ?? 0.05, color: s.color ?? c.preset.glow, plane: 'screen', inward: true,
    });
  }
});

registerComponent('glow', (fx, s, c) => {
  const g = fx.glows.acquire();
  const intensity = (s.intensity ?? 1) * Math.min(1.5, c.intensity);
  Object.assign(g, {
    active: true, age: 0, life: s.lifeMs / 1000, x: c.x, y: c.y, z: c.z + 0.1,
    radius: s.radius ?? 1, color: s.color ?? c.preset.glow, intensity,
  });
  if (c.stone) {
    c.stone.glow = Math.max(c.stone.glow, Math.min(1, intensity));
    c.stone.glowColor = s.color ?? c.preset.glow;
  }
});

registerComponent('flash', (fx, s, c) => {
  if (c.reducedMotion) {
    return;
  }
  const f = fx.flashes.acquire();
  Object.assign(f, { active: true, age: 0, life: s.lifeMs / 1000, color: s.color ?? '#ffffff', alpha: (s.alpha ?? 0.25) * Math.min(1, c.intensity) });
});

registerComponent('shake', (fx, s, c) => {
  if (!c.reducedMotion) {
    c.camera.shake((s.intensity ?? 0.03) * Math.min(1.6, c.intensity), s.lifeMs);
  }
});

registerComponent('focus', (fx, s, c) => {
  if (!c.reducedMotion && c.allowCamera) {
    c.camera.focus(c.x, s.zoom ?? 0.85, s.lifeMs, c.now);
  }
});

registerComponent('slowmo', (fx, s, c) => {
  if (!c.reducedMotion && c.requestSlowmo) {
    c.requestSlowmo(s.scale ?? 0.5, s.lifeMs);
  }
});

registerComponent('arcs', (fx, s, c) => {
  const count = Math.max(1, Math.round((s.count ?? 3) * (0.5 + 0.5 * fx.quality.effectScale)));
  for (let i = 0; i < count; i += 1) {
    const a = fx.arcs.acquire();
    const angle = c.rng.range(0, TAU);
    const radius = (s.radius ?? 0.6) * c.rng.range(0.6, 1);
    Object.assign(a, {
      active: true, age: -i * 0.04, life: s.lifeMs / 1000, x: c.x, y: c.y, z: c.z + 0.15,
      bx: c.x + Math.cos(angle) * radius, by: c.y + Math.sin(angle) * radius * 1.2, bz: c.z + 0.15,
      color: s.color ?? c.preset.glow, seed: c.rng.next() * 1000, radius, link: false,
    });
  }
});

registerComponent('chainArcs', (fx, s, c) => {
  if (!c.neighbor) {
    return;
  }
  const reach = Math.round(s.reach ?? 2);
  for (let k = 1; k <= reach; k += 1) {
    const target = c.neighbor(k);
    if (!target) {
      break;
    }
    const a = fx.arcs.acquire();
    Object.assign(a, {
      active: true, age: -(k - 1) * 0.07, life: s.lifeMs / 1000, x: c.topX, y: c.topY, z: c.z + 0.2,
      bx: target.topX, by: target.topY, bz: c.z + 0.2, color: s.color ?? c.preset.glow, seed: c.rng.next() * 1000, radius: 0, link: true,
    });
    if (target.stone) {
      target.stone.glow = Math.max(target.stone.glow, 0.6);
      target.stone.glowColor = s.color ?? c.preset.glow;
    }
  }
});

registerComponent('beam', (fx, s, c) => {
  if (!c.neighbor) {
    return;
  }
  const reach = Math.round(s.reach ?? 2);
  const direction = s.direction ?? 'back';
  const steps = direction === 'both' ? [-1, 1] : [direction === 'back' ? -1 : 1];
  for (const step of steps) {
    for (let k = 1; k <= reach; k += 1) {
      const target = c.neighbor(k * step);
      if (!target) {
        break;
      }
      const b = fx.beams.acquire();
      Object.assign(b, {
        active: true, age: -(k - 1) * 0.08, life: s.lifeMs / 1000, x: c.x, y: c.y, z: c.z + 0.2,
        bx: target.x, by: target.y, bz: c.z + 0.2, color: s.color ?? c.preset.glow, seed: c.rng.next() * 1000,
      });
      if (target.stone) {
        target.stone.highlight = Math.max(target.stone.highlight, 0.8);
      }
    }
  }
});

registerComponent('frost', (fx, s, c) => {
  if (c.stone) {
    c.stone.frost = 1;
  }
  radial(fx, { count: 10, colors: ['#ffffff', '#caf0f8'], speed: 1.4, gravity: 0.5, size: 0.11, lifeMs: s.lifeMs, shape: 'shard', additive: false }, c, {});
  const ring = fx.rings.acquire();
  Object.assign(ring, {
    active: true, age: 0, life: s.lifeMs / 1000, x: c.baseX, y: 0.01, z: c.z,
    radius: s.radius ?? 1.2, width: 0.18, color: s.color ?? '#e0fbff', plane: 'floor', inward: false,
  });
});

registerComponent('transform', (fx, s, c) => {
  if (c.stone) {
    c.stone.rainbow = 1;
  }
});

/** Homing sparks that converge on a point after an optional delay (seconds). */
function converge(fx, c, n, x, y, z, radius, colors, life, size) {
  for (let i = 0; i < n; i += 1) {
    const a = (i / Math.max(1, n)) * TAU + c.rng.range(-0.3, 0.3);
    const r = radius * c.rng.range(0.7, 1.15);
    V.x = x + Math.cos(a) * r;
    V.y = y + Math.sin(a) * r * 0.85;
    V.z = z + c.rng.range(-0.15, 0.25);
    V.vx = 0;
    V.vy = 0;
    V.vz = 0;
    V.gravity = 0;
    V.drag = 0;
    V.life = life * c.rng.range(0.75, 1);
    V.size = size * c.rng.range(0.7, 1.3);
    V.grow = 0.4;
    V.rot = a;
    V.spin = 0;
    V.phase = c.rng.range(0, TAU);
    V.delay = c.rng.range(0, life * 0.3);
    V.tx = x;
    V.ty = y;
    V.tz = z;
    V.color = c.rng.pick(colors);
    V.shape = i % 3 === 0 ? 'ember' : 'spark';
    V.flags = ParticleFlag.Homing | ParticleFlag.Additive;
    fx.emit(fx.particles, V);
  }
}

/** Outward burst that starts after `delay` seconds (pops when something appears). */
function popBurst(fx, c, n, x, y, z, colors, speed, delay, life, size, shape) {
  for (let i = 0; i < n; i += 1) {
    const a = (i / Math.max(1, n)) * TAU + c.rng.range(-0.2, 0.2);
    const v = speed * c.rng.range(0.6, 1.1);
    V.x = x;
    V.y = y;
    V.z = z + 0.05;
    V.vx = Math.cos(a) * v;
    V.vy = Math.sin(a) * v;
    V.vz = c.rng.range(-0.3, 0.3);
    V.gravity = 0.6;
    V.drag = 2.2;
    V.life = life * c.rng.range(0.7, 1);
    V.size = size * c.rng.range(0.7, 1.3);
    V.grow = 0.3;
    V.rot = c.rng.range(0, TAU);
    V.spin = c.rng.range(-4, 4);
    V.phase = c.rng.range(0, TAU);
    V.delay = delay;
    V.tx = undefined;
    V.ty = undefined;
    V.tz = undefined;
    V.color = c.rng.pick(colors);
    V.shape = shape;
    V.flags = ParticleFlag.Additive | (shape === 'star' ? ParticleFlag.Twinkle : 0);
    fx.emit(fx.particles, V);
  }
}

/**
 * ATTACK charge: red energy gathers above the stone into a crossed-swords emblem, which pops with a
 * spark ring. Parameters: color, colors, count, radius, size, lifeMs, intensity.
 */
registerComponent('attack-charge', (fx, s, c) => {
  const life = (s.lifeMs ?? 900) / 1000;
  const color = s.color ?? '#ff3b30';
  const colors = s.colors || [color, '#ffb199', '#ffffff'];
  const x = c.topX;
  const y = c.topY + 0.5;
  const z = c.z + 0.1;
  const gather = life * 0.55;
  converge(fx, c, fx.scaled(s.count ?? 18, c.intensity), x, y, z, s.radius ?? 1.1, colors, gather, s.size ?? 0.07);
  const g = fx.glows.acquire();
  Object.assign(g, { active: true, age: 0, life, x, y, z, radius: 0.75, color, intensity: Math.min(1.3, 0.9 * c.intensity) });
  const emblem = fx.emblems.acquire();
  Object.assign(emblem, { active: true, age: -gather, life: life - gather + 0.35, x, y, z: z + 0.05, icon: 'swords', color, size: 0.5 });
  popBurst(fx, c, fx.scaled(10, c.intensity), x, y, z, colors, 2.4, gather, 0.5, (s.size ?? 0.07) * 1.1, 'spark');
  const ring = fx.rings.acquire();
  Object.assign(ring, { active: true, age: -gather, life: 0.42, x, y, z, radius: 0.8, width: 0.06, color, plane: 'screen', inward: false });
  if (c.stone) {
    c.stone.glow = Math.max(c.stone.glow, 0.7);
    c.stone.glowColor = color;
  }
});

/**
 * SHIELD gain: a translucent dome pulses over the stone, a shield emblem rises above it and blue
 * sparkles drift up. Parameters: color, colors, radius, count, size, lifeMs, intensity.
 */
registerComponent('shield-gain', (fx, s, c) => {
  const life = (s.lifeMs ?? 1100) / 1000;
  const color = s.color ?? '#7cc8ff';
  const radius = s.radius ?? 0.9;
  const dome = fx.domes.acquire();
  Object.assign(dome, { active: true, age: 0, life, x: c.x, y: 0, z: 0, radius, color, pulses: 2 });
  const emblem = fx.emblems.acquire();
  Object.assign(emblem, { active: true, age: -life * 0.18, life: life * 0.82, x: c.x, y: radius * 1.12 + 0.28, z: 0.1, icon: 'shield', color, size: 0.46 });
  const ring = fx.rings.acquire();
  Object.assign(ring, { active: true, age: 0, life: life * 0.6, x: c.x, y: 0.01, z: 0, radius: radius * 1.35, width: 0.07, color, plane: 'floor', inward: false });
  const n = fx.scaled(s.count ?? 12, c.intensity);
  const colors = s.colors || [color, '#e8f6ff', '#ffffff'];
  for (let i = 0; i < n; i += 1) {
    const a = c.rng.range(0, TAU);
    const r = radius * c.rng.range(0.4, 1);
    V.x = c.x + Math.cos(a) * r;
    V.y = c.rng.range(0.1, radius);
    V.z = Math.sin(a) * r * 0.5 + 0.2;
    V.vx = 0;
    V.vy = c.rng.range(0.3, 0.7);
    V.vz = 0;
    V.gravity = 0;
    V.drag = 0.8;
    V.life = life * c.rng.range(0.5, 0.9);
    V.size = (s.size ?? 0.08) * c.rng.range(0.7, 1.3);
    V.grow = 0.5;
    V.rot = 0;
    V.spin = c.rng.range(-2, 2);
    V.phase = c.rng.range(0, TAU);
    V.delay = c.rng.range(0, life * 0.35);
    V.tx = undefined;
    V.ty = undefined;
    V.tz = undefined;
    V.color = c.rng.pick(colors);
    V.shape = 'star';
    V.flags = ParticleFlag.Additive | ParticleFlag.Twinkle;
    fx.emit(fx.particles, V);
  }
  const g = fx.glows.acquire();
  Object.assign(g, { active: true, age: 0, life: life * 0.8, x: c.x, y: radius * 0.5, z: 0.2, radius: radius * 1.4, color, intensity: 0.55 });
});

/**
 * Celebration: a few firework bursts of sparks and stars around the effect point, one after another.
 * Parameters: count (particles in all), colors, radius (spread), size, speed, lifeMs.
 */
registerComponent('fireworks', (fx, s, c) => {
  const total = fx.scaled(s.count ?? 48, c.intensity);
  const bursts = Math.max(2, Math.min(5, Math.round((s.count ?? 48) / 14)));
  const per = Math.max(3, Math.floor(total / bursts));
  const colors = s.colors || ['#ffd166', '#ffffff', '#f15bb5', '#4cc9f0'];
  const spread = s.radius ?? 1.6;
  const life = (s.lifeMs ?? 900) / 1000;
  for (let b = 0; b < bursts; b += 1) {
    const x = c.x + c.rng.range(-spread, spread);
    const y = c.y + c.rng.range(0.2, spread * 0.7);
    const delay = b * 0.16 + c.rng.range(0, 0.06);
    const burstColors = [c.rng.pick(colors), c.rng.pick(colors), '#ffffff'];
    popBurst(fx, c, per, x, y, c.z, burstColors, s.speed ?? 2.6, delay, life, s.size ?? 0.08, b % 2 === 0 ? 'spark' : 'star');
    const g = fx.glows.acquire();
    Object.assign(g, { active: true, age: -delay, life: life * 0.6, x, y, z: c.z, radius: 0.9, color: burstColors[0], intensity: 0.8 });
    const ring = fx.rings.acquire();
    Object.assign(ring, { active: true, age: -delay, life: 0.45, x, y, z: c.z, radius: 0.7, width: 0.05, color: burstColors[0], plane: 'screen', inward: false });
  }
});

// Idle components describe looping stone states read by the scene; playing them once is a no-op.
registerComponent('pulse', () => {});
registerComponent('shimmer', () => {});
