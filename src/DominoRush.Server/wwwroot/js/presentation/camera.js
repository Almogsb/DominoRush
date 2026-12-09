// Camera controller. Building uses a first-person pose: the eye stands just behind the newest stone
// and looks straight along the row, so only that stone is seen; it steps back one slot per placed
// stone, so the row can grow without limit. The TOPPLE uses a side pose (sequence framing, follow,
// zoom, focus on special stones, shake and roll). Every move between poses is smooth. It only
// produces camera parameters; every renderer projects with shared/projection.js.

import { DEG, clamp, clamp01, damp, ease, lerp, wobble } from '../shared/math.js';

const POSE_KEYS = ['focusX', 'focusY', 'focusZ', 'distance', 'yawDeg', 'elevationDeg', 'fovDeg', 'roll'];
const SETTLED = { focusX: 0.002, focusY: 0.002, focusZ: 0.002, distance: 0.002, yawDeg: 0.05, elevationDeg: 0.05, fovDeg: 0.05, roll: 0.0005 };

export class CameraController {
  constructor(theme) {
    this.settings = theme.camera;
    this.firstPerson = theme.camera.firstPerson;
    this.spacing = theme.stone.spacing;
    this.cooldownMs = theme.timing.focusCooldownMs;
    this.viewportWidth = 960;
    this.viewportHeight = 320;
    this.reducedMotion = false;
    this.state = {
      focusX: 0,
      focusY: this.settings.focusHeight,
      focusZ: 0,
      distance: 10,
      yawDeg: 0,
      elevationDeg: this.settings.elevationDeg,
      fovDeg: this.settings.fovDeg,
      roll: 0,
      shakeX: 0,
      shakeY: 0,
    };
    this.target = { focusX: 0, focusY: this.settings.focusHeight, focusZ: 0, distance: 10, yawDeg: 0, elevationDeg: this.settings.elevationDeg, fovDeg: this.settings.fovDeg, roll: 0 };
    this.tween = null;
    this.pulse = null;
    this.shakeAmplitude = 0;
    this.shakeAge = 0;
    this.shakeLife = 0;
    this.shakeSeed = 0;
    this.lastFocusAt = -Infinity;
    this.clock = 0;
    this.setTarget(this.sidePose(0, this.defaultWidth()), true);
  }

  setViewport(width, height) {
    this.viewportWidth = Math.max(1, width);
    this.viewportHeight = Math.max(1, height);
  }

  get aspect() {
    return this.viewportWidth / this.viewportHeight;
  }

  stoneX(position) {
    return position * this.spacing;
  }

  /** Eye distance at which `width` world units fill the view horizontally. */
  distanceForWidth(width, fovDeg = this.settings.fovDeg) {
    return width / 2 / (Math.tan((fovDeg * DEG) / 2) * this.aspect);
  }

  /** World width visible at the focus point right now. */
  get visibleWidth() {
    return 2 * this.state.distance * Math.tan((this.state.fovDeg * DEG) / 2) * this.aspect;
  }

  minWidth() {
    // Wide, short viewports must still show the stones plus room above them for effects.
    return Math.max(this.settings.minVisibleStones * this.spacing, this.aspect * this.settings.minVisibleHeight);
  }

  maxWidth() {
    return Math.max(this.settings.maxVisibleStones * this.spacing, this.minWidth());
  }

  /** Default side zoom: stones keep a readable on-screen size on every viewport width. */
  defaultWidth() {
    const stones = this.viewportWidth / this.settings.stonePixelSpacing;
    return clamp(clamp(stones, this.settings.minVisibleStones, this.settings.maxVisibleStones) * this.spacing, this.minWidth(), this.maxWidth());
  }

  /** Whether the whole range fits the side view at a zoom no wider than the configured maximum. */
  fits(firstPosition, lastPosition, padding = 1.2) {
    return this.stoneX(lastPosition) - this.stoneX(firstPosition) + padding * 2 <= this.maxWidth();
  }

  /** Side pose that shows `width` world units around focusX. */
  sidePose(focusX, width) {
    const s = this.settings;
    return {
      focusX,
      focusY: s.focusHeight,
      focusZ: 0,
      distance: this.distanceForWidth(clamp(width, this.minWidth(), this.maxWidth()), s.fovDeg),
      yawDeg: 0,
      elevationDeg: s.elevationDeg,
      fovDeg: s.fovDeg,
      roll: 0,
    };
  }

  /**
   * First-person pose for a sequence of `count` stones: the eye stands behind the newest stone and
   * looks along the row. An empty row is framed like a row of one, so the first stone needs no move.
   */
  firstPersonPose(count) {
    const fp = this.firstPerson;
    return {
      focusX: this.stoneX(Math.max(count, 1) - 1) - fp.lead,
      focusY: fp.focusHeight,
      focusZ: 0,
      distance: fp.distance,
      yawDeg: fp.yawDeg,
      elevationDeg: fp.elevationDeg,
      fovDeg: fp.fovDeg,
      roll: 0,
    };
  }

  /** Building view: first person when enabled by the theme, otherwise the side framing. */
  frameBuilding(count, immediate = false) {
    if (this.firstPerson.enabled) {
      this.setTarget(this.firstPersonPose(count), immediate);
    } else {
      this.frameSequence(count, immediate);
    }
  }

