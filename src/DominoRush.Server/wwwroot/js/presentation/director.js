// Presentation director: plays cue scripts and PLACE entrances on the scene, camera, effects, wallet
// display and sound, and produces one read-only frame snapshot per tick for a rendering adapter.
//
// It is driven by update(now) with a caller-supplied clock, does not touch the DOM, network or
// storage, and never decides a game result: rewards come from the committed run, and the wallet
// display only interpolates towards the committed wallet (see hud.js).

import { CueKind, PresentationMode, buildPlaceCue, buildToppleScript } from './cues.js';
import { CameraController } from './camera.js';
import { Effects } from './effects.js';
import { Scene } from './scene.js';
import { WalletDisplay } from './hud.js';
import { rewardStyle } from './theme.js';
import { clamp, createRng, hashString } from '../shared/math.js';
import { NEAR_PLANE, createView, distanceOf, planeRangeX, project, updateView } from '../shared/projection.js';

const LITE_POWER = Object.freeze([Object.freeze({ component: 'glow', radius: 0.8, intensity: 0.6, lifeMs: 320, count: 0, size: 0.08 })]);
const FULL_POWER_PER_WINDOW = Object.freeze({ low: 3, medium: 5, high: 8 });
const POWER_WINDOW_MS = 200;
// A stone in the player's hand starts at least this far from the eye.
const HAND_CLEARANCE = 1.1;
// Phase 4 progression colours: Charge is the energy of the HUD meter, Legacy items are gold.
const CHARGE_COLOR = '#2ee6ff';
const LEGACY_COLOR = '#ffd166';

export function formatAmount(amount) {
  return String(amount).replace(/\B(?=(\d{3})+(?!\d))/g, ',');
}

// The four HUD pills are narrow, so a wallet past a million keeps a short suffix instead of
// squeezing or cutting the number. Smaller amounts stay exact.
export function formatHudAmount(amount) {
  if (!Number.isFinite(amount) || Math.abs(amount) < 1_000_000) {
    return formatAmount(amount);
  }
  const [suffix, size] = Math.abs(amount) >= 1_000_000_000 ? ['B', 1_000_000_000] : ['M', 1_000_000];
  const value = amount / size;
  const digits = Math.abs(value) >= 100 ? 0 : 1;
  return `${value.toFixed(digits).replace(/\.0$/, '')}${suffix}`;
}

export class Director {
  /**
   * @param options.theme normalized theme (presentation/theme.js)
   * @param options.sound optional sink with play(name, intensity)
   * @param options.canvasRect optional () => { left, top } of the world canvas in viewport pixels
   * @param options.anchors optional () => { [rewardType]: { x, y } } HUD targets in viewport pixels
   */
  constructor({ theme, sound = null, canvasRect = null, anchors = null, reducedMotion = false }) {
    this.theme = theme;
    this.sound = sound;
    this.canvasRect = canvasRect;
    this.anchors = anchors;
    this.scene = new Scene(theme);
    this.camera = new CameraController(theme);
    this.effects = new Effects(theme);
    this.wallet = new WalletDisplay();
    this.effects.onFlightArrived = (flight) => {
      this.wallet.credit(flight.rewardType, flight.share);
      if (this.onFlightArrived) {
        this.onFlightArrived(flight.rewardType);
      }
    };
    this.view = createView();
    this.viewport = { width: 960, height: 300 };
    this.time = 0;
    this.realTime = 0;
    this.lastNow = null;
    this.slowmo = null;
    this.slowmoSpent = 0;
    this.playback = null;
    this.comboBanner = null;
    this.phase = 'building';
    this.buildingViews = [];
    this.pendingEntries = new Set();
    this.resetResolve = null;
    this.initialized = false;
    this.qualityTier = 'high';
    this.quality = theme.quality.high;
    this.onCue = null;
    this.onFlightArrived = null;
    this.stats = this.newStats();
    this.point = { x: 0, y: 0, z: 0, k: 1, depth: 1 };
    this.range = [0, 0];
    this.neighborOut = { x: 0, y: 0, topX: 0, topY: 0, stone: null };
    this.ctx = {
      x: 0, y: 0, z: 0, baseX: 0, topX: 0, topY: 0, index: 0, stone: null, preset: null, intensity: 1,
      rng: createRng(1), camera: this.camera, scene: this.scene, reducedMotion: false, allowCamera: true, now: 0,
      neighbor: (k) => this.neighbor(k),
      requestSlowmo: (scale, lifeMs) => this.requestSlowmo(scale, lifeMs),
    };
    this.frame = {
      time: 0, realTime: 0, width: 960, height: 300, camera: this.camera.state, view: this.view, scene: this.scene,
      stones: this.scene.stones, first: 0, last: -1, effects: this.effects, theme, quality: this.quality,
      slowmo: 0, phase: this.phase, emptyHint: null, reducedMotion: false, far: 100, fogStart: 40, nextSlot: null,
    };
    this.setQuality('high');
    this.setReducedMotion(reducedMotion);
  }

