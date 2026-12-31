// Shared Three.js helpers for the 3D scenes (Tower and Rocco). Three r160 is vendored locally in /visual/vendor
// so the client stays self-only and offline. No network, no storage, no game state in this module.
import * as THREE from '../../visual/vendor/three.module.min.js';

export { THREE };

export const PALETTE = Object.freeze({
  skyTop: '#6fe4ff',
  skyMid: '#21a8f5',
  skyDeep: '#0b6fd0',
  cloud: '#ffffff',
  grassLight: '#9bec63',
  grassMid: '#40bf4f',
  grassDark: '#1e8f3e',
  boardLight: '#ffcf6b',
  boardMid: '#f39a2e',
  boardDark: '#c66a13',
  cream: '#fff8e7',
  creamWarm: '#ffe9b8',
  stoneLight: '#fff7e7',
  stoneMid: '#f4dcae',
  stoneShade: '#d9b072',
  goldLight: '#fff6c2',
  gold: '#ffd45c',
  goldMid: '#f4a51c',
  goldDark: '#b96508',
  ink: '#4a2a09',
  redLight: '#ff8d7d',
  red: '#f0443a',
  redDark: '#b91f27',
  blueLight: '#8ee7ff',
  blue: '#32aef3',
  blueDark: '#0b66b0',
  mint: '#8ef0bd',
  mintDark: '#1c9437',
  violet: '#8c54e8',
  pink: '#ff8fb8',
  pinkLight: '#ffc2e0',
  pinkDark: '#b51f63',
  wood: '#a55c28',
  woodDark: '#6b3a14',
  furLight: '#b9c6db',
  furMid: '#8397b8',
  furDark: '#44557a',
  furDeep: '#2c3752',
  belly: '#fff1dc',
  nose: '#ff7fa5',
  eye: '#182238',
  eyeGlint: '#ffffff',
});

export const clamp = (v, min, max) => Math.max(min, Math.min(max, v));
export const lerp = (a, b, t) => a + (b - a) * t;
export const easeOutCubic = (t) => 1 - Math.pow(1 - clamp(t, 0, 1), 3);
export const easeOutBack = (t) => {
  const c = 1.70158;
  const x = clamp(t, 0, 1) - 1;
  return 1 + (c + 1) * x * x * x + c * x * x;
};
export const smoothstep = (t) => {
  const x = clamp(t, 0, 1);
  return x * x * (3 - 2 * x);
};

export function supportsWebGL2() {
  try {
    const probe = document.createElement('canvas');
    const gl = probe.getContext('webgl2', { failIfMajorPerformanceCaveat: false });
    if (!gl) {
      return false;
    }
    gl.getExtension('WEBGL_lose_context')?.loseContext();
    return true;
  } catch {
    return false;
  }
}

export function createRenderer(canvas, { alpha = false, shadows = false, dprMax = 2, exposure = 1.08 } = {}) {
  const renderer = new THREE.WebGLRenderer({
    canvas,
    alpha,
    antialias: true,
    powerPreference: 'high-performance',
    premultipliedAlpha: false,
  });
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = exposure;
  renderer.setPixelRatio(Math.min(dprMax, window.devicePixelRatio || 1));
  if (alpha) {
    renderer.setClearColor(0x000000, 0);
  }
  if (shadows) {
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFSoftShadowMap;
  }
  return renderer;
}

export function createCanvasTexture(width, height, draw, { srgb = true, wrap = false, nearest = false } = {}) {
  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = height;
  const ctx = canvas.getContext('2d');
  if (ctx) {
    draw(ctx, width, height);
  }
  const texture = new THREE.CanvasTexture(canvas);
  if (srgb) {
    texture.colorSpace = THREE.SRGBColorSpace;
  }
  if (wrap) {
    texture.wrapS = THREE.RepeatWrapping;
    texture.wrapT = THREE.RepeatWrapping;
  }
  if (nearest) {
    texture.magFilter = THREE.NearestFilter;
    texture.minFilter = THREE.NearestFilter;
  }
  texture.anisotropy = 4;
  texture.needsUpdate = true;
  return texture;
}

