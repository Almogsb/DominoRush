// Canvas 2D rendering adapter (the approved prototype technology). Draws a presentation frame from
// any camera heading: a bright sky with sun and clouds, hills placed by direction, a perspective
// track clipped at the near plane, 2.5D domino boxes projected from 3D corners with back-face
// culling, lighting and distance fog, pre-rendered face art (perspective corrected up close), soft
// shadows, a marker on the next free slot, batched particles and effect primitives. A second,
// fixed overlay canvas carries reward icons flying to the HUD.
// Read-only with respect to the frame; no game API, clock or random access.

import {
  NEAR_PLANE, azimuthAt, clipProject, clipSegment, createView, depthOf, direction, distanceOf, horizonY, planeRangeX,
  project, projectDirection, updateView,
} from '../shared/projection.js';
import { hslHex, mix, rgba, shade } from '../shared/color.js';
import { DEG, TAU, clamp, clamp01, createRng, ease } from '../shared/math.js';
import { ParticleFlag, palette, shapeName } from '../shared/particle-format.js';
import { MATERIAL_FINISHES, MATERIAL_PATTERNS, PARTICLE_SHAPES, SYMBOL_SHAPES } from '../shared/vocabulary.js';
import { FONT, roundedRect } from './symbols.js';
import { Scenery, drawLandmarks, drawMountains, drawSunRays } from './scenery.js';
import {
  SpriteCache, aoSprite, cloudSprite, coinEdgeSprite, emblemSprite, faceSprite, frostSprite, glossSprite, glowSprite,
  iconSprite, makeCanvas, particleSprite, rainbowSprite, shadowSprite,
} from './sprites.js';

const FACE_HEIGHTS = [96, 152, 210];
const TRACK_HALF_DEPTH = 0.5;
const TRACK_THICKNESS = 0.14;
const TRACK_CURB = 0.07;
const RIDGE_Z = -3.6;
const RIDGE_HEIGHT = 1.3;
const RIDGE_SAMPLES = 240;
// Stones with a corner closer than this to the eye are not drawn (the hand entrance starts near it).
const STONE_NEAR = 0.12;
// Dark ink for outlined canvas lettering (banners, popups).
const TEXT_INK = '#2c0b66';
// Cartoon outline of stones in world units, and its on-screen limits in CSS pixels.
const OUTLINE_WORLD = 0.009;
const OUTLINE_MIN_PX = 0.6;
const OUTLINE_MAX_PX = 3;
// Above this mismatch in pixels the face art is mapped as two triangles to follow the perspective.
const PERSPECTIVE_ERROR_PX = 1.2;
const LIGHT = (() => {
  const l = Math.hypot(-0.45, 0.75, 0.5);
  return [-0.45 / l, 0.75 / l, 0.5 / l];
})();

// Horizon hills are directions, not places: they turn with the heading and shift slightly with
// sideways travel (parallax, radians per world unit) so they read as far away.
const HILL_LAYERS = [
  { color: 'hillsFar', base: 0.03, amp: 0.04, k: [3, 7, 17], seed: 1.3, parallax: 0.0025 },
  { color: 'hillsNear', base: 0.012, amp: 0.03, k: [5, 11, 23], seed: 4.1, parallax: 0.007 },
];

// Box corners: 0-3 front (z+), 4-7 back; faces listed counter-clockwise seen from outside.
const FACES = [
  { name: 'back', idx: [5, 4, 7, 6], n: [0, 0, -1] },
  { name: 'top', idx: [3, 2, 6, 7], n: [0, 1, 0] },
  { name: 'bottom', idx: [4, 5, 1, 0], n: [0, -1, 0] },
  { name: 'right', idx: [1, 5, 6, 2], n: [1, 0, 0] },
  { name: 'left', idx: [4, 0, 3, 7], n: [-1, 0, 0] },
];
const CORNER_X = [-1, 0, 0, -1, -1, 0, 0, -1];
const CORNER_Y = [0, 0, 1, 1, 0, 0, 1, 1];
const CORNER_Z = [1, 1, 1, 1, -1, -1, -1, -1];
const FRONT = [0, 1, 2, 3];
// Faces that carry the stone's art: the front (seen from the side) and the end facing the newest
// slot (seen in first person). Corners: bottom-left, bottom-right, top-right, top-left.
const ART_FACES = [{ name: 'front', idx: FRONT }, { name: 'right', idx: [1, 5, 6, 2] }];

// ---- Modelled stone body ---------------------------------------------------------------------
// Near stones are convex chamfered boxes: six flat faces inset by the bevel, twelve edge strips and
// eight corner facets. A convex body needs no sorting: back-face culling alone gives a correct
// picture, and its silhouette is the convex hull of its projected vertices.
// Vertex index = corner * 3 + axis; corner = (sx > 0) + 2 (sy > 0) + 4 (sz > 0); axis 0 x, 1 y, 2 z.
const SIGNS = [-1, 1];
const BODY_VERTICES = 24;
const bodyVertex = (sx, sy, sz, axis) => ((sx > 0 ? 1 : 0) + (sy > 0 ? 2 : 0) + (sz > 0 ? 4 : 0)) * 3 + axis;
const BODY_POLYS = (() => {
  const polys = [];
  const v = bodyVertex;
  for (const s of SIGNS) {
    polys.push({ kind: 'face', name: s > 0 ? 'right' : 'left', n: [s, 0, 0], idx: [v(s, -1, -1, 0), v(s, 1, -1, 0), v(s, 1, 1, 0), v(s, -1, 1, 0)] });
    polys.push({ kind: 'face', name: s > 0 ? 'top' : 'bottom', n: [0, s, 0], idx: [v(-1, s, -1, 1), v(1, s, -1, 1), v(1, s, 1, 1), v(-1, s, 1, 1)] });
    polys.push({ kind: 'face', name: s > 0 ? 'front' : 'back', n: [0, 0, s], idx: [v(-1, -1, s, 2), v(1, -1, s, 2), v(1, 1, s, 2), v(-1, 1, s, 2)] });
  }
  for (const a of SIGNS) {
    for (const b of SIGNS) {
      polys.push({ kind: 'edge', name: 'edge', n: [0, a, b], idx: [v(-1, a, b, 1), v(1, a, b, 1), v(1, a, b, 2), v(-1, a, b, 2)] });
      polys.push({ kind: 'edge', name: 'edge', n: [a, 0, b], idx: [v(a, -1, b, 0), v(a, 1, b, 0), v(a, 1, b, 2), v(a, -1, b, 2)] });
      polys.push({ kind: 'edge', name: 'edge', n: [a, b, 0], idx: [v(a, b, -1, 0), v(a, b, 1, 0), v(a, b, 1, 1), v(a, b, -1, 1)] });
    }
  }
  for (const sx of SIGNS) {
    for (const sy of SIGNS) {
      for (const sz of SIGNS) {
        polys.push({ kind: 'corner', name: 'corner', n: [sx, sy, sz], idx: [v(sx, sy, sz, 0), v(sx, sy, sz, 1), v(sx, sy, sz, 2)] });
      }
    }
  }
  return Object.freeze(polys.map((p) => {
    const l = Math.hypot(p.n[0], p.n[1], p.n[2]);
    return Object.freeze({ ...p, n: Object.freeze(p.n.map((c) => c / l)), idx: Object.freeze(p.idx) });
  }));
})();
// Art faces of the body in bottom-left, bottom-right, top-right, top-left order, with the local axis
// that runs from their left to their right edge (for the sliding gloss).
const BODY_ART = Object.freeze([
  Object.freeze({ name: 'front', idx: Object.freeze([bodyVertex(-1, -1, 1, 2), bodyVertex(1, -1, 1, 2), bodyVertex(1, 1, 1, 2), bodyVertex(-1, 1, 1, 2)]), tangent: Object.freeze([1, 0, 0]) }),
  Object.freeze({ name: 'right', idx: Object.freeze([bodyVertex(1, -1, 1, 0), bodyVertex(1, -1, -1, 0), bodyVertex(1, 1, -1, 0), bodyVertex(1, 1, 1, 0)]), tangent: Object.freeze([0, 0, -1]) }),
]);
// Below this on-screen height (CSS pixels) a stone is drawn as a plain box.
const BODY_MIN_PX = 26;
// Bevel radius as a share of the thinnest stone dimension.
const BEVEL_SHARE = 0.13;
// How each finish takes the light: specular strength and tightness, the sliding gloss on the art,
// emissive edges (ember, magic), sparkling glints (crystal, ice) and a soft aura behind the body.
const FINISH_LOOK = Object.freeze({
  metal: Object.freeze({ spec: 0.95, shine: 22, gloss: 0.55, emissive: 0, glints: 0, aura: 0, white: false }),
  crystal: Object.freeze({ spec: 1, shine: 34, gloss: 0.6, emissive: 0.12, glints: 1, aura: 0.18, white: true }),
  ice: Object.freeze({ spec: 0.75, shine: 14, gloss: 0.5, emissive: 0.1, glints: 0.8, aura: 0.12, white: true }),
  ember: Object.freeze({ spec: 0.35, shine: 10, gloss: 0.25, emissive: 0.42, glints: 0, aura: 0.3, white: false }),
  magic: Object.freeze({ spec: 0.55, shine: 16, gloss: 0.38, emissive: 0.3, glints: 0.4, aura: 0.3, white: false }),
  matte: Object.freeze({ spec: 0.22, shine: 6, gloss: 0.2, emissive: 0, glints: 0, aura: 0, white: true }),
  stone: Object.freeze({ spec: 0.12, shine: 5, gloss: 0.1, emissive: 0, glints: 0, aura: 0.1, white: false }),
});
const RAINBOW_EDGES = Array.from({ length: 36 }, (_, i) => hslHex(i * 10, 92, 66));
const GLINT_COLORS = Object.freeze(['#ffffff', '#ff9ee8', '#9ee6ff', '#fff59e']);
const AXIS_X = Object.freeze([1, 0, 0]);
const AXIS_Z = Object.freeze([0, 0, 1]);

/** Twice the signed area of the triangle o, a, b of flat screen points (positive: counter-clockwise). */
function turn(pts, o, a, b) {
  return (pts[a * 2] - pts[o * 2]) * (pts[b * 2 + 1] - pts[o * 2 + 1]) - (pts[a * 2 + 1] - pts[o * 2 + 1]) * (pts[b * 2] - pts[o * 2]);
}

function ridgeHeight(x) {
  return RIDGE_HEIGHT * (0.58 + 0.22 * Math.sin(x * 0.55 + 1.7) + 0.12 * Math.sin(x * 1.7 + 0.4));
}

export class Canvas2DRenderer {
  static get capabilities() {
    return Object.freeze({
      name: 'canvas2d',
      threeD: false,
      environments: true,
      symbols: SYMBOL_SHAPES,
      finishes: MATERIAL_FINISHES,
      patterns: MATERIAL_PATTERNS,
      particleShapes: PARTICLE_SHAPES,
    });
  }