  newStats() {
    return { cues: 0, presented: new Map(), powerFull: 0, powerLite: 0, peakParticles: 0, peakFlights: 0, slowmoMs: 0 };
  }

  setQuality(tier) {
    const quality = this.theme.quality[tier] ? tier : 'medium';
    this.qualityTier = quality;
    this.quality = this.theme.quality[quality];
    this.effects.setQuality(this.quality);
    this.frame.quality = this.quality;
  }

  setReducedMotion(on) {
    this.reducedMotion = on === true;
    this.scene.reducedMotion = this.reducedMotion;
    this.camera.reducedMotion = this.reducedMotion;
    this.ctx.reducedMotion = this.reducedMotion;
    this.frame.reducedMotion = this.reducedMotion;
  }

  setViewport(width, height) {
    this.viewport.width = Math.max(1, width);
    this.viewport.height = Math.max(1, height);
    this.camera.setViewport(this.viewport.width, this.viewport.height);
    if (this.phase === 'building') {
      this.camera.frameBuilding(this.scene.stones.length, !this.initialized);
    }
  }

  // ---- Building (PLACE) ------------------------------------------------------------------

  /** Authoritative building sequence (bootstrap). Shown without animation. */
  showSequence(stones) {
    this.buildingViews = stones.slice();
    if (this.phase !== 'building') {
      return;
    }
    this.scene.sync(this.buildingViews, null);
    this.camera.frameBuilding(this.scene.stones.length, !this.initialized);
    this.initialized = true;
  }

  /** A stone the server already placed and persisted: animate its entrance. */
  placeStone(stone, { mode = PresentationMode.Normal, fastSpeedFactor = 0.4 } = {}) {
    if (!this.buildingViews.some((s) => s.instanceId === stone.instanceId)) {
      this.buildingViews = [...this.buildingViews, stone];
    }
    if (this.phase !== 'building') {
      this.pendingEntries.add(stone.instanceId);
      return;
    }
    const cue = buildPlaceCue(stone, { mode, fastSpeedFactor, timing: this.theme.timing });
    this.scene.add(stone, this.entryFor(stone, cue.durationMs));
    this.camera.frameBuilding(this.scene.stones.length);
    this.initialized = true;
    this.notify(cue);
    this.playSound('place', 1);
  }

  /**
   * Entrance of a placed stone. In first person it is brought in from the player's hand at the side
   * of the view, face turned to the eye, and set down in the front slot while the camera steps back
   * one slot (so the previous stone moves away and ends up hidden behind it). Otherwise it drops in.
   */
  entryFor(stone, duration) {
    const entry = { start: this.time, duration, landed: false };
    const fp = this.theme.camera.firstPerson;
    if (!fp.enabled || duration <= 0) {
      return entry;
    }
    const v = this.view;
    const slotX = this.scene.stoneX(stone.position);
    const away = Math.hypot(v.ex - slotX, v.ez) || 1;
    const tx = (v.ex - slotX) / away;
    const tz = v.ez / away;
    // Towards the eye, but never closer to it than HAND_CLEARANCE; then out to the player's side.
    const reach = Math.min(fp.handReach * away, Math.max(0, away - HAND_CLEARANCE));
    const x = tx * reach + tz * fp.handSide;
    const z = tz * reach - tx * fp.handSide;
    entry.from = { x, y: fp.handLift, z };
    // The end face, which the eye sees in first person, is turned towards the eye while held.
    entry.hold = { yaw: Math.atan2(-(v.ez - z), v.ex - (slotX + x)) * 0.9, pitch: -0.12, roll: -0.18 };
    return entry;
  }