  /** Side building view: the whole sequence while it fits, otherwise its end and the next slot. */
  frameSequence(count, immediate = false) {
    const width = this.defaultWidth();
    const margin = this.spacing * 1.2;
    const nextSlot = this.stoneX(count);
    const startAligned = this.stoneX(0) - margin + width / 2;
    const endAnchored = nextSlot - (this.settings.followAnchor - 0.5) * width;
    const fits = nextSlot - this.stoneX(0) + margin * 2 <= width;
    this.setTarget(this.sidePose(fits ? startAligned : Math.max(startAligned, endAnchored), width), immediate);
  }

  frameRange(firstPosition, lastPosition, immediate = false, padding = 1.2) {
    const x0 = this.stoneX(firstPosition) - padding;
    const x1 = this.stoneX(lastPosition) + padding;
    this.setTarget(this.sidePose((x0 + x1) / 2, x1 - x0), immediate);
  }

  /** Side view: keeps world x at the given screen fraction while following the falling front. */
  follow(x, anchor = 0.6, width = this.visibleWidth) {
    const clamped = clamp(width, this.minWidth(), this.maxWidth());
    this.target.focusX = x - (anchor - 0.5) * clamped;
    this.target.distance = this.distanceForWidth(clamped, this.target.fovDeg);
  }

  setTarget(pose, immediate = false) {
    for (const key of POSE_KEYS) {
      if (pose[key] !== undefined) {
        this.target[key] = pose[key];
      }
    }
    if (immediate || this.reducedMotion) {
      this.snap();
    }
  }

  /** Eased move over a fixed duration; used for the TOPPLE reveal. */
  tweenTo(pose, durationMs) {
    this.setTarget(pose);
    if (durationMs <= 0 || this.reducedMotion) {
      this.snap();
      return;
    }
    const from = {};
    const to = {};
    for (const key of POSE_KEYS) {
      from[key] = this.state[key];
      to[key] = this.target[key];
    }
    this.tween = { from, to, age: 0, life: durationMs };
  }

  snap() {
    this.tween = null;
    for (const key of POSE_KEYS) {
      this.state[key] = this.target[key];
    }
  }

  /** Temporary push-in on a special stone; rate limited so long chains stay readable. */
  focus(x, zoom, lifeMs, now) {
    if (this.reducedMotion || now - this.lastFocusAt < this.cooldownMs) {
      return false;
    }
    this.lastFocusAt = now;
    this.pulse = { x, zoom: clamp(zoom, 0.5, 1), age: 0, life: Math.max(100, lifeMs || 500) };
    return true;
  }

  shake(amplitude, lifeMs) {
    if (this.reducedMotion) {
      return;
    }
    this.shakeAmplitude = Math.min(this.settings.maxShake, Math.max(this.shakeAmplitude * (1 - this.shakeAge / Math.max(1, this.shakeLife)), amplitude));
    this.shakeAge = 0;
    this.shakeLife = Math.max(60, lifeMs || 200);
    this.shakeSeed += 1.7;
  }

  setRoll(radians) {
    this.target.roll = this.reducedMotion ? 0 : radians;
  }

  update(dtMs) {
    const dt = dtMs / 1000;
    this.clock += dt;
    if (this.tween) {
      const t = this.tween;
      t.age += dtMs;
      const u = ease.inOutCubic(clamp01(t.age / t.life));
      for (const key of POSE_KEYS) {
        this.state[key] = lerp(t.from[key], t.to[key], u);
      }
      if (t.age >= t.life) {
        this.tween = null;
      }
    } else {
      let focusX = this.target.focusX;
      let distance = this.target.distance;
      if (this.pulse) {
        const p = this.pulse;
        p.age += dtMs;
        const k = Math.sin(Math.PI * clamp01(p.age / p.life));
        focusX = lerp(focusX, p.x, k * 0.5);
        distance *= lerp(1, p.zoom, k);
        if (p.age >= p.life) {
          this.pulse = null;
        }
      }
      const move = this.settings.stiffness;
      const turn = this.settings.zoomStiffness;
      this.state.focusX = damp(this.state.focusX, focusX, move, dt);
      this.state.focusY = damp(this.state.focusY, this.target.focusY, move, dt);
      this.state.focusZ = damp(this.state.focusZ, this.target.focusZ, move, dt);
      this.state.distance = damp(this.state.distance, distance, turn, dt);
      this.state.yawDeg = damp(this.state.yawDeg, this.target.yawDeg, turn, dt);
      this.state.elevationDeg = damp(this.state.elevationDeg, this.target.elevationDeg, turn, dt);
      this.state.fovDeg = damp(this.state.fovDeg, this.target.fovDeg, turn, dt);
      this.state.roll = damp(this.state.roll, this.target.roll, 4, dt);
    }

    if (this.shakeAge < this.shakeLife) {
      this.shakeAge += dtMs;
      const decay = 1 - clamp01(this.shakeAge / this.shakeLife);
      const amplitude = this.shakeAmplitude * decay * decay;
      this.state.shakeX = wobble(this.clock * 38, this.shakeSeed) * amplitude;
      this.state.shakeY = wobble(this.clock * 45, this.shakeSeed + 3.1) * amplitude * 0.7;
    } else {
      this.state.shakeX = 0;
      this.state.shakeY = 0;
      this.shakeAmplitude = 0;
    }
  }

  get isMoving() {
    if (this.tween !== null || this.pulse !== null || this.shakeAge < this.shakeLife) {
      return true;
    }
    for (const key of POSE_KEYS) {
      if (Math.abs(this.state[key] - this.target[key]) > SETTLED[key]) {
        return true;
      }
    }
    return false;
  }
}