  constructor() {
    this.capabilities = Canvas2DRenderer.capabilities;
    this.cache = new SpriteCache(500);
    this.view = createView();
    this.point = { x: 0, y: 0, k: 1, depth: 1 };
    this.point2 = { x: 0, y: 0, k: 1, depth: 1 };
    this.pa = { x: 0, y: 0, k: 1, depth: 1 };
    this.pb = { x: 0, y: 0, k: 1, depth: 1 };
    this.pc = { x: 0, y: 0, k: 1, depth: 1 };
    this.world3 = { x: 0, y: 0, z: 0 };
    this.corners = new Float64Array(16);
    // Modelled body scratch: world and screen positions of the 24 vertices, hull and lighting.
    this.bodyWorld = new Float64Array(BODY_VERTICES * 3);
    this.bodyScreen = new Float64Array(BODY_VERTICES * 2);
    this.hullOrder = new Int32Array(BODY_VERTICES);
    this.hullIdx = new Int32Array(BODY_VERTICES * 2 + 2);
    this.nrm = [0, 0, 0];
    this.half = [0, 0, 0];
    this.faceShade = 0;
    this.faceGloss = 0;
    this.faceSlide = 0;
    this.faceGlints = 0;
    this.environmentId = 'meadow';
    this.resolvedEnvironmentId = 'meadow';
    this.scenery = new Scenery();
    this.sceneryScratch = { dir: [0, 0, 0], point: { x: 0, y: 0, k: 1, depth: 1 } };
    this.fogFn = (distance) => this.fog(distance);
    this.dir = [0, 0, 0];
    this.range = [0, 0];
    this.segment = [0, 0, 0, 0];
    this.poly = new Float64Array(3 * (RIDGE_SAMPLES + 4));
    this.screen = new Float64Array(4 * (RIDGE_SAMPLES + 4));
    this.items = [];
    this.order = [];
    this.maxY = 0;
    this.env = null;
    this.far = 1e6;
    this.fogStart = 1e6;
    this.quality = null;
    this.dpr = 1;
    this.cssWidth = 1;
    this.cssHeight = 1;
    this.overlayWidth = 1;
    this.overlayHeight = 1;
    this.overlayDirty = true;
    this.sky = null;
    this.skyKey = '';
    this.vignette = null;
    this.vignetteKey = '';
    this.world = null;
    this.ctx = null;
    this.overlay = null;
    this.octx = null;
  }

  attach({ world, overlay = null }) {
    this.world = world;
    this.ctx = world.getContext('2d');
    this.overlay = overlay;
    this.octx = overlay ? overlay.getContext('2d') : null;
    this.resize();
  }

  setQuality(quality) {
    this.quality = quality;
    this.resize();
  }

  resize() {
    if (!this.world) {
      return;
    }
    const cap = this.quality ? this.quality.maxDevicePixelRatio : 2;
    this.dpr = Math.max(0.5, Math.min((typeof window !== 'undefined' && window.devicePixelRatio) || 1, cap));
    this.cssWidth = Math.max(1, this.world.clientWidth || this.world.width);
    this.cssHeight = Math.max(1, this.world.clientHeight || this.world.height);
    this.world.width = Math.round(this.cssWidth * this.dpr);
    this.world.height = Math.round(this.cssHeight * this.dpr);
    if (this.overlay) {
      this.overlayWidth = Math.max(1, this.overlay.clientWidth || 1);
      this.overlayHeight = Math.max(1, this.overlay.clientHeight || 1);
      this.overlay.width = Math.round(this.overlayWidth * this.dpr);
      this.overlay.height = Math.round(this.overlayHeight * this.dpr);
      this.overlayDirty = true;
    }
    this.skyKey = '';
    this.vignetteKey = '';
  }

  dispose() {
    this.cache.clear();
    this.sky = null;
    this.vignette = null;
    this.world = null;
    this.overlay = null;
  }

  /**
   * Optional capability (render/contract.js): switches the scenery palette by id ('meadow' by
   * default). Unknown ids fall back to the theme's default environment. Purely visual.
   */
  setEnvironment(id) {
    this.environmentId = typeof id === 'string' && id.length > 0 ? id : 'meadow';
    this.skyKey = '';
    this.vignetteKey = '';
  }

  environmentFor(theme) {
    const named = theme.environments;
    const found = Boolean(named && named[this.environmentId]);
    // An unknown id looks and is laid out exactly like the default environment.
    this.resolvedEnvironmentId = found ? this.environmentId : 'meadow';
    return found ? named[this.environmentId] : theme.environment;
  }

  get size() {
    return { width: this.cssWidth, height: this.cssHeight };
  }

  render(frame) {
    if (!this.ctx) {
      return;
    }
    let view = frame.view;
    if (Math.abs(frame.width - this.cssWidth) > 0.5 || Math.abs(frame.height - this.cssHeight) > 0.5) {
      view = updateView(this.view, frame.camera, this.cssWidth, this.cssHeight);
    }
    const quality = frame.quality;
    if (quality !== this.quality) {
      this.setQuality(quality);
    }
    this.env = this.environmentFor(frame.theme);
    this.far = frame.far > 0 ? frame.far : 1e6;
    this.fogStart = Math.min(frame.fogStart > 0 ? frame.fogStart : this.far, this.far * 0.999);
    const ctx = this.ctx;
    ctx.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
    ctx.globalAlpha = 1;
    ctx.globalCompositeOperation = 'source-over';
    this.drawSky(ctx, frame, view);
    drawMountains(ctx, view, this.env, this.sceneryScratch);
    drawLandmarks(ctx, view, this.env, this.sceneryScratch);
    this.drawHills(ctx, view);
    this.drawFloor(ctx, view);
    this.drawRidge(ctx, view);
    // The horizon haze goes under the decorations (they fade with their own fog alpha), so a
    // near tree is never washed out by a band at horizon height; the track gets it again on top.
    this.drawHaze(ctx, view);
    this.scenery.setEnvironment(this.env, `${frame.theme.themeId}|${this.resolvedEnvironmentId}`);
    this.scenery.draw(ctx, view, this.env, quality, frame.camera, this.far, this.fogFn, frame.realTime, frame.reducedMotion, this.dpr);
    this.drawTrack(ctx, frame, view);
    this.drawTrackHaze(ctx, view);
    this.collectVisible(frame, view);
    if (quality.shadows) {
      this.drawShadows(ctx, frame, view);
    }
    if (typeof frame.nextSlot === 'number') {
      this.drawMarker(ctx, frame, view);
    }
    for (const item of this.order) {
      this.drawStone(ctx, frame, view, item);
    }
    ctx.globalAlpha = 1;
    ctx.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
    if (frame.emptyHint) {
      this.drawEmptyHint(ctx, frame, view);
    }
    this.drawEffects(ctx, frame, view);
    this.drawPopups(ctx, frame, view);
    this.drawScreenEffects(ctx, frame);
    this.renderOverlay(frame);
  }

  /** 0 near the eye, 1 at the far limit, where everything has faded into the haze. */
  fog(distance) {
    return clamp01((distance - this.fogStart) / (this.far - this.fogStart));
  }

  // ---- Environment -------------------------------------------------------------------------

  drawSky(ctx, frame, view) {
    const env = this.env;
    const w = this.cssWidth;
    const h = this.cssHeight;
    const horizon = clamp(horizonY(view), -h, h * 2);
    const key = `${w}x${h}|${Math.round(horizon)}|${frame.theme.themeId}|${this.resolvedEnvironmentId}|${this.dpr}`;
    if (key !== this.skyKey) {
      this.sky = this.buildSky(env, w, h, horizon);
      this.skyKey = key;
    }
    ctx.drawImage(this.sky, 0, 0, w, h);
    const t = frame.realTime;
    const motion = !frame.reducedMotion;

    // The sun is a direction: it stays put while the camera travels and only turns with the heading.
    direction(env.sunAzimuthDeg * DEG, env.sunElevationDeg * DEG, this.dir);
    if (projectDirection(view, this.dir[0], this.dir[1], this.dir[2], this.point)) {
      const r = 0.05 * view.scale;
      const sx = this.point.x;
      const sy = this.point.y;
      if (sx > -r * 7 && sx < w + r * 7 && sy > -r * 7 && sy < h + r * 7) {
        if (this.quality.faceDetail > 1) {
          drawSunRays(ctx, sx, sy, r, env.sun, t, motion);
        }
        ctx.globalAlpha = 0.8;
        ctx.drawImage(glowSprite(this.cache, env.sun), sx - r * 6, sy - r * 6, r * 12, r * 12);
        ctx.globalAlpha = 1;
        ctx.fillStyle = env.sun;
        ctx.beginPath();
        ctx.arc(sx, sy, r, 0, TAU);
        ctx.fill();
        ctx.fillStyle = 'rgba(255,255,255,0.85)';
        ctx.beginPath();
        ctx.arc(sx - r * 0.12, sy - r * 0.12, r * 0.72, 0, TAU);
        ctx.fill();
      }
    }

    const clouds = env.clouds;
    if (clouds > 0) {
      const rng = createRng(41);
      const drift = motion ? t * 0.000006 * (env.cloudSpeed ?? 1) : 0;
      for (let i = 0; i < clouds; i += 1) {
        const azimuth = ((i + rng.next() * 0.6) / clouds) * TAU + drift * (1 + (i % 3) * 0.4);
        const elevation = (2.5 + rng.next() * 8) * DEG;
        const size = 0.2 + rng.next() * 0.16;
        direction(azimuth, elevation, this.dir);
        if (!projectDirection(view, this.dir[0], this.dir[1], this.dir[2], this.point)) {
          continue;
        }
        const cw = size * this.point.k;
        const ch = cw * 0.47;
        if (this.point.x + cw < 0 || this.point.x - cw > w || this.point.y + ch < 0) {
          continue;
        }
        ctx.globalAlpha = 0.96;
        ctx.drawImage(cloudSprite(this.cache, i % 4, env.cloud, env.cloudShade), this.point.x - cw / 2, this.point.y - ch * 0.75, cw, ch);
      }
      ctx.globalAlpha = 1;
    }

    if (motion && env.stars > 0) {
      ctx.globalCompositeOperation = 'lighter';
      const rng = createRng(11);
      const sprite = particleSprite(this.cache, 'star', env.starColor, 16 * this.dpr);
      for (let i = 0; i < Math.min(10, env.stars); i += 1) {
        const x = rng.next() * w;
        const y = rng.next() * horizon * 0.7;
        ctx.globalAlpha = 0.35 + 0.35 * Math.sin(t * 0.002 + i * 1.7);
        ctx.drawImage(sprite, x - 5, y - 5, 10, 10);
      }
      ctx.globalCompositeOperation = 'source-over';
      ctx.globalAlpha = 1;
    }

    const bokeh = this.quality.bokeh;
    if (motion && bokeh > 0) {
      // Soft floating light, screened so it stays colorful on a bright sky.
      ctx.globalCompositeOperation = 'screen';
      const brng = createRng(29);
      for (let i = 0; i < bokeh; i += 1) {
        const color = env.bokehColors[i % env.bokehColors.length];
        const radius = 8 + brng.next() * 22;
        const parallax = 4 + brng.next() * 10;
        const span = w + radius * 4;
        const x = ((((brng.next() * span - view.lateral * parallax + t * 0.004 * (i % 3 + 1)) % span) + span) % span) - radius * 2;
        const y = brng.next() * horizon * 1.05 + Math.sin(t * 0.0006 + i) * 6;
        ctx.globalAlpha = 0.14 + 0.08 * Math.sin(t * 0.001 + i * 2.3);
        ctx.drawImage(glowSprite(this.cache, color), x - radius, y - radius, radius * 2, radius * 2);
      }
      ctx.globalCompositeOperation = 'source-over';
      ctx.globalAlpha = 1;
    }
  }

  buildSky(env, w, h, horizon) {
    const canvas = makeCanvas(w * this.dpr, h * this.dpr);
    const ctx = canvas.getContext('2d');
    ctx.scale(this.dpr, this.dpr);
    const sky = ctx.createLinearGradient(0, Math.min(0, horizon - h), 0, Math.max(1, horizon));
    sky.addColorStop(0, env.skyTop);
    sky.addColorStop(0.55, env.skyMiddle);
    sky.addColorStop(1, env.skyBottom);
    ctx.fillStyle = sky;
    ctx.fillRect(0, 0, w, h);
    const band = ctx.createLinearGradient(0, horizon - h * 0.3, 0, horizon + 4);
    band.addColorStop(0, rgba(env.horizonGlow, 0));
    band.addColorStop(1, rgba(env.horizonGlow, 0.35));
    ctx.fillStyle = band;
    ctx.fillRect(0, horizon - h * 0.3, w, h * 0.3 + 4);
    if (env.stars > 0) {
      const rng = createRng(5);
      ctx.fillStyle = env.starColor;
      for (let i = 0; i < env.stars; i += 1) {
        ctx.globalAlpha = 0.25 + rng.next() * 0.6;
        ctx.beginPath();
        ctx.arc(rng.next() * w, rng.next() * horizon * 0.8, 0.4 + rng.next() * 1.1, 0, TAU);
        ctx.fill();
      }
    }
    return canvas;
  }