  // ---- TOPPLE ------------------------------------------------------------------------------

  /**
   * Plays a committed run. Throws PresentationError when the run cannot be presented faithfully;
   * the caller then shows the saved summary without animation.
   * @param options.grants true for a fresh TOPPLE response, false for a saved replay (nothing is granted)
   * @param options.walletStart wallet displayed before the run (fresh TOPPLE only)
   */
  playTopple(run, { mode, fastSpeedFactor = 0.4, grants = false, walletStart = [] }) {
    const script = buildToppleScript(run, { mode, fastSpeedFactor, timing: this.theme.timing });
    return this.playScript(script, { grants, walletStart });
  }

  /**
   * Plays a script built by buildToppleScript (optionally extended with cue kinds that later
   * timelines will produce, such as ComboBonus and ChainReaction).
   */
  playScript(script, { grants = false, walletStart = [] } = {}) {
    if (this.playback) {
      this.completePlayback(true);
    }
    this.cancelReset();
    if (!this.scene.sameStones(script.stones)) {
      this.scene.setStones(script.stones);
    }
    this.effects.deliverAll();
    this.effects.clear();
    this.slowmo = null;
    this.slowmoSpent = 0;
    this.stats = this.newStats();
    this.phase = 'toppling';
    this.runSeed = hashString(script.runId || 'run');
    if (grants) {
      this.wallet.beginReveal(walletStart, script.walletAfter, script.totals);
    }
    let resolve;
    const done = new Promise((r) => {
      resolve = r;
    });
    const n = script.stones.length;
    this.playback = {
      script, t: 0, index: 0, grants, resolve, finished: false,
      fits: this.camera.fits(0, n - 1), windowStart: -Infinity, windowCount: 0,
    };
    this.scene.beginTopple(script.falls, script.fallDurationMs);
    if (script.speed === 0) {
      this.completePlayback(true);
    }
    return { done, skip: () => this.skip(), script };
  }

  /** Jumps to the final state of the run being presented; rewards stay exactly as committed. */
  skip() {
    if (this.playback && !this.playback.finished) {
      this.completePlayback(true);
    }
  }

  get playing() {
    return this.playback !== null;
  }

  completePlayback(skipped) {
    const p = this.playback;
    if (!p || p.finished) {
      return;
    }
    p.finished = true;
    this.effects.deliverAll();
    this.scene.settleFallen();
    if (skipped) {
      this.effects.clear();
      this.slowmo = null;
      this.frameEnd(true);
    }
    if (p.grants) {
      this.wallet.finish();
    }
    this.camera.setRoll(0);
    this.phase = 'toppled';
    this.playback = null;
    p.resolve({ skipped });
  }

  /** After the summary: the fallen sequence sinks away and the building sequence returns. */
  finishTopple() {
    this.skip();
    if (this.phase !== 'toppled') {
      return Promise.resolve();
    }
    this.phase = 'resetting';
    const duration = this.reducedMotion ? 0 : this.theme.timing.resetMs;
    this.scene.beginReset(this.time, duration);
    const done = new Promise((resolve) => {
      this.resetResolve = resolve;
    });
    if (duration === 0) {
      this.completeReset();
    }
    return done;
  }

  cancelReset() {
    if (this.phase === 'resetting') {
      this.completeReset();
    }
  }

  completeReset() {
    this.phase = 'building';
    this.scene.clear();
    const entry = (view) => (this.pendingEntries.has(view.instanceId)
      ? this.entryFor(view, Math.round(this.theme.timing.placeEntryMs * 0.8))
      : { start: this.time, duration: 220, landed: false, fade: true });
    this.scene.sync(this.buildingViews, entry);
    this.pendingEntries.clear();
    this.camera.frameBuilding(this.scene.stones.length);
    const resolve = this.resetResolve;
    this.resetResolve = null;
    if (resolve) {
      resolve();
    }
  }

  // ---- Frame loop --------------------------------------------------------------------------