export function createSkyEnvironment(renderer, { top = PALETTE.skyTop, mid = PALETTE.skyMid, horizon = '#d9f6ff', bottom = PALETTE.grassLight, sun = true } = {}) {
  const equirect = createCanvasTexture(1024, 512, (ctx, w, h) => {
    const sky = ctx.createLinearGradient(0, 0, 0, h);
    sky.addColorStop(0, top);
    sky.addColorStop(0.34, mid);
    sky.addColorStop(0.5, horizon);
    sky.addColorStop(0.54, horizon);
    sky.addColorStop(0.68, bottom);
    sky.addColorStop(1, '#1d7a45');
    ctx.fillStyle = sky;
    ctx.fillRect(0, 0, w, h);

    if (sun) {
      const sx = w * 0.74;
      const sy = h * 0.2;
      const glow = ctx.createRadialGradient(sx, sy, 4, sx, sy, w * 0.26);
      glow.addColorStop(0, 'rgba(255, 250, 210, 1)');
      glow.addColorStop(0.18, 'rgba(255, 232, 150, 0.8)');
      glow.addColorStop(0.5, 'rgba(255, 214, 120, 0.28)');
      glow.addColorStop(1, 'rgba(255, 214, 120, 0)');
      ctx.fillStyle = glow;
      ctx.fillRect(0, 0, w, h);
      ctx.fillStyle = '#fffbe2';
      ctx.beginPath();
      ctx.arc(sx, sy, 26, 0, Math.PI * 2);
      ctx.fill();
    }

    const puffs = [[0.12, 0.36, 42], [0.36, 0.3, 34], [0.58, 0.4, 48], [0.88, 0.32, 38], [0.24, 0.46, 26], [0.68, 0.44, 30]];
    ctx.fillStyle = 'rgba(255,255,255,0.78)';
    for (const [fx, fy, r] of puffs) {
      const x = fx * w;
      const y = fy * h;
      ctx.beginPath();
      ctx.arc(x, y, r, 0, Math.PI * 2);
      ctx.arc(x + r * 0.9, y - r * 0.25, r * 1.15, 0, Math.PI * 2);
      ctx.arc(x + r * 1.9, y, r, 0, Math.PI * 2);
      ctx.rect(x, y, r * 1.9, r);
      ctx.fill();
    }
  });
  equirect.mapping = THREE.EquirectangularReflectionMapping;
  equirect.needsUpdate = true;
  const pmrem = new THREE.PMREMGenerator(renderer);
  pmrem.compileEquirectangularShader();
  const envTarget = pmrem.fromEquirectangular(equirect);
  pmrem.dispose();
  return { environment: envTarget.texture, background: equirect, dispose: () => { envTarget.dispose(); equirect.dispose(); } };
}

export function createGlowTexture(color = '#fff3b0') {
  return createCanvasTexture(128, 128, (ctx, w, h) => {
    const g = ctx.createRadialGradient(w / 2, h / 2, 1, w / 2, h / 2, w / 2);
    g.addColorStop(0, '#ffffff');
    g.addColorStop(0.22, color);
    g.addColorStop(0.55, color.replace(/^#/, '') ? `${color}66` : 'rgba(255,255,255,0.35)');
    g.addColorStop(1, 'rgba(255,255,255,0)');
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, w, h);
  }, { srgb: true });
}

export function createBlobShadowTexture() {
  return createCanvasTexture(128, 128, (ctx, w, h) => {
    const g = ctx.createRadialGradient(w / 2, h / 2, 2, w / 2, h / 2, w / 2);
    g.addColorStop(0, 'rgba(18, 48, 40, 0.42)');
    g.addColorStop(0.55, 'rgba(18, 48, 40, 0.22)');
    g.addColorStop(1, 'rgba(18, 48, 40, 0)');
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, w, h);
  });
}