  drawHills(ctx, view) {
    const env = this.env;
    const w = this.cssWidth;
    const left = azimuthAt(view, -60);
    const right = azimuthAt(view, w + 60);
    const steps = Math.max(16, Math.ceil(w / 10));
    const horizon = horizonY(view);
    for (const layer of HILL_LAYERS) {
      const color = env[layer.color];
      let minY = Infinity;
      let started = false;
      ctx.beginPath();
      for (let i = 0; i <= steps; i += 1) {
        const a = left + ((right - left) * i) / steps;
        const u = a - view.lateral * layer.parallax;
        const elevation = layer.base + layer.amp * (0.55
          + 0.3 * Math.sin(u * layer.k[0] + layer.seed)
          + 0.15 * Math.sin(u * layer.k[1] + layer.seed * 2)
          + 0.08 * Math.sin(u * layer.k[2] + layer.seed * 3));
        direction(a, elevation, this.dir);
        if (!projectDirection(view, this.dir[0], this.dir[1], this.dir[2], this.point)) {
          continue;
        }
        if (started) {
          ctx.lineTo(this.point.x, this.point.y);
        } else {
          ctx.moveTo(this.point.x, this.point.y);
          started = true;
        }
        minY = Math.min(minY, this.point.y);
      }
      if (!started) {
        continue;
      }
      for (const a of [right, left]) {
        direction(a, -0.03, this.dir);
        if (projectDirection(view, this.dir[0], this.dir[1], this.dir[2], this.point)) {
          ctx.lineTo(this.point.x, this.point.y);
        }
      }
      ctx.closePath();
      const g = ctx.createLinearGradient(0, minY, 0, Math.max(minY + 1, horizon));
      g.addColorStop(0, shade(color, 0.16));
      g.addColorStop(1, color);
      ctx.fillStyle = g;
      ctx.fill();
    }
  }

  drawFloor(ctx, view) {
    const env = this.env;
    const w = this.cssWidth;
    const h = this.cssHeight;
    direction(azimuthAt(view, -60), 0, this.dir);
    if (!projectDirection(view, this.dir[0], this.dir[1], this.dir[2], this.point)) {
      return;
    }
    direction(azimuthAt(view, w + 60), 0, this.dir);
    if (!projectDirection(view, this.dir[0], this.dir[1], this.dir[2], this.point2)) {
      return;
    }
    const top = Math.min(this.point.y, this.point2.y);
    if (top > h) {
      return;
    }
    const g = ctx.createLinearGradient(0, Math.max(top, -h), 0, h);
    g.addColorStop(0, env.floorFar);
    g.addColorStop(1, env.floorNear);
    ctx.fillStyle = g;
    ctx.beginPath();
    ctx.moveTo(this.point.x, this.point.y);
    ctx.lineTo(this.point2.x, this.point2.y);
    ctx.lineTo(Math.max(this.point2.x, w) + 60, h + 60);
    ctx.lineTo(Math.min(this.point.x, 0) - 60, h + 60);
    ctx.closePath();
    ctx.fill();
  }

  /** Mid-ground hills standing on the floor behind the track: real 3D, so they show true parallax. */
  drawRidge(ctx, view) {
    const env = this.env;
    planeRangeX(view, RIDGE_Z, this.far, this.range);
    const x0 = this.range[0] - 1;
    const x1 = this.range[1] + 1;
    if (!(x1 > x0)) {
      return;
    }
    const n = clamp(Math.ceil((x1 - x0) / 0.3), 8, RIDGE_SAMPLES);
    const poly = this.poly;
    for (let i = 0; i <= n; i += 1) {
      const x = x0 + ((x1 - x0) * i) / n;
      // Far away the ridge sinks into the haze instead of ending abruptly.
      const taper = 1 - clamp01((distanceOf(view, x, 0, RIDGE_Z) - this.far * 0.35) / (this.far * 0.5));
      poly[i * 3] = x;
      poly[i * 3 + 1] = ridgeHeight(x) * taper;
      poly[i * 3 + 2] = RIDGE_Z;
    }
    poly.set([x1, 0, RIDGE_Z, x0, 0, RIDGE_Z], (n + 1) * 3);
    const count = clipProject(view, poly, n + 3, this.screen);
    if (count < 3) {
      return;
    }
    const minY = this.fillPolygon(ctx, count, null);
    const g = ctx.createLinearGradient(0, minY, 0, Math.max(minY + 1, Math.min(this.maxY, this.cssHeight)));
    g.addColorStop(0, shade(env.ridge, 0.12));
    g.addColorStop(1, shade(env.ridge, -0.14));
    this.fillPolygon(ctx, count, g);

    ctx.strokeStyle = rgba(env.ridgeEdge, 0.9);
    ctx.lineWidth = 2;
    ctx.lineJoin = 'round';
    ctx.beginPath();
    let pen = false;
    for (let i = 0; i <= n; i += 1) {
      const x = poly[i * 3];
      const y = poly[i * 3 + 1];
      if (depthOf(view, x, y, RIDGE_Z) < NEAR_PLANE) {
        pen = false;
        continue;
      }
      project(view, x, y, RIDGE_Z, this.point);
      if (pen) {
        ctx.lineTo(this.point.x, this.point.y);
      } else {
        ctx.moveTo(this.point.x, this.point.y);
        pen = true;
      }
    }
    ctx.stroke();
  }

  /**
   * Builds the path of the first `count` projected vertices in this.screen and fills it when a
   * style is given. Returns the top screen y (and keeps the bottom one in this.maxY).
   */
  fillPolygon(ctx, count, style) {
    const s = this.screen;
    let minY = Infinity;
    let maxY = -Infinity;
    ctx.beginPath();
    ctx.moveTo(s[0], s[1]);
    for (let i = 0; i < count; i += 1) {
      const y = s[i * 2 + 1];
      if (i > 0) {
        ctx.lineTo(s[i * 2], y);
      }
      minY = Math.min(minY, y);
      maxY = Math.max(maxY, y);
    }
    ctx.closePath();
    if (style) {
      ctx.fillStyle = style;
      ctx.fill();
    }
    this.maxY = maxY;
    return minY;
  }

  quad(ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz) {
    this.poly.set([ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz]);
  }

  drawTrack(ctx, frame, view) {
    const env = this.env;
    const h = this.cssHeight;
    planeRangeX(view, TRACK_HALF_DEPTH, this.far, this.range);
    const x0 = this.range[0] - 3;
    const x1 = this.range[1] + 3;
    if (!(x1 > x0)) {
      return;
    }
    const half = TRACK_HALF_DEPTH;
    this.quad(x0, 0, -half, x1, 0, -half, x1, 0, half, x0, 0, half);
    let count = clipProject(view, this.poly, 4, this.screen);
    if (count >= 3) {
      const minY = this.fillPolygon(ctx, count, null);
      const top = ctx.createLinearGradient(0, Math.max(minY, horizonY(view)), 0, Math.max(minY + 1, Math.min(this.maxY, h)));
      top.addColorStop(0, env.trackTopFar);
      top.addColorStop(1, env.trackTop);
      this.fillPolygon(ctx, count, top);
    }
    // Curbs along both edges, and the outer side face wherever the eye can see it.
    for (const side of [1, -1]) {
      this.quad(x0, 0, side * half, x1, 0, side * half, x1, 0, side * (half - TRACK_CURB), x0, 0, side * (half - TRACK_CURB));
      count = clipProject(view, this.poly, 4, this.screen);
      if (count >= 3) {
        this.fillPolygon(ctx, count, env.trackSide);
      }
      if (side * view.ez > half) {
        this.quad(x0, 0, side * half, x1, 0, side * half, x1, -TRACK_THICKNESS, side * half, x0, -TRACK_THICKNESS, side * half);
        count = clipProject(view, this.poly, 4, this.screen);
        if (count >= 3) {
          this.fillPolygon(ctx, count, shade(env.trackSide, -0.12));
        }
      }
    }

    const spacing = frame.scene.spacing * 2;
    ctx.strokeStyle = env.trackLine;
    ctx.lineWidth = 1;
    for (let k = Math.floor(x0 / spacing); k <= Math.ceil(x1 / spacing); k += 1) {
      const x = (k + 0.5) * spacing;
      const fade = 1 - this.fog(distanceOf(view, x, 0, 0));
      if (fade < 0.03 || !clipSegment(view, x, 0, -half, x, 0, half, this.segment)) {
        continue;
      }
      ctx.globalAlpha = 0.6 * fade;
      ctx.beginPath();
      ctx.moveTo(this.segment[0], this.segment[1]);
      ctx.lineTo(this.segment[2], this.segment[3]);
      ctx.stroke();
    }
    ctx.globalAlpha = 1;
    if (clipSegment(view, x0, 0, half, x1, 0, half, this.segment)) {
      ctx.strokeStyle = rgba(env.trackGlow, 0.85);
      ctx.lineWidth = 1.5;
      ctx.beginPath();
      ctx.moveTo(this.segment[0], this.segment[1]);
      ctx.lineTo(this.segment[2], this.segment[3]);
      ctx.stroke();
    }
  }

  /** Haze over the far floor, track and ridge: they melt into the horizon instead of ending. */
  drawHaze(ctx, view) {
    const horizon = horizonY(view);
    const h = this.cssHeight;
    if (!Number.isFinite(horizon) || horizon > h * 1.5) {
      return;
    }
    const eyeHeight = Math.max(0.3, view.ey);
    const top = horizon - h * 0.04;
    const far = horizon + (eyeHeight * view.scale) / this.far;
    const start = Math.max(far + 1, horizon + (eyeHeight * view.scale) / Math.max(1, this.fogStart));
    const g = ctx.createLinearGradient(0, top, 0, start);
    const span = start - top;
    g.addColorStop(0, rgba(this.env.fog, 0));
    g.addColorStop(clamp01((horizon - top) / span), rgba(this.env.fog, 0.5));
    g.addColorStop(clamp01((far - top) / span), rgba(this.env.fog, 0.42));
    g.addColorStop(1, rgba(this.env.fog, 0));
    ctx.fillStyle = g;
    ctx.fillRect(0, top, this.cssWidth, span);
  }

  /** The horizon haze again, clipped to the track top, so the far track melts into the horizon. */
  drawTrackHaze(ctx, view) {
    planeRangeX(view, TRACK_HALF_DEPTH, this.far, this.range);
    const x0 = this.range[0] - 3;
    const x1 = this.range[1] + 3;
    if (!(x1 > x0)) {
      return;
    }
    const half = TRACK_HALF_DEPTH;
    this.quad(x0, 0, -half, x1, 0, -half, x1, 0, half, x0, 0, half);
    const count = clipProject(view, this.poly, 4, this.screen);
    if (count < 3) {
      return;
    }
    ctx.save();
    this.fillPolygon(ctx, count, null);
    ctx.clip();
    this.drawHaze(ctx, view);
    ctx.restore();
  }

  // ---- Stones ------------------------------------------------------------------------------