  /** Advances the presentation to `now` (milliseconds from the caller's clock) and returns the frame. */
  update(now) {
    const dtReal = this.lastNow === null ? 16 : clamp(now - this.lastNow, 0, 100);
    this.lastNow = now;
    this.realTime += dtReal;
    let scale = 1;
    if (this.slowmo) {
      this.slowmo.remaining -= dtReal;
      this.slowmoSpent += dtReal;
      this.stats.slowmoMs += dtReal;
      if (this.slowmo.remaining <= 0) {
        this.slowmo = null;
      } else {
        scale = this.slowmo.scale;
      }
    }
    const dt = dtReal * scale;
    this.time += dt;
    this.camera.update(dtReal);
    updateView(this.view, this.camera.state, this.viewport.width, this.viewport.height);

    this.scene.updateEntries(this.time);
    for (const entity of this.scene.landed) {
      this.landed(entity);
    }
    if (this.playback) {
      this.advance(dt);
    }
    if (this.phase === 'resetting') {
      const finished = this.scene.updateReset(this.time);
      for (const entity of this.scene.sunk) {
        if (this.isVisible(entity)) {
          this.fill(entity, 1, 'reset');
          this.effects.play(this.theme.events.reset, this.ctx);
        }
      }
      if (finished) {
        this.completeReset();
      }
    }
    this.scene.updateOverlays(dt);
    this.effects.update(dt);
    this.stats.peakParticles = Math.max(this.stats.peakParticles, this.effects.particles.count);
    this.stats.peakFlights = Math.max(this.stats.peakFlights, this.effects.activeFlights);
    return this.buildFrame();
  }

  get animating() {
    const fx = this.effects;
    return this.playback !== null
      || this.phase === 'resetting'
      || this.slowmo !== null
      || this.scene.animating
      || this.camera.isMoving
      || fx.particles.count > 0
      || fx.overlay.count > 0
      || fx.activeFlights > 0
      || fx.popups.activeCount > 0
      || fx.banners.activeCount > 0
      || fx.rings.activeCount > 0
      || fx.glows.activeCount > 0
      || fx.rays.activeCount > 0
      || fx.arcs.activeCount > 0
      || fx.beams.activeCount > 0
      || fx.flashes.activeCount > 0;
  }

  buildFrame() {
    const f = this.frame;
    f.time = this.time;
    f.realTime = this.realTime;
    f.width = this.viewport.width;
    f.height = this.viewport.height;
    f.stones = this.scene.stones;
    // Virtualization: only the stones inside the view (and nearer than the far limit) are drawn.
    const far = this.farDistance();
    planeRangeX(this.view, 0, far, this.range);
    const [first, last] = this.scene.visibleRange(this.range[0], this.range[1]);
    f.first = first;
    f.last = last;
    f.far = far;
    f.fogStart = far * this.theme.camera.firstPerson.fogStart;
    // The ghost of the next stone is shown where it cannot stand in front of a placed stone.
    const n = this.scene.stones.length;
    f.nextSlot = this.phase === 'building' && (!this.theme.camera.firstPerson.enabled || n === 0) ? this.scene.stoneX(n) : null;
    f.slowmo = this.slowmo ? 1 - this.slowmo.scale : 0;
    f.phase = this.phase;
    f.emptyHint = this.phase === 'building' && this.scene.stones.length === 0 ? 'Tap PLACE' : null;
    return f;
  }

  // ---- Cue handling ------------------------------------------------------------------------

  advance(dt) {
    const p = this.playback;
    p.t += dt;
    const cues = p.script.cues;
    while (p.index < cues.length && cues[p.index].atMs <= p.t) {
      const cue = cues[p.index];
      p.index += 1;
      this.fire(cue);
      if (this.playback !== p) {
        return;
      }
    }
    this.scene.updateFalls(p.t);
    if (p.index >= cues.length && p.t >= p.script.durationMs) {
      this.completePlayback(false);
    }
  }

  notify(cue) {
    this.stats.cues += 1;
    if (this.onCue) {
      this.onCue(cue);
    }
  }

