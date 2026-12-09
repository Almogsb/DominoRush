// Fixed-capacity particle pool stored as a struct of typed arrays. Emitting and updating never
// allocate; when the pool is full new particles are dropped, so heavy moments degrade gracefully
// instead of growing memory or frame time.

import { ParticleFlag } from '../shared/particle-format.js';

export { ParticleFlag, palette, paletteIndex, shapeIndex } from '../shared/particle-format.js';

const FIELDS = ['x', 'y', 'z', 'vx', 'vy', 'vz', 'gravity', 'drag', 'age', 'life', 'size', 'grow', 'rot', 'spin', 'phase', 'sx', 'sy', 'sz', 'tx', 'ty', 'tz'];

export class ParticlePool {
  constructor(capacity) {
    this.capacity = 0;
    this.count = 0;
    this.dropped = 0;
    this.resize(capacity);
  }

  resize(capacity) {
    const size = Math.max(0, Math.floor(capacity));
    if (size === this.capacity) {
      return;
    }
    for (const field of FIELDS) {
      this[field] = new Float32Array(size);
    }
    this.color = new Uint16Array(size);
    this.shape = new Uint8Array(size);
    this.flags = new Uint8Array(size);
    this.capacity = size;
    this.count = 0;
  }

  get free() {
    return this.capacity - this.count;
  }

  /** p is a caller-owned scratch object; returns false when the pool is full. */
  emit(p) {
    if (this.count >= this.capacity) {
      this.dropped += 1;
      return false;
    }
    const i = this.count;
    this.count += 1;
    this.x[i] = p.x;
    this.y[i] = p.y;
    this.z[i] = p.z || 0;
    this.vx[i] = p.vx || 0;
    this.vy[i] = p.vy || 0;
    this.vz[i] = p.vz || 0;
    this.gravity[i] = p.gravity || 0;
    this.drag[i] = p.drag || 0;
    this.age[i] = p.delay ? -p.delay : 0;
    this.life[i] = Math.max(0.016, p.life);
    this.size[i] = p.size;
    this.grow[i] = p.grow === undefined ? 1 : p.grow;
    this.rot[i] = p.rot || 0;
    this.spin[i] = p.spin || 0;
    this.phase[i] = p.phase || 0;
    this.sx[i] = p.x;
    this.sy[i] = p.y;
    this.sz[i] = p.z || 0;
    this.tx[i] = p.tx === undefined ? p.x : p.tx;
    this.ty[i] = p.ty === undefined ? p.y : p.ty;
    this.tz[i] = p.tz === undefined ? p.z || 0 : p.tz;
    this.color[i] = p.color;
    this.shape[i] = p.shape;
    this.flags[i] = p.flags || 0;
    return true;
  }

  update(dt) {
    let i = 0;
    while (i < this.count) {
      const age = this.age[i] + dt;
      if (age >= this.life[i]) {
        this.removeAt(i);
        continue;
      }
      this.age[i] = age;
      if (age < 0) {
        i += 1;
        continue;
      }
      const flags = this.flags[i];
      if (flags & ParticleFlag.Homing) {
        const t = age / this.life[i];
        const e = t < 0.5 ? 2 * t * t : 1 - 2 * (1 - t) * (1 - t);
        const swirl = Math.sin(t * Math.PI) * 0.35;
        const dx = this.tx[i] - this.sx[i];
        const dy = this.ty[i] - this.sy[i];
        this.x[i] = this.sx[i] + dx * e - dy * swirl * (1 - e);
        this.y[i] = this.sy[i] + dy * e + dx * swirl * (1 - e);
        this.z[i] = this.sz[i] + (this.tz[i] - this.sz[i]) * e;
      } else {
        const damping = Math.exp(-this.drag[i] * dt);
        this.vx[i] *= damping;
        this.vy[i] = (this.vy[i] - this.gravity[i] * dt) * damping;
        this.vz[i] *= damping;
        this.x[i] += this.vx[i] * dt;
        this.y[i] += this.vy[i] * dt;
        this.z[i] += this.vz[i] * dt;
        if (flags & ParticleFlag.Sway) {
          this.x[i] += Math.sin(age * 5 + this.phase[i]) * 0.25 * dt;
        }
        if ((flags & ParticleFlag.Bounce) && this.y[i] < 0) {
          this.y[i] = 0;
          this.vy[i] = -this.vy[i] * 0.35;
          this.vx[i] *= 0.6;
          this.spin[i] *= 0.5;
        }
      }
      this.rot[i] += this.spin[i] * dt;
      i += 1;
    }
  }

  removeAt(i) {
    const last = this.count - 1;
    if (i !== last) {
      for (const field of FIELDS) {
        this[field][i] = this[field][last];
      }
      this.color[i] = this.color[last];
      this.shape[i] = this.shape[last];
      this.flags[i] = this.flags[last];
    }
    this.count = last;
  }

  clear() {
    this.count = 0;
  }
}