  collectVisible(frame, view) {
    const scene = frame.scene;
    const order = this.order;
    order.length = 0;
    for (let i = frame.first; i <= frame.last; i += 1) {
      const entity = frame.stones[i];
      if (!entity || entity.alpha <= 0.01) {
        continue;
      }
      scene.center(entity, this.world3);
      const distance = distanceOf(view, this.world3.x, this.world3.y, this.world3.z);
      if (distance > this.far) {
        continue;
      }
      let item = this.items[order.length];
      if (!item) {
        item = { entity: null, distance: 0, fog: 0 };
        this.items.push(item);
      }
      item.entity = entity;
      item.distance = distance;
      item.fog = this.fog(distance);
      order.push(item);
    }
    // Farthest first, so nearer stones overlap the ones behind them (painter's algorithm).
    order.sort((p, q) => q.distance - p.distance);
  }

  drawShadows(ctx, frame, view) {
    const scene = frame.scene;
    const sprite = shadowSprite(this.cache, this.env.shadow);
    const W = scene.width;
    const H = scene.height;
    const D = scene.depth;
    for (const item of this.order) {
      const e = item.entity;
      const c = Math.cos(e.roll);
      const s = Math.sin(e.roll);
      const cx = scene.pivotX(e.position) + e.offsetX - (W / 2) * c + (H / 2) * s;
      const cz = e.offsetZ;
      const halfLength = (W / 2) * Math.abs(c) + (H / 2) * s + 0.06;
      const fade = ((e.alpha * (1 - e.sink)) / (1 + e.lift * 1.5)) * (1 - item.fog);
      if (fade <= 0.01) {
        continue;
      }
      // Cast shadow: the key light sits up-left in front, so shadows fall back and to the right.
      const castX = cx + 0.12 + H * 0.16 * c;
      const castHalf = halfLength + 0.1 + H * 0.16 * c;
      this.floorSprite(ctx, view, sprite, castX - castHalf, cz - 0.28 - D / 2, castX + castHalf, cz + 0.04 + D / 2, 0.62 * fade);
      // Contact shadow right under the base, and a tight ambient-occlusion core where it touches.
      this.floorSprite(ctx, view, sprite, cx - halfLength * 1.05, cz - D * 0.45, cx + halfLength * 1.05, cz + D * 0.45, 0.5 * fade);
      const touch = fade * clamp01(1 - e.lift * 4);
      if (touch > 0.02) {
        this.floorSprite(ctx, view, aoSprite(this.cache, this.env.shadow), cx - halfLength * 0.92 - 0.03, cz - D * 0.6, cx + halfLength * 0.92 + 0.03, cz + D * 0.6, 0.7 * touch);
      }
    }
    ctx.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
    ctx.globalAlpha = 1;
  }

  /** Draws a sprite onto a floor rectangle (y = 0); an affine map is exact enough for soft shapes. */
  floorSprite(ctx, view, sprite, x0, z0, x1, z1, alpha) {
    if (alpha <= 0.005
      || depthOf(view, x0, 0, z0) < NEAR_PLANE || depthOf(view, x1, 0, z0) < NEAR_PLANE
      || depthOf(view, x0, 0, z1) < NEAR_PLANE || depthOf(view, x1, 0, z1) < NEAR_PLANE) {
      return false;
    }
    const a = project(view, x0, 0, z0, this.pa);
    const b = project(view, x1, 0, z0, this.pb);
    const c = project(view, x0, 0, z1, this.pc);
    const d = this.dpr;
    const sw = sprite.width;
    const sh = sprite.height;
    ctx.setTransform((d * (b.x - a.x)) / sw, (d * (b.y - a.y)) / sw, (d * (c.x - a.x)) / sh, (d * (c.y - a.y)) / sh, d * a.x, d * a.y);
    ctx.globalAlpha = alpha;
    ctx.drawImage(sprite, 0, 0);
    return true;
  }

  /** Projected corners of an upright, unrotated stone-sized box centred on world x. */
  boxCorners(view, x, W, H, D) {
    const pts = this.corners;
    for (let k = 0; k < 8; k += 1) {
      const px = x + (CORNER_X[k] + 0.5) * W;
      const py = CORNER_Y[k] * H;
      const pz = (CORNER_Z[k] * D) / 2;
      if (depthOf(view, px, py, pz) < STONE_NEAR) {
        return false;
      }
      project(view, px, py, pz, this.point);
      pts[k * 2] = this.point.x;
      pts[k * 2 + 1] = this.point.y;
    }
    return true;
  }

  /** Next free slot: a pulsing footprint and a ghost stone show where PLACE puts the next stone. */
  drawMarker(ctx, frame, view) {
    const scene = frame.scene;
    const x = frame.nextSlot;
    const W = scene.width;
    const H = scene.height;
    const D = scene.depth;
    const fade = 1 - this.fog(distanceOf(view, x, H / 2, 0));
    if (fade < 0.03) {
      return;
    }
    const pulse = frame.reducedMotion ? 0.7 : 0.55 + 0.45 * Math.sin(frame.realTime * 0.005);
    const color = this.env.marker;
    this.floorSprite(ctx, view, glowSprite(this.cache, color), x - W * 1.3, -Math.min(D * 1.8, 0.62), x + W * 1.3, Math.min(D * 1.8, 0.62), (0.45 + 0.4 * pulse) * fade);
    ctx.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
    if (!this.boxCorners(view, x, W, H, D)) {
      ctx.globalAlpha = 1;
      return;
    }
    const pts = this.corners;
    ctx.globalAlpha = fade;
    ctx.fillStyle = rgba('#ffffff', 0.1 + 0.12 * pulse);
    for (const face of FACES) {
      if (face.name !== 'right' && visible(pts, face.idx)) {
        fillQuad(ctx, pts, face.idx);
      }
    }
    // The faces that would carry the stone's art get a dashed outline.
    for (const art of ART_FACES) {
      if (visible(pts, art.idx)) {
        fillQuad(ctx, pts, art.idx);
        ctx.setLineDash([6, 5]);
        ctx.lineDashOffset = frame.reducedMotion ? 0 : -(frame.realTime * 0.02) % 11;
        ctx.strokeStyle = rgba(color, 0.65 + 0.35 * pulse);
        ctx.lineWidth = 2;
        ctx.stroke();
        ctx.setLineDash([]);
      }
    }
    ctx.globalAlpha = 1;
  }

  drawStone(ctx, frame, view, item) {
    const scene = frame.scene;
    const pixels = (view.scale * scene.height) / Math.max(0.05, item.distance);
    if (this.quality.faceDetail > 0 && pixels >= BODY_MIN_PX && item.fog < 0.97) {
      this.drawBodyStone(ctx, frame, view, item);
    } else {
      this.drawBoxStone(ctx, frame, view, item);
    }
  }

  /**
   * Near stone as a modelled body: chamfered edges lit as rounded bevels, a material-specific
   * specular, emissive or rainbow edges, a sliding gloss over the art, a hull outline and a rim light.
   * Every vertex follows the stone's pose (entrance, fall, squash), so the body turns with it.
   */
  drawBodyStone(ctx, frame, view, item) {
    const e = item.entity;
    const scene = frame.scene;
    const env = this.env;
    const m = e.preset.material;
    const look = FINISH_LOOK[m.finish] || FINISH_LOOK.matte;
    const W = scene.width;
    const H = scene.height;
    const D = scene.depth;
    const r = Math.min(W, D, H) * BEVEL_SHARE;
    const ha = W / 2;
    const hb = H / 2;
    const hc = D / 2;
    const cr = Math.cos(e.roll);
    const sr = Math.sin(e.roll);
    const cp = Math.cos(e.pitch);
    const sp = Math.sin(e.pitch);
    const cyw = Math.cos(e.yaw);
    const syw = Math.sin(e.yaw);
    const pivotX = scene.pivotX(e.position) + e.offsetX;
    const baseY = e.lift - e.sink * H;
    const centerY = hb * e.scaleY;
    const world = this.bodyWorld;
    const screen = this.bodyScreen;
    for (let i = 0; i < BODY_VERTICES; i += 1) {
      const corner = (i / 3) | 0;
      const axis = i - corner * 3;
      const sx = corner & 1 ? 1 : -1;
      const sy = corner & 2 ? 1 : -1;
      const sz = corner & 4 ? 1 : -1;
      const u = sx * (axis === 0 ? ha : ha - r) * e.scaleX;
      const dy = sy * (axis === 1 ? hb : hb - r) * e.scaleY;
      const z0 = sz * (axis === 2 ? hc : hc - r) * e.scaleX;
      const dy2 = dy * cp - z0 * sp;
      const dz2 = dy * sp + z0 * cp;
      const x = u * cyw + dz2 * syw - ha;
      const z = -u * syw + dz2 * cyw;
      const y = dy2 + centerY;
      const wx = pivotX + x * cr + y * sr;
      const wy = baseY - x * sr + y * cr;
      const wz = z + e.offsetZ;
      if (depthOf(view, wx, wy, wz) < STONE_NEAR) {
        return;
      }
      world[i * 3] = wx;
      world[i * 3 + 1] = wy;
      world[i * 3 + 2] = wz;
      project(view, wx, wy, wz, this.point);
      screen[i * 2] = this.point.x;
      screen[i * 2 + 1] = this.point.y;
    }

    // View and half vectors from the stone centre for the specular terms.
    scene.center(e, this.world3);
    let vx = view.ex - this.world3.x;
    let vy = view.ey - this.world3.y;
    let vz = view.ez - this.world3.z;
    const vl = Math.hypot(vx, vy, vz) || 1;
    vx /= vl;
    vy /= vl;
    vz /= vl;
    const half = this.half;
    half[0] = LIGHT[0] + vx;
    half[1] = LIGHT[1] + vy;
    half[2] = LIGHT[2] + vz;
    const hl = Math.hypot(half[0], half[1], half[2]) || 1;
    half[0] /= hl;
    half[1] /= hl;
    half[2] /= hl;

    const fogT = item.fog * 0.92;
    const t = frame.realTime;
    const motion = !frame.reducedMotion;
    const hullCount = this.hull(screen, BODY_VERTICES);
    const hull = this.hullIdx;
    const alpha = e.alpha;

    // Aura behind magical, hot and crystal bodies.
    if (look.aura > 0 && this.quality.faceDetail > 1 && fogT < 0.8) {
      project(view, this.world3.x, this.world3.y, this.world3.z, this.point);
      const radius = H * this.point.k * 1.15;
      const breathe = motion ? 0.75 + 0.25 * Math.sin(t * 0.003 + e.seed * TAU) : 0.85;
      ctx.globalCompositeOperation = 'lighter';
      ctx.globalAlpha = alpha * look.aura * breathe * (1 - fogT);
      ctx.drawImage(glowSprite(this.cache, e.preset.glow), this.point.x - radius, this.point.y - radius, radius * 2, radius * 2);
      ctx.globalCompositeOperation = 'source-over';
    }

    // Underlay: the whole silhouette in a dark body tone, so seams between facets never show the scene.
    ctx.globalAlpha = alpha;
    const underlay = shade(m.dark, -0.15);
    ctx.fillStyle = fogT > 0.01 ? mix(underlay, env.fog, fogT) : underlay;
    this.traceHull(ctx, screen, hull, hullCount, 0, 1);
    ctx.fill();

    const n = this.nrm;
    let edgeIndex = 0;
    const rainbow = m.pattern === 'rainbow';
    const electric = m.pattern === 'bolts';
    for (const poly of BODY_POLYS) {
      this.rotateNormal(poly.n, cp, sp, cyw, syw, cr, sr, n);
      const p0 = poly.idx[0] * 3;
      const facing = n[0] * (view.ex - world[p0]) + n[1] * (view.ey - world[p0 + 1]) + n[2] * (view.ez - world[p0 + 2]);
      if (poly.kind !== 'face') {
        edgeIndex += 1;
      }
      if (facing <= 1e-6) {
        continue;
      }
      const diffuse = Math.max(0, n[0] * LIGHT[0] + n[1] * LIGHT[1] + n[2] * LIGHT[2]);
      const brightness = env.ambient + (1 - env.ambient) * diffuse;
      let color;
      if (poly.kind === 'face') {
        const base = poly.name === 'top' ? m.light : poly.name === 'bottom' || poly.name === 'back' ? m.dark : m.base;
        color = shade(base, (brightness - 0.78) * 0.9);
      } else {
        // Bevels catch more light than flat faces and carry the specular, like a rounded edge.
        const spec = look.spec * Math.max(0, n[0] * half[0] + n[1] * half[1] + n[2] * half[2]) ** look.shine;
        color = shade(mix(m.base, m.light, 0.45), (brightness - 0.74) * 1.1);
        if (rainbow) {
          const hueIndex = (edgeIndex * 5 + (motion ? Math.floor(t * 0.012) : 0)) % RAINBOW_EDGES.length;
          color = mix(color, RAINBOW_EDGES[hueIndex], 0.55);
        }
        if (look.emissive > 0) {
          const flicker = electric && motion ? 0.65 + 0.35 * Math.sin(t * 0.021 + edgeIndex * 1.3 + e.seed * 9) : 1;
          color = mix(color, m.light, look.emissive * flicker);
        }
        if (spec > 0.02) {
          color = mix(color, look.white ? '#ffffff' : m.rim, Math.min(0.92, spec));
        }
      }
      ctx.fillStyle = fogT > 0.01 ? mix(color, env.fog, fogT) : color;
      ctx.beginPath();
      traceQuad(ctx, screen, poly.idx);
      ctx.fill();
    }

    // Art on the front and on the end face, shaded by its light, with a gloss that follows the view.
    const fh = FACE_HEIGHTS[this.quality.faceDetail] || FACE_HEIGHTS[1];
    for (const art of BODY_ART) {
      this.rotateNormal(art.name === 'front' ? AXIS_Z : AXIS_X, cp, sp, cyw, syw, cr, sr, n);
      const p0 = art.idx[0] * 3;
      const facing = n[0] * (view.ex - world[p0]) + n[1] * (view.ey - world[p0 + 1]) + n[2] * (view.ez - world[p0 + 2]);
      if (facing <= 1e-6) {
        continue;
      }
      const diffuse = Math.max(0, n[0] * LIGHT[0] + n[1] * LIGHT[1] + n[2] * LIGHT[2]);
      const brightness = env.ambient + (1 - env.ambient) * diffuse;
      const toEye = Math.max(0, n[0] * vx + n[1] * vy + n[2] * vz);
      this.rotateNormal(art.tangent, cp, sp, cyw, syw, cr, sr, n);
      this.faceShade = clamp((0.74 - brightness) * 0.9, 0, 0.42);
      this.faceGloss = look.gloss * (0.3 + 0.7 * toEye * toEye);
      this.faceSlide = clamp((n[0] * half[0] + n[1] * half[1] + n[2] * half[2]) * 1.3, -1, 1);
      this.faceGlints = look.glints;
      const innerW = (art.name === 'front' ? W : D) - 2 * r;
      const fw = Math.max(8, Math.round((fh * innerW) / (H - 2 * r)));
      this.drawFaceArt(ctx, frame, e, screen, art.idx, fw, fh, fogT, true);
    }
    this.faceShade = 0;
    this.faceGloss = 0;
    this.faceGlints = 0;

    // Cartoon outline around the silhouette only, then a rim light on its upper edges.
    ctx.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
    ctx.globalCompositeOperation = 'source-over';
    ctx.globalAlpha = alpha * (1 - fogT);
    ctx.lineJoin = 'round';
    const outline = clamp((OUTLINE_WORLD * 1.25 * view.scale) / Math.max(0.3, item.distance), OUTLINE_MIN_PX, OUTLINE_MAX_PX + 0.5);
    ctx.lineWidth = outline;
    ctx.strokeStyle = m.edge;
    this.traceHull(ctx, screen, hull, hullCount, 0, 1);
    ctx.stroke();
    if (fogT < 0.7) {
      ctx.globalCompositeOperation = 'lighter';
      ctx.globalAlpha = alpha * (1 - fogT) * (electric ? (motion ? 0.55 + 0.35 * Math.sin(t * 0.017 + e.seed * 7) : 0.7) : 0.42);
      ctx.strokeStyle = electric ? m.light : m.rim;
      ctx.lineWidth = Math.max(1, outline * (electric ? 0.8 : 0.55));
      this.traceHull(ctx, screen, hull, hullCount, outline * 0.9, electric ? 1 : -0.25);
      ctx.stroke();
      ctx.globalCompositeOperation = 'source-over';
    }
    ctx.globalAlpha = 1;
  }