  fire(cue) {
    this.notify(cue);
    switch (cue.kind) {
      case CueKind.CameraReveal:
        this.reveal(cue);
        break;
      case CueKind.StonePush: {
        const entity = this.scene.stones[cue.position];
        if (entity) {
          this.fill(entity, 1, 'push');
          this.ctx.x = this.scene.pivotX(entity.position) - this.scene.width * 1.1;
          this.effects.play(this.theme.events.push, this.ctx);
          this.playSound('push', 1);
        }
        break;
      }
      case CueKind.StoneFall:
        if (!this.playback.fits) {
          this.camera.follow(this.scene.stoneX(cue.position), 0.55, this.camera.defaultWidth() * 1.15);
        }
        this.playSound('fall', 1);
        break;
      case CueKind.MysterySuspense: {
        const entity = this.scene.stones[cue.position];
        if (entity && this.isVisible(entity)) {
          this.fill(entity, 1, 'suspense');
          this.effects.play(entity.preset.suspense, this.ctx);
          this.playSound('suspense', 1);
        }
        break;
      }
      case CueKind.StonePower:
        this.power(cue);
        break;
      case CueKind.Reward:
        this.reward(cue, false);
        break;
      case CueKind.MysteryReveal:
        this.reward(cue, true);
        break;
      case CueKind.ComboBonus:
        this.combo(cue);
        break;
      case CueKind.ChainReaction:
        this.chain(cue);
        break;
      case CueKind.LegacyReveal:
        this.legacyReveal(cue);
        break;
      case CueKind.BonusStage:
        this.bonusStage(cue);
        break;
      case CueKind.ChargeAward:
        this.chargeAward(cue);
        break;
      case CueKind.AttackCharge:
        this.battleGrant(`Attack ready x${cue.multiplier}!`, '#ff5a4f', this.theme.events.attackCharge);
        break;
      case CueKind.ShieldGain:
        this.battleGrant(`+${cue.amount} shield${cue.amount === 1 ? '' : 's'} (${cue.shieldsAfter})`, '#7cc8ff', this.theme.events.shieldGain);
        break;
      case CueKind.Finale:
        this.finale(cue);
        break;
      default:
        break;
    }
  }

  /** The TOPPLE is watched from the side: the camera orbits out of the building view. */
  reveal(cue) {
    const n = this.scene.stones.length;
    let pose;
    if (this.playback.fits) {
      const x0 = this.scene.stoneX(0) - 1.2;
      const x1 = this.scene.stoneX(n - 1) + 1.2;
      pose = this.camera.sidePose((x0 + x1) / 2, x1 - x0);
    } else {
      const width = this.camera.defaultWidth() * 1.15;
      pose = this.camera.sidePose(this.scene.stoneX(0) + width * 0.25, width);
    }
    this.camera.tweenTo(pose, cue.durationMs);
  }

  power(cue) {
    const entity = this.scene.stones[cue.position];
    if (!entity || !this.isVisible(entity)) {
      return;
    }
    const p = this.playback;
    if (p.t - p.windowStart > POWER_WINDOW_MS) {
      p.windowStart = p.t;
      p.windowCount = 0;
    }
    p.windowCount += 1;
    const full = p.windowCount <= FULL_POWER_PER_WINDOW[this.qualityTier];
    this.fill(entity, 1, 'power');
    if (full) {
      this.stats.powerFull += 1;
      this.effects.play(entity.preset.power, this.ctx);
      if (entity.preset.highlight && this.ctx.allowCamera) {
        this.camera.focus(this.ctx.x, 0.88, 450, this.time);
      }
    } else {
      this.stats.powerLite += 1;
      this.effects.play(LITE_POWER, this.ctx);
    }
    this.playSound('power', full ? 1 : 0.4);
  }

  reward(cue, mystery) {
    const presented = this.stats.presented;
    presented.set(cue.entryId, (presented.get(cue.entryId) || 0) + 1);
    const entity = this.scene.stones[cue.position];
    const style = rewardStyle(this.theme, cue.rewardType);
    if (mystery && entity) {
      entity.revealedIcon = style.icon;
      entity.revealedColor = style.color;
    }
    const visible = entity !== undefined && this.isVisible(entity);
    if (visible) {
      this.fill(entity, 1, 'reward');
      this.effects.popup(this.ctx.topX, this.ctx.topY + 0.28, this.ctx.z + 0.3, `+${formatAmount(cue.amount)}`, style.icon, style.color, mystery);
    }
    if (this.playback.grants) {
      this.fly(cue, visible, style);
    }
    this.playSound(mystery ? 'reveal' : 'reward', mystery ? 1 : 0.6);
  }