const roundedShape = (w, h, r) => {
  const shape = new THREE.Shape();
  const rr = Math.max(0, Math.min(r, w / 2, h / 2));
  const x = -w / 2;
  const y = -h / 2;
  shape.moveTo(x + rr, y);
  shape.lineTo(x + w - rr, y);
  shape.quadraticCurveTo(x + w, y, x + w, y + rr);
  shape.lineTo(x + w, y + h - rr);
  shape.quadraticCurveTo(x + w, y + h, x + w - rr, y + h);
  shape.lineTo(x + rr, y + h);
  shape.quadraticCurveTo(x, y + h, x, y + h - rr);
  shape.lineTo(x, y + rr);
  shape.quadraticCurveTo(x, y, x + rr, y);
  return shape;
};

export function roundedBoxGeometry(w, h, d, radius = 0.08, bevel = 0.045) {
  const b = Math.max(0.001, Math.min(bevel, w / 4, h / 4, d / 4));
  const depth = Math.max(0.002, d - b * 2);
  const geo = new THREE.ExtrudeGeometry(roundedShape(Math.max(0.01, w - b * 2), Math.max(0.01, h - b * 2), Math.max(0, radius - b)), {
    depth,
    bevelEnabled: true,
    bevelSegments: 2,
    steps: 1,
    bevelSize: b,
    bevelThickness: b,
    curveSegments: 6,
  });
  geo.center();
  return geo;
}

export function shieldGeometry(size = 0.28, depth = 0.08) {
  const s = size;
  const shape = new THREE.Shape();
  shape.moveTo(0, s * 0.62);
  shape.quadraticCurveTo(s * 0.42, s * 0.5, s * 0.52, s * 0.3);
  shape.lineTo(s * 0.52, -s * 0.12);
  shape.quadraticCurveTo(s * 0.4, -s * 0.52, 0, -s * 0.7);
  shape.quadraticCurveTo(-s * 0.4, -s * 0.52, -s * 0.52, -s * 0.12);
  shape.lineTo(-s * 0.52, s * 0.3);
  shape.quadraticCurveTo(-s * 0.42, s * 0.5, 0, s * 0.62);
  const geo = new THREE.ExtrudeGeometry(shape, { depth, bevelEnabled: true, bevelSegments: 2, bevelSize: depth * 0.35, bevelThickness: depth * 0.35, curveSegments: 8 });
  geo.center();
  return geo;
}

export function starGeometry(outer = 0.2, inner = outer * 0.46, points = 5, depth = 0.07) {
  const shape = new THREE.Shape();
  for (let i = 0; i < points * 2; i++) {
    const radius = i % 2 === 0 ? outer : inner;
    const angle = Math.PI / 2 + (i * Math.PI) / points;
    const x = Math.cos(angle) * radius;
    const y = Math.sin(angle) * radius;
    if (i === 0) {
      shape.moveTo(x, y);
    } else {
      shape.lineTo(x, y);
    }
  }
  shape.closePath();
  const geo = new THREE.ExtrudeGeometry(shape, { depth, bevelEnabled: true, bevelSegments: 2, bevelSize: depth * 0.4, bevelThickness: depth * 0.4, curveSegments: 4 });
  geo.center();
  return geo;
}

export function pbrColor(hex, opts = {}) {
  return new THREE.MeshPhysicalMaterial({
    color: new THREE.Color(hex),
    roughness: opts.roughness ?? 0.34,
    metalness: opts.metalness ?? 0,
    clearcoat: opts.clearcoat ?? 0.65,
    clearcoatRoughness: opts.clearcoatRoughness ?? 0.18,
    ...opts,
  });
}

export function disposeTree(root) {
  const geometries = new Set();
  const materials = new Set();
  const textures = new Set();
  root.traverse((node) => {
    if (node.geometry) geometries.add(node.geometry);
    if (node.material) {
      const list = Array.isArray(node.material) ? node.material : [node.material];
      for (const m of list) {
        materials.add(m);
        for (const key of ['map', 'emissiveMap', 'alphaMap', 'normalMap', 'roughnessMap', 'metalnessMap', 'envMap']) {
          if (m[key]) textures.add(m[key]);
        }
      }
    }
  });
  for (const g of geometries) g.dispose?.();
  for (const m of materials) m.dispose?.();
  for (const t of textures) t.dispose?.();
}