  /** Rotates a local normal like the stone (pitch, yaw, roll) into out. */
  rotateNormal(local, cp, sp, cyw, syw, cr, sr, out) {
    const x = local[0];
    const y = local[1];
    const z = local[2];
    const y2 = y * cp - z * sp;
    const z2 = y * sp + z * cp;
    const x3 = x * cyw + z2 * syw;
    const z3 = -x * syw + z2 * cyw;
    out[0] = x3 * cr + y2 * sr;
    out[1] = -x3 * sr + y2 * cr;
    out[2] = z3;
    return out;
  }

  /** Convex hull (monotone chain) of `count` screen points into this.hullIdx; returns its size. */
  hull(pts, count) {
    const order = this.hullOrder;
    for (let i = 0; i < count; i += 1) {
      order[i] = i;
    }
    for (let i = 1; i < count; i += 1) {
      const v = order[i];
      const vx = pts[v * 2];
      const vy = pts[v * 2 + 1];
      let j = i - 1;
      while (j >= 0 && (pts[order[j] * 2] > vx || (pts[order[j] * 2] === vx && pts[order[j] * 2 + 1] > vy))) {
        order[j + 1] = order[j];
        j -= 1;
      }
      order[j + 1] = v;
    }
    const out = this.hullIdx;
    let k = 0;
    for (let i = 0; i < count; i += 1) {
      while (k >= 2 && turn(pts, out[k - 2], out[k - 1], order[i]) <= 0) {
        k -= 1;
      }
      out[k] = order[i];
      k += 1;
    }
    for (let i = count - 2, lower = k + 1; i >= 0; i -= 1) {
      while (k >= lower && turn(pts, out[k - 2], out[k - 1], order[i]) <= 0) {
        k -= 1;
      }
      out[k] = order[i];
      k += 1;
    }
    return Math.max(0, k - 1);
  }

  /**
   * Adds the hull to a new path, pulled `inset` pixels towards its centre. Only the edges whose
   * outward direction has a screen y of at most `upward` are traced (1 traces all of them; a
   * negative value keeps the upper edges for a rim light).
   */
  traceHull(ctx, pts, hull, count, inset, upward) {
    ctx.beginPath();
    if (count < 3) {
      return;
    }
    if (inset === 0 && upward >= 1) {
      ctx.moveTo(pts[hull[0] * 2], pts[hull[0] * 2 + 1]);
      for (let i = 1; i < count; i += 1) {
        ctx.lineTo(pts[hull[i] * 2], pts[hull[i] * 2 + 1]);
      }
      ctx.closePath();
      return;
    }
    let cx = 0;
    let cy = 0;
    for (let i = 0; i < count; i += 1) {
      cx += pts[hull[i] * 2];
      cy += pts[hull[i] * 2 + 1];
    }
    cx /= count;
    cy /= count;
    for (let i = 0; i < count; i += 1) {
      const a = hull[i];
      const b = hull[(i + 1) % count];
      let ax = pts[a * 2];
      let ay = pts[a * 2 + 1];
      let bx = pts[b * 2];
      let by = pts[b * 2 + 1];
      const mx = (ax + bx) / 2 - cx;
      const my = (ay + by) / 2 - cy;
      if (my / (Math.hypot(mx, my) || 1) > upward) {
        continue;
      }
      let l = Math.hypot(cx - ax, cy - ay) || 1;
      ax += ((cx - ax) / l) * inset;
      ay += ((cy - ay) / l) * inset;
      l = Math.hypot(cx - bx, cy - by) || 1;
      bx += ((cx - bx) / l) * inset;
      by += ((cy - by) / l) * inset;
      ctx.moveTo(ax, ay);
      ctx.lineTo(bx, by);
    }
  }

  drawBoxStone(ctx, frame, view, item) {
    const e = item.entity;
    const scene = frame.scene;
    const env = this.env;
    const W = scene.width;
    const H = scene.height;
    const half = scene.depth / 2;
    const cr = Math.cos(e.roll);
    const sr = Math.sin(e.roll);
    const cp = Math.cos(e.pitch);
    const sp = Math.sin(e.pitch);
    const cyw = Math.cos(e.yaw);
    const syw = Math.sin(e.yaw);
    const pivotX = scene.pivotX(e.position) + e.offsetX;
    const baseY = e.lift - e.sink * H;
    const centerY = (H / 2) * e.scaleY;
    const pts = this.corners;
    for (let k = 0; k < 8; k += 1) {
      let x = -W / 2 + (CORNER_X[k] * W + W / 2) * e.scaleX;
      let y = CORNER_Y[k] * H * e.scaleY;
      let z = CORNER_Z[k] * half * e.scaleX;
      const dx = x + W / 2;
      const dy = y - centerY;
      const dy2 = dy * cp - z * sp;
      const dz2 = dy * sp + z * cp;
      x = dx * cyw + dz2 * syw - W / 2;
      z = -dx * syw + dz2 * cyw;
      y = dy2 + centerY;
      const wx = pivotX + x * cr + y * sr;
      const wy = baseY - x * sr + y * cr;
      const wz = z + e.offsetZ;
      if (depthOf(view, wx, wy, wz) < STONE_NEAR) {
        return;
      }
      project(view, wx, wy, wz, this.point);
      pts[k * 2] = this.point.x;
      pts[k * 2 + 1] = this.point.y;
    }

    const m = e.preset.material;
    const fogT = item.fog * 0.92;
    ctx.globalAlpha = e.alpha;
    for (const face of FACES) {
      if (face.name === 'right' || !visible(pts, face.idx)) {
        continue;
      }
      const brightness = this.light(face.n, cp, sp, cyw, syw, cr, sr, env.ambient);
      const base = face.name === 'top' ? m.light : face.name === 'bottom' || face.name === 'back' ? m.dark : m.base;
      const lit = shade(base, (brightness - 0.78) * 0.9);
      ctx.fillStyle = fogT > 0.01 ? mix(lit, env.fog, fogT) : lit;
      fillQuad(ctx, pts, face.idx);
    }
    const fh = FACE_HEIGHTS[this.quality.faceDetail] || FACE_HEIGHTS[1];
    for (const art of ART_FACES) {
      if (visible(pts, art.idx)) {
        const fw = Math.max(8, Math.round((fh * (art.name === 'front' ? W : scene.depth)) / H));
        this.drawFaceArt(ctx, frame, e, pts, art.idx, fw, fh, fogT);
      }
    }
    // Cartoon outline (docs/UI_STYLE_GUIDE.md section 7): every visible edge in the stone's ink colour,
    // a constant width in the world (so it thins with distance), fading into the haze.
    ctx.globalCompositeOperation = 'source-over';
    ctx.globalAlpha = e.alpha * (1 - fogT);
    ctx.lineJoin = 'round';
    ctx.lineWidth = clamp((OUTLINE_WORLD * view.scale) / Math.max(0.3, item.distance), OUTLINE_MIN_PX, OUTLINE_MAX_PX);
    ctx.strokeStyle = m.edge;
    ctx.beginPath();
    for (const face of FACES) {
      if (visible(pts, face.idx)) {
        traceQuad(ctx, pts, face.idx);
      }
    }
    if (visible(pts, FRONT)) {
      traceQuad(ctx, pts, FRONT);
    }
    ctx.stroke();
    ctx.globalAlpha = 1;
  }