  /** Coins and gems fly to the HUD; each flight carries an exact share of the committed amount. */
  fly(cue, visible, style) {
    const anchors = this.anchors ? this.anchors() : null;
    const anchor = anchors ? anchors[cue.rewardType] : null;
    const rect = this.canvasRect ? this.canvasRect() : null;
    if (!visible || !anchor || !rect || this.reducedMotion) {
      this.wallet.credit(cue.rewardType, cue.amount);
      return;
    }
    const speed = this.playback.script.speed;
    const icons = speed < 1 ? 1 : Math.min(3, 1 + Math.floor(Math.log10(cue.amount + 1)));
    project(this.view, this.ctx.topX, this.ctx.topY + 0.2, this.ctx.z + 0.2, this.point);
    const sx = rect.left + this.point.x;
    const sy = rect.top + this.point.y;
    const flightMs = this.theme.timing.rewardIconFlightMs * Math.max(0.6, speed);
    const base = Math.floor(cue.amount / icons);
    const remainder = cue.amount % icons;
    for (let i = 0; i < icons; i += 1) {
      const share = base + (i < remainder ? 1 : 0);
      if (share <= 0) {
        continue;
      }
      const jitter = (i - (icons - 1) / 2) * 14;
      if (!this.effects.flight(sx + jitter, sy - Math.abs(jitter) * 0.5, anchor.x, anchor.y, style.icon, style.color, flightMs, cue.rewardType, share, i * 70)) {
        this.wallet.credit(cue.rewardType, share);
      }
    }
  }

  /** Combination bonus emphasis (Phase 2 timelines). Its rewards arrive as Reward cues. */
  combo(cue) {
    const positions = Array.isArray(cue.positions) ? cue.positions : [];
    for (const position of positions) {
      const entity = this.scene.stones[position];
      if (entity) {
        entity.highlight = 1;
      }
    }
    const middle = this.scene.stones[positions[Math.floor(positions.length / 2)] ?? -1];
    if (middle) {
      this.fill(middle, 1, 'combo');
      this.effects.play(this.theme.events.comboBonus, this.ctx);
    }
    const items = (cue.amounts || []).map((a) => this.bannerItem(a));
    const lifeMs = 1100 * Math.max(0.5, this.playback ? this.playback.script.speed : 1);
    this.headline(cue.label || this.theme.text.combo, items, '#ffe66d', lifeMs);
    this.playSound('combo', 1);
  }

  /**
   * One headline banner at a time (combos and deep chain reactions): a headline shown while the previous one is
   * up re-pops it with its own text and items, so banners never stack.
   */
  headline(text, items, color, lifeMs) {
    const shown = this.comboBanner;
    if (shown && shown.banner.active && shown.banner.text === shown.text) {
      Object.assign(shown.banner, { age: 0, life: lifeMs / 1000, text, items, color });
      shown.text = text;
    } else {
      this.comboBanner = { banner: this.effects.banner(text, items, color, lifeMs), text };
    }
  }

  /** Chain reaction emphasis (Phase 3 timelines): energy propagates, intensity escalates with depth. */
  chain(cue) {
    const source = this.scene.stones[cue.sourcePosition];
    if (!source) {
      return;
    }
    const depth = Math.max(1, Math.min(8, Number(cue.depth) || 1));
    const intensity = 1 + Math.min(depth, 6) * 0.25;
    this.fill(source, intensity, 'chain');
    this.effects.play(this.theme.events.chainReaction, this.ctx);
    const sourceX = this.ctx.x;
    const sourceY = this.ctx.y;
    (cue.targetPositions || []).forEach((position, index) => {
      const target = this.scene.stones[position];
      if (!target) {
        return;
      }
      this.fill(target, intensity, `chain${index}`);
      const beam = this.effects.beams.acquire();
      Object.assign(beam, {
        active: true, age: -index * 0.08, life: 0.6, x: sourceX, y: sourceY, z: 0.35,
        bx: this.ctx.x, by: this.ctx.y, bz: 0.35, color: source.preset.glow, seed: index * 17.3,
      });
      target.highlight = 1;
      this.effects.play(target.preset.power, this.ctx);
    });
    // Only reactions set off by a replay (two or more levels deep) escalate the camera and the headline.
    if (depth >= 2) {
      if (!this.reducedMotion) {
        this.camera.setRoll((depth % 2 === 0 ? 1 : -1) * Math.min(depth, 4) * 0.012);
      }
      this.headline(this.theme.text.chain.replace('{depth}', String(depth)), [], source.preset.glow, 900 * Math.max(0.5, this.playback ? this.playback.script.speed : 1));
    }
    this.playSound('chain', intensity);
  }