  /** Face art mapped onto one face; idx lists its bottom-left, bottom-right, top-right and top-left corners. */
  drawFaceArt(ctx, frame, e, pts, idx, fw, fh, fogT, body = false) {
    const env = this.env;
    const m = e.preset.material;
    ctx.globalCompositeOperation = 'source-over';
    ctx.globalAlpha = e.alpha;
    if (!body) {
      ctx.fillStyle = fogT > 0.01 ? mix(m.edge, env.fog, fogT) : m.edge;
      fillQuad(ctx, pts, idx);
    }
    if (fogT < 0.97) {
      const sprite = faceSprite(e.preset, fw, fh, e.revealedIcon, e.revealedColor, body);
      const d = this.dpr;
      const blX = pts[idx[0] * 2];
      const blY = pts[idx[0] * 2 + 1];
      const brX = pts[idx[1] * 2];
      const brY = pts[idx[1] * 2 + 1];
      const trX = pts[idx[2] * 2];
      const trY = pts[idx[2] * 2 + 1];
      const tlX = pts[idx[3] * 2];
      const tlY = pts[idx[3] * 2 + 1];
      if (Math.hypot(trX + blX - tlX - brX, trY + blY - tlY - brY) <= PERSPECTIVE_ERROR_PX) {
        ctx.setTransform((d * (trX - tlX)) / fw, (d * (trY - tlY)) / fw, (d * (blX - tlX)) / fh, (d * (blY - tlY)) / fh, d * tlX, d * tlY);
        this.drawFaceContent(ctx, frame, e, sprite, fw, fh);
      } else {
        // Up close the face is a true trapezoid. The map through the top-left corner is exact on its
        // triangle; the other triangle is then redrawn with its own exact map over nearly identical
        // pixels, so the shared diagonal leaves no seam. Overlays are soft and drawn once.
        const top = [(trX - tlX) / fw, (trY - tlY) / fw, (blX - tlX) / fh, (blY - tlY) / fh, tlX, tlY];
        ctx.save();
        ctx.setTransform(d, 0, 0, d, 0, 0);
        ctx.beginPath();
        ctx.moveTo(blX, blY);
        ctx.lineTo(brX, brY);
        ctx.lineTo(trX, trY);
        ctx.lineTo(tlX, tlY);
        ctx.closePath();
        ctx.clip();
        ctx.setTransform(d * top[0], d * top[1], d * top[2], d * top[3], d * top[4], d * top[5]);
        ctx.globalCompositeOperation = 'source-over';
        ctx.globalAlpha = e.alpha;
        ctx.drawImage(sprite, 0, 0, fw, fh);
        if (e.alpha > 0.999) {
          this.faceTriangle(ctx, sprite, fw, fh, trX, trY, brX, brY, blX, blY,
            [(brX - blX) / fw, (brY - blY) / fw, (brX - trX) / fh, (brY - trY) / fh, trX - brX + blX, trY - brY + blY]);
        }
        ctx.restore();
        ctx.setTransform(d * top[0], d * top[1], d * top[2], d * top[3], d * top[4], d * top[5]);
        this.drawFaceOverlays(ctx, frame, e, fw, fh);
      }
      ctx.setTransform(d, 0, 0, d, 0, 0);
    }
    if (fogT > 0.01) {
      ctx.globalCompositeOperation = 'source-over';
      ctx.globalAlpha = e.alpha * fogT;
      ctx.fillStyle = env.fog;
      fillQuad(ctx, pts, idx);
    }
  }

  /** Face art clipped to one triangle of a face; m maps art pixels to CSS pixels. */
  faceTriangle(ctx, sprite, fw, fh, ax, ay, bx, by, cx, cy, m) {
    const d = this.dpr;
    ctx.save();
    ctx.setTransform(d, 0, 0, d, 0, 0);
    ctx.beginPath();
    ctx.moveTo(ax, ay);
    ctx.lineTo(bx, by);
    ctx.lineTo(cx, cy);
    ctx.closePath();
    ctx.clip();
    ctx.setTransform(d * m[0], d * m[1], d * m[2], d * m[3], d * m[4], d * m[5]);
    ctx.drawImage(sprite, 0, 0, fw, fh);
    ctx.restore();
  }

  drawFaceContent(ctx, frame, e, sprite, fw, fh) {
    ctx.globalAlpha = e.alpha;
    ctx.globalCompositeOperation = 'source-over';
    ctx.drawImage(sprite, 0, 0, fw, fh);
    this.drawFaceOverlays(ctx, frame, e, fw, fh);
  }

  light(n, cp, sp, cyw, syw, cr, sr, ambient) {
    // Rotate the face normal like the box (pitch, yaw, roll) and apply a soft Lambert term.
    let [x, y, z] = n;
    const y2 = y * cp - z * sp;
    const z2 = y * sp + z * cp;
    const x3 = x * cyw + z2 * syw;
    const z3 = -x * syw + z2 * cyw;
    x = x3 * cr + y2 * sr;
    y = -x3 * sr + y2 * cr;
    z = z3;
    return ambient + (1 - ambient) * Math.max(0, x * LIGHT[0] + y * LIGHT[1] + z * LIGHT[2]);
  }

  drawFaceOverlays(ctx, frame, e, fw, fh) {
    const alpha = e.alpha;
    // Modelled bodies: the art turns darker away from the light, and a gloss band slides over it.
    if (this.faceShade > 0.005) {
      ctx.globalCompositeOperation = 'source-over';
      ctx.globalAlpha = alpha * this.faceShade;
      ctx.fillStyle = '#000000';
      ctx.fillRect(0, 0, fw, fh);
    }
    if (this.faceGloss > 0.01) {
      ctx.globalCompositeOperation = 'lighter';
      ctx.globalAlpha = alpha * Math.min(1, this.faceGloss);
      const gloss = glossSprite(this.cache);
      ctx.drawImage(gloss, 64 - this.faceSlide * 60, 0, 128, 128, 0, 0, fw, fh);
      ctx.globalCompositeOperation = 'source-over';
    }
    if (this.faceGlints > 0 && !frame.reducedMotion && this.quality.faceDetail > 1) {
      // Crystal and ice: small glints that twinkle and drift with the view.
      ctx.globalCompositeOperation = 'lighter';
      const s = this.faceSlide;
      for (let i = 0; i < 3; i += 1) {
        const tw = Math.sin(frame.realTime * 0.004 + i * 2.1 + e.seed * 13);
        if (tw <= 0.2) {
          continue;
        }
        const gx = fw * (0.25 + 0.25 * i + 0.18 * s * (i % 2 === 0 ? 1 : -1));
        const gy = fh * (0.18 + 0.3 * i);
        const size = fw * (0.32 + 0.1 * i);
        ctx.globalAlpha = alpha * this.faceGlints * (tw - 0.2);
        ctx.drawImage(particleSprite(this.cache, 'star', GLINT_COLORS[(i + Math.round(e.seed * 7)) % GLINT_COLORS.length], 64), gx - size / 2, gy - size / 2, size, size);
      }
      ctx.globalCompositeOperation = 'source-over';
    }
    let pulse = 0;
    if (e.pulse && !frame.reducedMotion) {
      pulse = e.pulse.intensity * (0.5 + 0.5 * Math.sin((TAU * frame.realTime) / e.pulse.periodMs + e.seed * TAU));
    }
    const glow = Math.max(e.glow, pulse);
    if (glow > 0.01) {
      ctx.globalCompositeOperation = 'lighter';
      ctx.globalAlpha = alpha * glow * 0.8;
      const color = e.glow >= pulse ? e.glowColor : e.pulse.color;
      ctx.drawImage(glowSprite(this.cache, color), -fw * 0.7, -fh * 0.25, fw * 2.4, fh * 1.5);
      ctx.globalCompositeOperation = 'source-over';
    }
    if (e.frost > 0.01) {
      ctx.globalAlpha = alpha * e.frost * 0.85;
      ctx.drawImage(frostSprite(this.cache, fw, fh), 0, 0, fw, fh);
    }
    if (e.rainbow > 0.01) {
      ctx.globalCompositeOperation = 'lighter';
      ctx.globalAlpha = alpha * e.rainbow * 0.55;
      ctx.drawImage(rainbowSprite(this.cache, fw, fh), 0, 0, fw, fh);
      ctx.globalCompositeOperation = 'source-over';
    }
    if (e.highlight > 0.01) {
      ctx.globalAlpha = alpha * e.highlight;
      ctx.strokeStyle = '#ffe66d';
      ctx.lineWidth = fw * 0.08;
      roundedRect(ctx, 2, 2, fw - 4, fh - 4, fw * 0.2);
      ctx.stroke();
    }
    if (e.shimmerPeriod > 0 && this.quality.faceDetail > 0 && !frame.reducedMotion) {
      const phase = ((frame.realTime / e.shimmerPeriod) + e.seed) % 1;
      if (phase < 0.3) {
        const p = phase / 0.3;
        const y = -fh * 0.4 + p * fh * 1.8;
        ctx.save();
        roundedRect(ctx, 1, 1, fw - 2, fh - 2, fw * 0.2);
        ctx.clip();
        ctx.globalCompositeOperation = 'lighter';
        ctx.globalAlpha = alpha * 0.35 * Math.sin(p * Math.PI);
        ctx.fillStyle = '#ffffff';
        ctx.beginPath();
        ctx.moveTo(0, y);
        ctx.lineTo(fw, y - fw * 0.8);
        ctx.lineTo(fw, y - fw * 0.8 + fh * 0.12);
        ctx.lineTo(0, y + fh * 0.12);
        ctx.closePath();
        ctx.fill();
        ctx.restore();
      }
    }
  }

  drawEmptyHint(ctx, frame, view) {
    const scene = frame.scene;
    const x = typeof frame.nextSlot === 'number' ? frame.nextSlot : scene.stoneX(0);
    const y = scene.height + 0.4;
    if (depthOf(view, x, y, 0) < NEAR_PLANE) {
      return;
    }
    project(view, x, y, 0, this.point);
    ctx.save();
    ctx.globalAlpha = 0.95;
    ctx.font = `900 18px ${FONT}`;
    // Keep the whole hint on screen on narrow phones: clamp by its own measured width.
    const half = Math.min(this.cssWidth / 2, ctx.measureText(frame.emptyHint).width / 2 + 12);
    const tx = clamp(this.point.x, half, this.cssWidth - half);
    const ty = clamp(this.point.y, 24, this.cssHeight - 24);
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    outlinedText(ctx, frame.emptyHint, tx, ty, 18, '#ffffff', '#0b347f', 0.3);
    ctx.restore();
  }

  // ---- Effects -----------------------------------------------------------------------------