  /** A Legacy stone shows the item it dropped (Phase 4); items are progression, never wallet grants. */
  legacyReveal(cue) {
    const entity = this.scene.stones[cue.position];
    if (!entity || !this.isVisible(entity)) {
      return;
    }
    this.fill(entity, 1, 'legacy');
    entity.highlight = 1;
    this.effects.play(entity.preset.power, this.ctx);
    this.effects.popup(this.ctx.topX, this.ctx.topY + 0.28, this.ctx.z + 0.3, cue.label, 'star', LEGACY_COLOR, true);
    this.playSound('reveal', 0.8);
  }

  /** One progression bonus stage after the last stone (Phase 4): a banner with exactly the committed grants. */
  bonusStage(cue) {
    const items = (cue.amounts || []).map((a) => this.bannerItem(a));
    const lifeMs = 1000 * Math.max(0.5, this.playback ? this.playback.script.speed : 1);
    this.headline(cue.label, items, '#ffe66d', lifeMs);
    const last = this.scene.stones[cue.position];
    if (last && this.isVisible(last)) {
      this.fill(last, 1, 'stage');
      this.effects.play(this.theme.events.comboBonus, this.ctx);
    }
    this.playSound('combo', 0.8);
  }

  /** The Topple Charge award (Phase 4): progression currency, shown as a banner; it never touches the wallet. */
  chargeAward(cue) {
    const lifeMs = 900 * Math.max(0.5, this.playback ? this.playback.script.speed : 1);
    this.headline(this.theme.text.charge.replace('{amount}', formatAmount(cue.amount)), [], CHARGE_COLOR, lifeMs);
    this.playSound('combo', 0.6);
  }

  /**
   * An attack charge or shields earned by the TOPPLE (continuation spec 2): a headline over the last stone and the
   * theme's effect for it, when the theme defines one. Neither is a wallet grant.
   */
  battleGrant(text, color, effect) {
    const lifeMs = 1000 * Math.max(0.5, this.playback ? this.playback.script.speed : 1);
    this.headline(text, [], color, lifeMs);
    const last = this.scene.stones[this.scene.stones.length - 1];
    if (Array.isArray(effect) && effect.length > 0 && last && this.isVisible(last)) {
      this.fill(last, 1, 'stage');
      this.effects.play(effect, this.ctx);
    }
    this.playSound('combo', 0.7);
  }

  finale(cue) {
    // The finale banner takes the place of a headline that is still up (cues hold it long enough).
    const shown = this.comboBanner;
    if (shown && shown.banner.active && shown.banner.text === shown.text) {
      shown.banner.active = false;
    }
    this.comboBanner = null;
    this.frameEnd(false);
    this.camera.setRoll(0);
    const c = this.ctx;
    c.x = this.camera.target.focusX;
    c.y = this.camera.state.focusY + 0.5;
    c.z = 0.4;
    c.baseX = c.x;
    c.topX = c.x;
    c.topY = c.y;
    c.stone = null;
    c.preset = this.theme.presets.default;
    c.intensity = 1;
    c.rng = createRng(this.runSeed ^ 0x5f3759df);
    c.now = this.time;
    c.allowCamera = false;
    this.effects.play(this.theme.events.finale, c);
    const title = this.theme.text.topple;
    const items = cue.totals.map((t) => this.bannerItem(t));
    if (Number.isSafeInteger(cue.charge) && cue.charge > 0) {
      items.push({ icon: 'bolt', color: CHARGE_COLOR, text: `+${formatAmount(cue.charge)}` });
    }
    this.effects.banner(title, items, '#ffe66d', cue.durationMs + 500);
    this.playSound('finale', 1);
  }