  drawEffects(ctx, frame, view) {
    const fx = frame.effects;
    ctx.globalCompositeOperation = 'lighter';
    for (const g of fx.glows.items) {
      if (!g.active || g.age < 0) {
        continue;
      }
      const t = g.age / g.life;
      project(view, g.x, g.y, g.z, this.point);
      if (this.point.depth < NEAR_PLANE) {
        continue;
      }
      const r = g.radius * this.point.k * (0.8 + 0.4 * ease.outCubic(t));
      ctx.globalAlpha = clamp01(g.intensity * (t < 0.15 ? t / 0.15 : (1 - t) ** 1.5));
      ctx.drawImage(glowSprite(this.cache, g.color), this.point.x - r, this.point.y - r, r * 2, r * 2);
    }
    for (const r of fx.rays.items) {
      if (!r.active || r.age < 0) {
        continue;
      }
      const t = r.age / r.life;
      project(view, r.x, r.y, r.z, this.point);
      if (this.point.depth < NEAR_PLANE) {
        continue;
      }
      const length = r.length * this.point.k * ease.outCubic(Math.min(1, t * 2.2));
      const width = r.width * this.point.k;
      ctx.globalAlpha = (1 - t) * 0.85;
      for (let i = 0; i < r.count; i += 1) {
        const a = r.seed + (i * TAU) / r.count + t * 0.7;
        const ca = Math.cos(a);
        const sa = Math.sin(a);
        ctx.fillStyle = r.colors[i % r.colors.length];
        ctx.beginPath();
        ctx.moveTo(this.point.x - sa * width, this.point.y + ca * width);
        ctx.lineTo(this.point.x + ca * length, this.point.y + sa * length);
        ctx.lineTo(this.point.x + sa * width, this.point.y - ca * width);
        ctx.closePath();
        ctx.fill();
      }
    }
    for (const a of fx.arcs.items) {
      if (!a.active || a.age < 0) {
        continue;
      }
      this.drawArc(ctx, view, a);
    }
    for (const b of fx.beams.items) {
      if (!b.active || b.age < 0) {
        continue;
      }
      this.drawBeam(ctx, view, b);
    }
    ctx.globalCompositeOperation = 'source-over';
    if (fx.domes) {
      for (const dome of fx.domes.items) {
        if (dome.active && dome.age >= 0) {
          this.drawDome(ctx, view, dome);
        }
      }
    }
    for (const ring of fx.rings.items) {
      if (!ring.active || ring.age < 0) {
        continue;
      }
      const t = ring.age / ring.life;
      const u = ring.inward ? 1 - ease.outQuad(t) : ease.outCubic(t);
      const radius = 0.08 + (ring.radius - 0.08) * u;
      project(view, ring.x, ring.y, ring.z, this.point);
      if (this.point.depth < NEAR_PLANE) {
        continue;
      }
      const rx = radius * this.point.k;
      let ry = rx;
      if (ring.plane === 'floor') {
        project(view, ring.x, ring.y, ring.z + radius, this.point2);
        ry = Math.max(1, Math.abs(this.point2.y - this.point.y));
      }
      ctx.globalAlpha = (1 - t) * (ring.inward ? Math.min(1, t * 4) : 1) * 0.9;
      ctx.strokeStyle = ring.color;
      ctx.lineWidth = Math.max(1, ring.width * this.point.k * (1 - t * 0.6));
      ctx.beginPath();
      ctx.ellipse(this.point.x, this.point.y, rx, ry, 0, 0, TAU);
      ctx.stroke();
    }
    this.drawParticles(ctx, frame, view, false);
    ctx.globalCompositeOperation = 'lighter';
    this.drawParticles(ctx, frame, view, true);
    ctx.globalCompositeOperation = 'source-over';
    if (fx.emblems) {
      for (const emblem of fx.emblems.items) {
        if (emblem.active && emblem.age >= 0) {
          this.drawEmblem(ctx, view, emblem);
        }
      }
    }
    ctx.globalAlpha = 1;
  }

  /** Translucent shield bubble over a stone: pops in, pulses twice and fades. */
  drawDome(ctx, view, dome) {
    const t = dome.age / dome.life;
    project(view, dome.x, dome.y, dome.z, this.point);
    if (this.point.depth < NEAR_PLANE * 2) {
      return;
    }
    const grow = t < 0.25 ? ease.outBack(t / 0.25) : 1;
    const fade = t > 0.62 ? 1 - (t - 0.62) / 0.38 : 1;
    const radius = dome.radius * grow;
    const cx = this.point.x;
    const cy = this.point.y;
    const rx = Math.max(1, radius * this.point.k);
    project(view, dome.x, dome.y + radius, dome.z, this.point2);
    const rv = Math.max(1, cy - this.point2.y);
    project(view, dome.x, dome.y, dome.z + radius, this.pa);
    const ry = Math.max(1, Math.abs(this.pa.y - cy));
    const pulse = 0.5 + 0.5 * Math.cos(t * TAU * dome.pulses);
    const color = dome.color;
    ctx.globalAlpha = fade;
    ctx.beginPath();
    ctx.ellipse(cx, cy, rx, rv, 0, Math.PI, TAU);
    ctx.ellipse(cx, cy, rx, ry, 0, 0, Math.PI);
    ctx.closePath();
    const g = ctx.createRadialGradient(cx, cy - rv * 0.4, rx * 0.1, cx, cy - rv * 0.3, Math.max(rx, rv) * 1.05);
    g.addColorStop(0, rgba(color, 0.04));
    g.addColorStop(0.65, rgba(color, 0.14 + 0.1 * pulse));
    g.addColorStop(1, rgba(color, 0.42 + 0.22 * pulse));
    ctx.fillStyle = g;
    ctx.fill();
    ctx.globalCompositeOperation = 'lighter';
    ctx.strokeStyle = rgba(color, 0.85);
    ctx.lineWidth = Math.max(1.5, rx * 0.035);
    ctx.stroke();
    // Faint lattice: two rings of latitude and two meridians.
    ctx.lineWidth = 1;
    ctx.strokeStyle = rgba('#ffffff', 0.12 + 0.3 * pulse);
    for (const f of [0.42, 0.76]) {
      const k = Math.sqrt(1 - f * f);
      ctx.beginPath();
      ctx.ellipse(cx, cy - rv * f, rx * k, ry * k, 0, 0, Math.PI);
      ctx.stroke();
    }
    for (const k of [0.38, 0.74]) {
      ctx.beginPath();
      ctx.ellipse(cx, cy, rx * k, rv, 0, Math.PI, TAU);
      ctx.stroke();
    }
    ctx.fillStyle = rgba('#ffffff', 0.45);
    ctx.beginPath();
    ctx.ellipse(cx - rx * 0.42, cy - rv * 0.62, rx * 0.2, rv * 0.09, -0.55, 0, TAU);
    ctx.fill();
    ctx.globalCompositeOperation = 'source-over';
    ctx.globalAlpha = 1;
  }

  /** World-anchored emblem badge (attack swords, shield) that pops in with a glow and fades. */
  drawEmblem(ctx, view, emblem) {
    const t = emblem.age / emblem.life;
    project(view, emblem.x, emblem.y + t * 0.18, emblem.z, this.point);
    if (this.point.depth < NEAR_PLANE * 2) {
      return;
    }
    const pop = t < 0.22 ? ease.outBack(t / 0.22) : 1;
    const fade = t > 0.72 ? 1 - (t - 0.72) / 0.28 : 1;
    const size = emblem.size * this.point.k * pop * (1 + 0.05 * Math.sin(t * TAU * 2));
    if (size < 3) {
      return;
    }
    ctx.globalCompositeOperation = 'lighter';
    ctx.globalAlpha = 0.7 * fade;
    ctx.drawImage(glowSprite(this.cache, emblem.color), this.point.x - size * 1.3, this.point.y - size * 1.3, size * 2.6, size * 2.6);
    ctx.globalCompositeOperation = 'source-over';
    ctx.globalAlpha = fade;
    ctx.drawImage(emblemSprite(this.cache, emblem.icon, emblem.color, size * this.dpr), this.point.x - size / 2, this.point.y - size / 2, size, size);
    ctx.globalAlpha = 1;
  }

  drawArc(ctx, view, arc) {
    const t = arc.age / arc.life;
    const flicker = Math.floor(arc.age * 30);
    const rng = createRng((arc.seed * 997 + flicker * 131) | 0);
    project(view, arc.x, arc.y, arc.z, this.point);
    project(view, arc.bx, arc.by, arc.bz, this.point2);
    if (this.point.depth < NEAR_PLANE || this.point2.depth < NEAR_PLANE) {
      return;
    }
    const ax = this.point.x;
    const ay = this.point.y;
    const bx = this.point2.x;
    const by = this.point2.y;
    const length = Math.hypot(bx - ax, by - ay);
    const nx = -(by - ay) / (length || 1);
    const ny = (bx - ax) / (length || 1);
    const segments = 7;
    const path = [];
    for (let i = 0; i <= segments; i += 1) {
      const u = i / segments;
      const jitter = i === 0 || i === segments ? 0 : (rng.next() - 0.5) * length * 0.35;
      path.push(ax + (bx - ax) * u + nx * jitter, ay + (by - ay) * u + ny * jitter);
    }
    const alpha = (1 - t) * (0.6 + 0.4 * rng.next());
    for (const [width, color, a] of [[6, arc.color, 0.35], [2, '#ffffff', 0.95]]) {
      ctx.globalAlpha = alpha * a;
      ctx.strokeStyle = color;
      ctx.lineWidth = width;
      ctx.beginPath();
      ctx.moveTo(path[0], path[1]);
      for (let i = 2; i < path.length; i += 2) {
        ctx.lineTo(path[i], path[i + 1]);
      }
      ctx.stroke();
    }
  }

  drawBeam(ctx, view, beam) {
    const t = beam.age / beam.life;
    project(view, beam.x, beam.y, beam.z, this.point);
    project(view, beam.bx, beam.by, beam.bz, this.point2);
    if (this.point.depth < NEAR_PLANE || this.point2.depth < NEAR_PLANE) {
      return;
    }
    const grow = ease.outCubic(Math.min(1, t * 3));
    const ex = this.point.x + (this.point2.x - this.point.x) * grow;
    const ey = this.point.y + (this.point2.y - this.point.y) * grow;
    for (const [width, color, a] of [[10, beam.color, 0.3], [3, '#ffffff', 0.85]]) {
      ctx.globalAlpha = (1 - t) * a;
      ctx.strokeStyle = color;
      ctx.lineWidth = width;
      ctx.beginPath();
      ctx.moveTo(this.point.x, this.point.y);
      ctx.lineTo(ex, ey);
      ctx.stroke();
    }
    const u = (t * 2.5) % 1;
    const px = this.point.x + (ex - this.point.x) * u;
    const py = this.point.y + (ey - this.point.y) * u;
    ctx.globalAlpha = 1 - t;
    ctx.drawImage(glowSprite(this.cache, beam.color), px - 14, py - 14, 28, 28);
  }