  bannerItem(amount) {
    const style = rewardStyle(this.theme, amount.rewardType);
    return { icon: style.icon, color: style.color, text: `+${formatAmount(amount.amount)}` };
  }

  /** Frames the end of the fallen sequence (finale and Skip). */
  frameEnd(immediate) {
    const n = this.scene.stones.length;
    if (n === 0) {
      return;
    }
    if (this.camera.fits(0, n - 1)) {
      this.camera.frameRange(0, n - 1, immediate);
    } else {
      const span = Math.max(1, Math.floor(this.theme.camera.maxVisibleStones * 0.55));
      this.camera.frameRange(Math.max(0, n - span), n - 1, immediate, 1.6);
    }
  }

  landed(entity) {
    if (!this.isVisible(entity)) {
      return;
    }
    this.fill(entity, 1, 'land');
    this.ctx.allowCamera = false;
    if (!entity.landQuiet) {
      this.effects.play(this.theme.events.land, this.ctx);
      this.effects.play(entity.preset.place, this.ctx);
      this.playSound('land', 1);
    }
  }

  requestSlowmo(scale, lifeMs) {
    const budget = this.theme.timing.suspenseBudgetMs;
    if (!this.playback || this.reducedMotion || this.slowmoSpent >= budget) {
      return;
    }
    const remaining = Math.min(lifeMs, budget - this.slowmoSpent);
    this.slowmo = { scale: clamp(scale, 0.2, 1), remaining };
  }

  // ---- Helpers -----------------------------------------------------------------------------

  /** Visual lab: plays one of a stone's effect lists outside a TOPPLE; no reward is involved. */
  previewEffect(position, listName) {
    const entity = this.scene.stones[position];
    const list = entity && entity.preset[listName];
    if (!list) {
      return;
    }
    this.fill(entity, 1, `preview|${listName}|${Math.round(this.time)}`);
    this.effects.play(list, this.ctx);
    this.playSound(listName === 'place' ? 'land' : 'power', 1);
  }

  /** Effects and screen anchors only for stones the player can actually see. */
  isVisible(entity) {
    const p = this.point;
    this.scene.center(entity, p);
    if (distanceOf(this.view, p.x, p.y, p.z) > this.farDistance() * 0.92) {
      return false;
    }
    project(this.view, p.x, p.y, p.z, p);
    if (p.depth < NEAR_PLANE * 3) {
      return false;
    }
    const marginX = this.viewport.width * 0.1;
    const marginY = this.viewport.height * 0.25;
    return p.x >= -marginX && p.x <= this.viewport.width + marginX && p.y >= -marginY && p.y <= this.viewport.height + marginY;
  }

  /** Beyond this distance from the eye stones are fully fogged and not drawn. */
  farDistance() {
    return Math.max(this.theme.camera.firstPerson.viewDistance, this.view.distance * 4);
  }

  /** Fills the shared effect context for a stone in its current pose. */
  fill(entity, intensity, salt) {
    const c = this.ctx;
    const p = this.point;
    this.scene.center(entity, p);
    c.x = p.x;
    c.y = p.y;
    c.z = this.scene.depth / 2 + 0.05;
    this.scene.top(entity, p);
    c.topX = p.x;
    c.topY = p.y;
    c.baseX = this.scene.stoneX(entity.position) + entity.offsetX;
    c.index = entity.position;
    c.stone = entity;
    c.preset = entity.preset;
    c.intensity = intensity;
    c.rng = createRng(hashString(`${this.runSeed || 0}|${entity.instanceId}|${salt}`));
    c.now = this.time;
    c.allowCamera = !this.reducedMotion && (!this.playback || this.playback.script.speed === 1);
    return c;
  }

  neighbor(k) {
    const entity = this.scene.stones[this.ctx.index + k];
    if (!entity) {
      return null;
    }
    const out = this.neighborOut;
    this.scene.center(entity, this.point);
    out.x = this.point.x;
    out.y = this.point.y;
    this.scene.top(entity, this.point);
    out.topX = this.point.x;
    out.topY = this.point.y;
    out.stone = entity;
    return out;
  }

  playSound(name, intensity) {
    if (this.sound) {
      this.sound.play(name, intensity);
    }
  }
}