  drawParticles(ctx, frame, view, additive) {
    const pool = frame.effects.particles;
    const w = this.cssWidth;
    const h = this.cssHeight;
    const d = this.dpr;
    const glints = this.quality.faceDetail > 0;
    for (let i = 0; i < pool.count; i += 1) {
      const age = pool.age[i];
      if (age < 0) {
        continue;
      }
      const flags = pool.flags[i];
      const own = ((flags & ParticleFlag.Additive) !== 0) === additive;
      const shape = shapeName(pool.shape[i]);
      // Coins, gems and shards are drawn in the normal pass and get their glint in the additive pass.
      const shiny = shape === 'coin' || shape === 'gem' || shape === 'shard';
      if (!own && !(additive && shiny && glints)) {
        continue;
      }
      project(view, pool.x[i], pool.y[i], pool.z[i], this.point);
      if (this.point.depth < NEAR_PLANE) {
        continue;
      }
      const t = age / pool.life[i];
      const size = pool.size[i] * (1 + (pool.grow[i] - 1) * t) * this.point.k;
      const px = this.point.x;
      const py = this.point.y;
      if (size < 0.4 || px < -size || px > w + size || py < -size || py > h + size) {
        continue;
      }
      let alpha = (t < 0.1 ? t / 0.1 : 1) * (t > 0.7 ? (1 - t) / 0.3 : 1);
      if (flags & ParticleFlag.Twinkle) {
        alpha *= 0.55 + 0.45 * Math.sin(age * 18 + pool.phase[i]);
      }
      if (alpha <= 0.01) {
        continue;
      }
      const color = palette[pool.color[i]];
      if (!own) {
        // Glint: a short star flash when the facet or the coin face turns to the light.
        const flash = shape === 'coin'
          ? Math.cos(age * 9 + pool.phase[i])
          : Math.sin(age * 11 + pool.phase[i] * 3);
        if (flash > 0.82) {
          const k = (flash - 0.82) / 0.18;
          const gs = size * (0.9 + 0.8 * k);
          ctx.globalAlpha = alpha * k;
          ctx.drawImage(particleSprite(this.cache, 'star', shape === 'coin' ? '#fff6c8' : mix(color, '#ffffff', 0.5), gs * d), px - gs * 0.35 - gs / 2, py - gs * 0.3 - gs / 2, gs, gs);
        }
        continue;
      }
      const sprite = particleSprite(this.cache, shape, color, size * d);
      ctx.globalAlpha = alpha;
      if (shape === 'coin') {
        // A coin spins about its vertical axis: the face narrows to the milled rim and widens again.
        const spin = (flags & ParticleFlag.Flip) ? Math.cos(age * 9 + pool.phase[i]) : 1;
        const width = Math.abs(spin);
        const tilt = pool.rot[i] * 0.25;
        const ca = Math.cos(tilt) * d;
        const sa = Math.sin(tilt) * d;
        ctx.setTransform(ca, sa, -sa, ca, px * d, py * d);
        if (width > 0.12) {
          ctx.drawImage(sprite, (-size * width) / 2, -size / 2, size * width, size);
        }
        if (width < 0.45) {
          const edge = size * (0.16 + 0.1 * (1 - width / 0.45));
          ctx.drawImage(coinEdgeSprite(this.cache, color), -edge / 2 + (spin > 0 ? 1 : -1) * size * width * 0.42, -size * 0.47, edge, size * 0.94);
        }
        ctx.setTransform(d, 0, 0, d, 0, 0);
      } else if (shape === 'spark' || shape === 'confetti' || shape === 'shard' || shape === 'flake' || shape === 'gem' || shape === 'star') {
        let angle = pool.rot[i];
        let sx = 1;
        let length = size;
        if (shape === 'spark') {
          angle = Math.atan2(-pool.vy[i], pool.vx[i]);
          length = size * 2.4;
        } else if (flags & ParticleFlag.Flip) {
          sx = Math.cos(age * 7 + pool.phase[i]);
        }
        const ca = Math.cos(angle) * d;
        const sa = Math.sin(angle) * d;
        ctx.setTransform(ca * sx, sa * sx, -sa, ca, px * d, py * d);
        ctx.drawImage(sprite, -length / 2, -size / 2, length, size);
        ctx.setTransform(d, 0, 0, d, 0, 0);
      } else {
        ctx.drawImage(sprite, px - size / 2, py - size / 2, size, size);
      }
    }
  }

  drawPopups(ctx, frame, view) {
    for (const p of frame.effects.popups.items) {
      if (!p.active || p.age < 0) {
        continue;
      }
      const t = p.age / p.life;
      const rise = ease.outCubic(Math.min(1, t * 1.3)) * (p.big ? 0.75 : 0.5);
      project(view, p.x, p.y + rise, p.z, this.point);
      if (this.point.depth < NEAR_PLANE) {
        continue;
      }
      const pop = t < 0.18 ? ease.outBack(t / 0.18) : 1;
      const zoom = clamp(this.point.k / 100, 0.7, 1.3);
      const size = (p.big ? 28 : 19) * pop * zoom;
      if (size < 4) {
        continue;
      }
      ctx.globalAlpha = t > 0.65 ? 1 - (t - 0.65) / 0.35 : 1;
      ctx.font = `900 ${Math.round(size)}px ${FONT}`;
      ctx.textBaseline = 'middle';
      ctx.textAlign = 'left';
      const textWidth = ctx.measureText(p.text).width;
      const iconSize = size * 1.1;
      const left = this.point.x - (iconSize + 4 + textWidth) / 2;
      const y = Math.max(iconSize * 0.6, this.point.y);
      ctx.drawImage(iconSprite(this.cache, p.icon, p.color, iconSize * this.dpr), left, y - iconSize / 2, iconSize, iconSize);
      outlinedText(ctx, p.text, left + iconSize + 4, y, size, p.big ? '#fff3a8' : '#ffffff', TEXT_INK, 0.26);
    }
    ctx.globalAlpha = 1;
  }

  drawScreenEffects(ctx, frame) {
    const w = this.cssWidth;
    const h = this.cssHeight;
    const env = this.env;
    const fx = frame.effects;
    for (const b of fx.banners.items) {
      if (!b.active || b.age < 0) {
        continue;
      }
      this.drawBanner(ctx, b, w, h);
    }
    for (const f of fx.flashes.items) {
      if (!f.active || f.age < 0) {
        continue;
      }
      const t = f.age / f.life;
      ctx.globalAlpha = f.alpha * (1 - t) * (1 - t);
      ctx.fillStyle = f.color;
      ctx.fillRect(0, 0, w, h);
    }
    const key = `${w}x${h}|${env.vignette}|${env.vignetteStrength}`;
    if (key !== this.vignetteKey) {
      this.vignette = this.buildVignette(w, h, env.vignette, env.vignetteStrength);
      this.vignetteKey = key;
    }
    // The vignette deepens during slow motion to frame the suspense.
    ctx.globalAlpha = Math.min(1, 0.5 + frame.slowmo * 0.5);
    ctx.drawImage(this.vignette, 0, 0, w, h);
    if (frame.slowmo > 0) {
      ctx.globalAlpha = frame.slowmo * 0.3;
      ctx.fillStyle = env.vignette;
      ctx.fillRect(0, 0, w, h);
    }
    ctx.globalAlpha = 1;
  }

  /** Drawn at half opacity at rest, so its edge reaches `strength`. */
  buildVignette(w, h, color, strength) {
    const canvas = makeCanvas(w * this.dpr, h * this.dpr);
    const ctx = canvas.getContext('2d');
    ctx.scale(this.dpr, this.dpr);
    const g = ctx.createRadialGradient(w / 2, h * 0.55, Math.min(w, h) * 0.35, w / 2, h * 0.55, Math.max(w, h) * 0.75);
    g.addColorStop(0, rgba(color, 0));
    g.addColorStop(1, rgba(color, Math.min(1, strength * 2)));
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, w, h);
    return canvas;
  }

  drawBanner(ctx, banner, w, h) {
    const t = banner.age / banner.life;
    const appear = t < 0.18 ? ease.outBack(t / 0.18) : 1;
    ctx.globalAlpha = t > 0.82 ? 1 - (t - 0.82) / 0.18 : 1;
    const size = Math.min(64, w * 0.1) * appear;
    if (size < 4) {
      return;
    }
    const cx = w / 2;
    const cy = h * 0.3 + Math.sin(t * Math.PI * 2) * 2;
    ctx.save();
    ctx.translate(cx, cy);
    ctx.rotate(Math.sin(t * Math.PI * 3) * 0.02);
    ctx.font = `900 ${Math.round(size)}px ${FONT}`;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    const fill = ctx.createLinearGradient(0, -size / 2, 0, size / 2);
    fill.addColorStop(0, '#fffbe0');
    fill.addColorStop(0.45, banner.color);
    fill.addColorStop(1, '#ff8a00');
    outlinedText(ctx, banner.text, 0, 0, size, fill, TEXT_INK, 0.22);
    if (banner.items.length > 0) {
      const itemSize = size * 0.42;
      ctx.font = `900 ${Math.round(itemSize)}px ${FONT}`;
      const widths = banner.items.map((item) => itemSize * 1.2 + ctx.measureText(item.text).width);
      const gap = itemSize;
      let x = -(widths.reduce((sum, width) => sum + width, 0) + gap * (widths.length - 1)) / 2;
      const y = size * 1.02;
      ctx.textAlign = 'left';
      banner.items.forEach((item, index) => {
        ctx.drawImage(iconSprite(this.cache, item.icon, item.color, itemSize * this.dpr), x, y - itemSize / 2, itemSize, itemSize);
        outlinedText(ctx, item.text, x + itemSize * 1.2, y, itemSize, '#ffffff', TEXT_INK, 0.26);
        x += widths[index] + gap;
      });
    }
    ctx.restore();
  }

  // ---- Overlay (HUD flights) ------------------------------------------------------------------

  renderOverlay(frame) {
    const ctx = this.octx;
    if (!ctx) {
      return;
    }
    const flights = frame.effects.flights.items;
    let any = false;
    for (const f of flights) {
      if (f.active) {
        any = true;
        break;
      }
    }
    if (!any && !this.overlayDirty) {
      return;
    }
    const d = this.dpr;
    ctx.setTransform(d, 0, 0, d, 0, 0);
    ctx.clearRect(0, 0, this.overlayWidth, this.overlayHeight);
    for (const f of flights) {
      if (!f.active || f.age < 0) {
        continue;
      }
      const base = clamp01(f.age / f.life);
      for (let ghost = 3; ghost >= 0; ghost -= 1) {
        const t = ease.inOutQuad(clamp01(base - ghost * 0.045));
        const u = 1 - t;
        const x = u * u * f.sx + 2 * u * t * f.cx + t * t * f.tx;
        const y = u * u * f.sy + 2 * u * t * f.cy + t * t * f.ty;
        const size = 26 * (1 + 0.3 * Math.sin(Math.PI * t)) * (t > 0.85 ? 1 - ((t - 0.85) / 0.15) * 0.45 : 1);
        if (ghost === 0) {
          ctx.globalCompositeOperation = 'lighter';
          ctx.globalAlpha = 0.45;
          ctx.drawImage(glowSprite(this.cache, f.color), x - size, y - size, size * 2, size * 2);
          ctx.globalCompositeOperation = 'source-over';
          ctx.globalAlpha = 1;
          ctx.drawImage(iconSprite(this.cache, f.icon, f.color, size * d), x - size / 2, y - size / 2, size, size);
        } else {
          ctx.globalAlpha = 0.22 / ghost;
          ctx.drawImage(iconSprite(this.cache, f.icon, f.color, size * d), x - size / 2, y - size / 2, size, size);
        }
      }
    }
    ctx.globalAlpha = 1;
    this.overlayDirty = any;
  }
}

function visible(pts, idx) {
  let area = 0;
  for (let i = 0; i < idx.length; i += 1) {
    const a = idx[i] * 2;
    const b = idx[(i + 1) % idx.length] * 2;
    area += pts[a] * pts[b + 1] - pts[b] * pts[a + 1];
  }
  return area < -0.5;
}

/**
 * Outlined lettering (docs/UI_STYLE_GUIDE.md section 4): a darker copy below for depth, a thick
 * round-joined outline, then the fill (a colour or a gradient).
 */
function outlinedText(ctx, text, x, y, size, fill, ink, outline) {
  ctx.lineJoin = 'round';
  ctx.lineWidth = size * outline;
  ctx.strokeStyle = ink;
  ctx.fillStyle = ink;
  ctx.strokeText(text, x, y + size * 0.08);
  ctx.fillText(text, x, y + size * 0.08);
  ctx.strokeText(text, x, y);
  ctx.fillStyle = fill;
  ctx.fillText(text, x, y);
}

function fillQuad(ctx, pts, idx) {
  ctx.beginPath();
  traceQuad(ctx, pts, idx);
  ctx.fill();
}

/** Adds one closed polygon to the current path. */
function traceQuad(ctx, pts, idx) {
  ctx.moveTo(pts[idx[0] * 2], pts[idx[0] * 2 + 1]);
  for (let i = 1; i < idx.length; i += 1) {
    ctx.lineTo(pts[idx[i] * 2], pts[idx[i] * 2 + 1]);
  }
  ctx.closePath();
}
