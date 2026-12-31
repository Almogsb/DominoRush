import * as THREE from '../../src/DominoRush.Server/wwwroot/visual/vendor/three.module.min.js';
import {
  LANES,
  LANE_LABELS,
  MEANINGFUL,
  bannerFor,
  cheapestAffordableIndex,
  createSession,
  dailyCycle,
  incomingWreck,
  push,
  reconcile,
  totalFaucets,
  upgradeLandmark,
} from './core.js';

const CONFIG_URL = '../../config/g0/tumble-config.v1.json';
const query = new URLSearchParams(location.search);
const FAST = query.has('fast');
const MUTE = query.has('mute');
const DEFAULT_SEED = 20261224;

const appRoot = document.getElementById('app');
const canvas = document.getElementById('scene');
const worldChipRoot = document.getElementById('world-chips');
const modalRoot = document.getElementById('modal-root');
const promptRoot = document.getElementById('prompt-root');
const devPanel = document.getElementById('dev-panel');
const errorRoot = document.getElementById('error-root');
const bannerEl = document.getElementById('banner');
const pushBtn = document.getElementById('push-btn');
const devToggle = document.getElementById('dev-toggle');
const hud = {
  coins: document.getElementById('hud-coins'),
  pushes: document.getElementById('hud-pushes'),
  shields: document.getElementById('hud-shields'),
  relics: document.getElementById('hud-relics'),
};
const laneButtons = [...document.querySelectorAll('.lane')];
const sideButtons = [...document.querySelectorAll('.side-btn')];

const settings = { reducedMotion: false, highContrast: false, haptics: true, audio: !MUTE };
const watchReducedMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)');
if (watchReducedMotion && watchReducedMotion.matches) settings.reducedMotion = true;

let config;
let session;
let seed = DEFAULT_SEED;
let selectedLane = 'fortune';
let busy = false;
let modal = null;
let prompt = null;
let inviteShown = false;
let bannerTimer = null;
const ftue = { first_push: null, first_upgrade: null, first_raid: null, first_relic: null };
const ftueOrder = [];

const world = {
  renderer: null,
  scene: null,
  camera: null,
  clock: null,
  dominoes: [],
  landmarks: [],
  rivals: [],
  coins: [],
  card: null,
  rocco: null,
  roccoBase: new THREE.Vector3(-3.2, 0, -3.2),
  roccoHop: 0,
  shieldRing: null,
  materials: {},
  geometry: {},
  cameraHome: null,
  cameraFocus: null,
  lookHome: new THREE.Vector3(0, 0.5, 4),
  lookFocus: new THREE.Vector3(0, 0.6, 5),
  focusBlend: 0,
  focusTarget: 0,
  shake: 0,
  chain: null,
  cardLife: 0,
  cardDuration: 1.1,
  coinCursor: 0,
  worldChipEls: [],
  pop: null,
};

const audio = {
  ctx: null,
  master: null,
  noise: null,
  ensure() {
    if (!settings.audio || MUTE) return null;
    if (!this.ctx) {
      const AC = window.AudioContext || window.webkitAudioContext;
      if (!AC) return null;
      this.ctx = new AC();
      this.master = this.ctx.createGain();
      this.master.gain.value = 0.22;
      this.master.connect(this.ctx.destination);
      const buffer = this.ctx.createBuffer(1, this.ctx.sampleRate * 0.4, this.ctx.sampleRate);
      const data = buffer.getChannelData(0);
      let s = 0x1234567;
      for (let i = 0; i < data.length; i += 1) {
        s ^= s << 13; s ^= s >>> 17; s ^= s << 5;
        data[i] = ((s & 0xffff) / 32768) - 1;
      }
      this.noise = buffer;
    }
    if (this.ctx.state === 'suspended') this.ctx.resume().catch(() => {});
    return this.ctx;
  },
  tone(freq, duration, options = {}) {
    const ctx = this.ensure();
    if (!ctx) return;
    const now = ctx.currentTime;
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.type = options.type || 'sine';
    osc.frequency.setValueAtTime(freq, now);
    if (options.to) osc.frequency.exponentialRampToValueAtTime(Math.max(20, options.to), now + duration);
    const peak = options.gain ?? 0.25;
    gain.gain.setValueAtTime(0.0001, now);
    gain.gain.exponentialRampToValueAtTime(peak, now + 0.008);
    gain.gain.exponentialRampToValueAtTime(0.0001, now + duration);
    osc.connect(gain).connect(this.master);
    osc.start(now);
    osc.stop(now + duration + 0.02);
  },
  burst(duration, gainValue, filterFreq) {
    const ctx = this.ensure();
    if (!ctx || !this.noise) return;
    const now = ctx.currentTime;
    const src = ctx.createBufferSource();
    src.buffer = this.noise;
    const filter = ctx.createBiquadFilter();
    filter.type = 'bandpass';
    filter.frequency.value = filterFreq;
    const gain = ctx.createGain();
    gain.gain.setValueAtTime(gainValue, now);
    gain.gain.exponentialRampToValueAtTime(0.0001, now + duration);
    src.connect(filter).connect(gain).connect(this.master);
    src.start(now);
    src.stop(now + duration + 0.02);
  },
  clack(index, material) {
    const ladder = 1 + Math.min(index, 40) / 40 * 0.9;
    const base = material === 'stone' ? 170 : (material === 'candy' ? 760 : 420);
    this.burst(0.06, 0.22, base * ladder);
    this.tone(base * ladder, 0.07, { gain: 0.12, to: base * ladder * 0.7 });
  },
  coin() { this.tone(1320, 0.12, { gain: 0.16 }); this.tone(1760, 0.16, { gain: 0.13 }); },
  card() { this.burst(0.14, 0.2, 1100); this.tone(660, 0.18, { gain: 0.12, to: 990 }); },
  shield() { this.tone(520, 0.34, { gain: 0.18, to: 820 }); },
  raid() { this.burst(0.28, 0.22, 520); this.tone(220, 0.34, { gain: 0.16, to: 900 }); },
  wreck() { this.burst(0.22, 0.25, 130); this.tone(95, 0.28, { gain: 0.22, to: 48 }); },
  bonanza() { [523.25, 659.25, 783.99, 1046.5].forEach((freq, i) => setTimeout(() => this.tone(freq, 0.22, { gain: 0.2, type: 'triangle' }), i * 110)); },
  upgrade() { this.tone(392, 0.28, { gain: 0.18, to: 784, type: 'triangle' }); },
  error() { this.tone(180, 0.14, { gain: 0.14, type: 'square' }); },
};

function showError(message) {
  errorRoot.hidden = false;
  errorRoot.textContent = message;
}

function markFtue(key) {
  if (!(key in ftue) || ftue[key] !== null) return;
  ftue[key] = Math.round(performance.now());
  ftueOrder.push(key);
}

function ftueComplete() {
  return ftue.first_push !== null && ftue.first_upgrade !== null && ftue.first_raid !== null && ftue.first_relic !== null;
}

function showBanner(text, sticky = false) {
  bannerEl.textContent = text;
  bannerEl.classList.add('show');
  if (bannerTimer) clearTimeout(bannerTimer);
  if (!sticky) bannerTimer = setTimeout(() => bannerEl.classList.remove('show'), 6000);
}

function applySettings() {
  appRoot.classList.toggle('high-contrast', settings.highContrast);
}

function material(key, color, options = {}) {
  if (world.materials[key]) return world.materials[key];
  const mat = new THREE.MeshStandardMaterial({
    color,
    roughness: options.roughness ?? 0.72,
    metalness: options.metalness ?? 0.05,
    emissive: options.emissive ?? 0x000000,
    emissiveIntensity: options.emissiveIntensity ?? 0.6,
  });
  world.materials[key] = mat;
  return mat;
}

function mesh(geometry, mat, parent, position, scale, rotation) {
  const item = new THREE.Mesh(geometry, mat);
  if (position) item.position.set(position[0], position[1], position[2]);
  if (scale) item.scale.set(scale[0], scale[1], scale[2]);
  if (rotation) item.rotation.set(rotation[0], rotation[1], rotation[2]);
  item.castShadow = true;
  item.receiveShadow = true;
  parent.add(item);
  return item;
}

function createScene() {
  world.geometry.box = new THREE.BoxGeometry(1, 1, 1);
  world.geometry.sphere = new THREE.SphereGeometry(1, 20, 14);
  world.geometry.cylinder = new THREE.CylinderGeometry(1, 1, 1, 24);
  world.geometry.octa = new THREE.OctahedronGeometry(1, 0);
  world.geometry.plane = new THREE.PlaneGeometry(1, 1);

  const renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance' });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.02;
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFSoftShadowMap;
  world.renderer = renderer;

  const scene = new THREE.Scene();
  scene.background = new THREE.Color(0x8fc9ef);
  scene.fog = new THREE.Fog(0x9bd4f4, 38, 78);
  world.scene = scene;

  const camera = new THREE.PerspectiveCamera(50, 1, 0.1, 140);
  world.camera = camera;
  world.cameraHome = new THREE.Vector3(0, 20, -19);
  world.cameraFocus = new THREE.Vector3(0, 10.5, -9);
  camera.position.copy(world.cameraHome);
  camera.lookAt(world.lookHome);

  const hemi = new THREE.HemisphereLight(0xdff2ff, 0x6b7a55, 1.05);
  scene.add(hemi);
  const sun = new THREE.DirectionalLight(0xfff2d4, 2.4);
  sun.position.set(10, 22, -12);
  sun.target.position.set(0, 0, 4);
  sun.castShadow = true;
  sun.shadow.mapSize.set(1024, 1024);
  sun.shadow.camera.left = -18;
  sun.shadow.camera.right = 18;
  sun.shadow.camera.top = 22;
  sun.shadow.camera.bottom = -16;
  sun.shadow.camera.near = 1;
  sun.shadow.camera.far = 60;
  sun.shadow.bias = -0.0006;
  scene.add(sun);
  scene.add(sun.target);

  const waterMat = material('water', 0x4f9fce, { roughness: 0.3, metalness: 0.15 });
  const greenMat = material('grass', 0x6aad56, { roughness: 0.85 });
  const pathMat = material('path', 0xeedfbe, { roughness: 0.9 });
  const grid = new THREE.Group();
  scene.add(grid);
  mesh(world.geometry.box, waterMat, grid, [0, -0.62, 5], [30, 0.1, 40]);
  mesh(world.geometry.cylinder, greenMat, grid, [0, -0.3, 5], [9.5, 0.5, 13.5]);
  mesh(world.geometry.box, pathMat, grid, [0, 0.01, 4], [3.2, 0.05, 26]);

  buildDominoes(scene);
  buildLandmarks(scene);
  buildRocco(scene);
  buildRivals(scene);
  buildCoinsAndCard(scene);

  const resize = () => {
    const width = appRoot.clientWidth || window.innerWidth;
    const height = appRoot.clientHeight || window.innerHeight;
    renderer.setSize(width, height, false);
    camera.aspect = width / Math.max(1, height);
    camera.updateProjectionMatrix();
  };
  resize();
  if (window.ResizeObserver) new ResizeObserver(resize).observe(appRoot);
  window.addEventListener('resize', resize);
}

function buildDominoes(scene) {
  const wood = material('dominoWood', 0xd39c5b);
  const ivory = material('dominoIvory', 0xf6e7c5);
  const dark = material('dominoDark', 0x272229);
  const count = 48;
  for (let i = 0; i < count; i += 1) {
    const z = -3.5 + i * 0.48;
    const x = Math.sin(i * 0.25) * 1.25;
    const pivot = new THREE.Group();
    pivot.position.set(x, 0.02, z);
    let dir = new THREE.Vector3(0, 0, 1);
    if (i < count - 1) {
      const nextZ = -3.5 + (i + 1) * 0.48;
      const nextX = Math.sin((i + 1) * 0.25) * 1.25;
      dir = new THREE.Vector3(nextX - x, 0, nextZ - z).normalize();
    }
    const rest = new THREE.Quaternion().setFromUnitVectors(new THREE.Vector3(0, 0, 1), dir);
    const topple = rest.clone().multiply(new THREE.Quaternion().setFromEuler(new THREE.Euler(THREE.MathUtils.degToRad(82), 0, 0)));
    pivot.quaternion.copy(rest);
    scene.add(pivot);
    const body = mesh(world.geometry.box, i % 2 === 0 ? wood : ivory, pivot, [0, 0.42, 0], [0.38, 0.84, 0.14]);
    body.castShadow = true;
    mesh(world.geometry.box, dark, body, [0, 0.03, 0], [0.82, 0.06, 1.05]);
    world.dominoes.push({ pivot, rest, topple, index: i });
  }
}

function landmarkColors() {
  return {
    ruin: material('landmarkRuin', 0x5b534c, { roughness: 0.9 }),
    repaired: material('landmarkRepaired', 0xe7c98a, { roughness: 0.75 }),
    grand: material('landmarkGrand', 0xffc63d, { roughness: 0.35, metalness: 0.35, emissive: 0x6a4300, emissiveIntensity: 0.8 }),
  };
}

function buildLandmarks(scene) {
  const positions = [
    [-3.7, 0, 0.6], [3.7, 0, 0.6],
    [-4.4, 0, 4.8], [4.4, 0, 4.8],
    [-3.5, 0, 9.2], [3.5, 0, 9.2],
  ];
  const colors = landmarkColors();
  const baseMat = material('landmarkBase', 0x3a3330, { roughness: 0.9 });
  const stepCount = config.design.upgradeStepsPerLandmark;
  config.worlds[0].landmarks.forEach((landmark, i) => {
    const group = new THREE.Group();
    const pos = positions[Math.min(i, positions.length - 1)];
    group.position.set(pos[0], 0, pos[2]);
    scene.add(group);
    mesh(world.geometry.cylinder, baseMat, group, [0, 0.12, 0], [1.9, 0.24, 1.9]);
    const blocks = [];
    for (let s = 0; s < stepCount; s += 1) {
      const block = mesh(world.geometry.box, colors.ruin, group, [0, 0.5 + s * 0.5, 0], [1.1 - s * 0.12, 0.46, 0.9 - s * 0.09]);
      blocks.push(block);
    }
    let emblem;
    const emblemY = 0.7 + stepCount * 0.5;
    const shape = i % 6;
    if (shape === 0) emblem = mesh(world.geometry.cylinder, colors.ruin, group, [0, emblemY, 0], [0.5, 0.16, 0.5]);
    else if (shape === 1 || shape === 4) emblem = mesh(world.geometry.box, colors.ruin, group, [0, emblemY, 0], shape === 4 ? [0.52, 0.52, 0.52] : [0.5, 0.5, 0.12], [0, 0, 0.78]);
    else if (shape === 2) emblem = mesh(world.geometry.sphere, colors.ruin, group, [0, emblemY, 0], [0.55, 0.55, 0.55]);
    else if (shape === 3) emblem = mesh(world.geometry.octa, colors.ruin, group, [0, emblemY, 0], [0.55, 0.72, 0.55]);
    else emblem = mesh(world.geometry.box, colors.ruin, group, [0, emblemY, 0], [0.58, 0.58, 0.16], [0, 0, 0.78]);

    const anchor = new THREE.Vector3(pos[0], 2.75, pos[2]);
    const record = { index: i, id: landmark.id, name: landmark.name, group, blocks, emblem, anchor, colors, shownStep: -1, shownDamaged: false, baseScale: 1 };
    world.landmarks.push(record);
    applyLandmarkVisual(record, 0, false);

    const chip = document.createElement('div');
    chip.className = 'world-chip';
    const state = document.createElement('span');
    state.className = 'state';
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'cost-btn';
    button.addEventListener('click', () => requestUpgrade(i));
    chip.append(state, button);
    worldChipRoot.append(chip);
    world.worldChipEls.push({ chip, state, button });
  });
}

function applyLandmarkVisual(record, step, damaged) {
  if (record.shownStep === step && record.shownDamaged === damaged) return;
  record.shownStep = step;
  record.shownDamaged = damaged;
  const clamped = Math.max(0, Math.min(step, record.blocks.length));
  const activeCount = clamped <= 0 ? 1 : clamped;
  const mat = clamped <= 0 ? record.colors.ruin : (clamped >= record.blocks.length ? record.colors.grand : record.colors.repaired);
  record.blocks.forEach((block, i) => {
    const active = i < activeCount;
    block.visible = active;
    if (!active) return;
    block.material = mat;
    if (clamped <= 0) {
      block.position.set(0.18, 0.34, 0);
      block.rotation.set(0, 0, THREE.MathUtils.degToRad(72));
    } else {
      block.position.set(0, 0.5 + i * 0.5, 0);
      block.rotation.set(0, 0, 0);
    }
  });
  record.emblem.material = clamped >= record.blocks.length ? record.colors.grand : (clamped <= 0 ? record.colors.ruin : record.colors.repaired);
  record.emblem.visible = !damaged || clamped > 0;
  record.emblem.position.set(0, 0.7 + Math.max(1, activeCount) * 0.5, 0);
  if (damaged) record.emblem.rotation.set(0.35, 0, 0.6);
  else record.emblem.rotation.set(0, 0, clamped >= record.blocks.length ? 0.45 : 0.78);
  record.group.scale.setScalar(record.baseScale);
}

function buildRocco(scene) {
  const root = new THREE.Group();
  root.position.copy(world.roccoBase);
  scene.add(root);
  const fur = material('roccoFur', 0x8d929c, { roughness: 0.85 });
  const cream = material('roccoCream', 0xf0e8d8, { roughness: 0.85 });
  const dark = material('roccoDark', 0x23252b, { roughness: 0.8 });
  mesh(world.geometry.sphere, fur, root, [0, 0.85, 0], [0.45, 0.55, 0.38]);
  mesh(world.geometry.sphere, cream, root, [0, 0.8, 0.28], [0.28, 0.35, 0.2]);
  mesh(world.geometry.sphere, fur, root, [0, 1.72, 0.06], [0.4, 0.37, 0.37]);
  mesh(world.geometry.sphere, cream, root, [0, 1.58, 0.42], [0.19, 0.15, 0.16]);
  mesh(world.geometry.sphere, dark, root, [0, 1.62, 0.58], [0.05, 0.04, 0.04]);
  mesh(world.geometry.sphere, dark, root, [-0.2, 1.84, 0.34], [0.05, 0.05, 0.04]);
  mesh(world.geometry.sphere, dark, root, [0.2, 1.84, 0.34], [0.05, 0.05, 0.04]);
  mesh(world.geometry.sphere, fur, root, [-0.3, 2.12, 0.02], [0.12, 0.12, 0.08]);
  mesh(world.geometry.sphere, fur, root, [0.3, 2.12, 0.02], [0.12, 0.12, 0.08]);
  mesh(world.geometry.sphere, cream, root, [-0.3, 2.12, 0.1], [0.065, 0.065, 0.04]);
  mesh(world.geometry.sphere, cream, root, [0.3, 2.12, 0.1], [0.065, 0.065, 0.04]);
  for (let i = 0; i < 4; i += 1) {
    mesh(world.geometry.sphere, i % 2 === 0 ? fur : dark, root, [0, 0.7 - i * 0.02, -0.42 - i * 0.26], [0.16 - i * 0.02, 0.14 - i * 0.015, 0.17]);
  }
  mesh(world.geometry.sphere, dark, root, [-0.26, 0.12, 0.22], [0.14, 0.08, 0.2]);
  mesh(world.geometry.sphere, dark, root, [0.26, 0.12, 0.22], [0.14, 0.08, 0.2]);
  world.rocco = root;

  const shieldMat = material('shieldRing', 0x4bb8ff, { roughness: 0.25, metalness: 0.2, emissive: 0x0a4a7a, emissiveIntensity: 1.2 });
  const ring = mesh(new THREE.TorusGeometry(1.05, 0.07, 10, 36), shieldMat, root, [0, 0.1, 0], [1, 1, 1], [Math.PI / 2, 0, 0]);
  ring.visible = false;
  world.shieldRing = ring;
}

function buildRivals(scene) {
  const normalBase = material('rivalBase', 0x9a7c5a, { roughness: 0.85 });
  const highlightBase = material('rivalHighlight', 0xf0b44c, { roughness: 0.5, emissive: 0x6a3e00, emissiveIntensity: 0.6 });
  const stone = material('rivalStone', 0xa7a9ad, { roughness: 0.9 });
  const gold = material('gold', 0xffc83d, { roughness: 0.3, metalness: 0.5, emissive: 0x5b3900, emissiveIntensity: 0.4 });
  const shieldMat = material('rivalShield', 0x4bb8ff, { roughness: 0.25, metalness: 0.2, emissive: 0x0a4a7a, emissiveIntensity: 1.1 });
  Array.from({ length: config.rivals.rivalCount }, (_, i) => {
    const x = (i - ((config.rivals.rivalCount - 1) * 0.5)) * 2.35 + 0.35;
    const root = new THREE.Group();
    root.position.set(x, 0, -4.9);
    scene.add(root);
    const base = mesh(world.geometry.box, normalBase, root, [0, 0.12, 0], [2.1, 0.24, 1.5]);
    mesh(world.geometry.box, stone, root, [-0.55, 0.55, 0], [0.5, 0.7, 0.5]);
    mesh(world.geometry.box, stone, root, [0.05, 0.42, 0.05], [0.46, 0.44, 0.48]);
    mesh(world.geometry.box, stone, root, [0.58, 0.35, 0], [0.42, 0.3, 0.44]);
    const vault = mesh(world.geometry.cylinder, gold, root, [0, 0.4, 0.58], [0.3, 0.2, 0.3]);
    const shield = mesh(world.geometry.cylinder, shieldMat, root, [0, 1.35, 0], [0.75, 0.05, 0.75], [Math.PI / 2, 0, 0]);
    shield.visible = false;
    world.rivals.push({ index: i, root, base, normalBase, highlightBase, vault, shield, shownShield: -1 });
  });
}

function buildCoinsAndCard(scene) {
  const gold = material('gold', 0xffc83d, { roughness: 0.3, metalness: 0.5, emissive: 0x5b3900, emissiveIntensity: 0.4 });
  for (let i = 0; i < 16; i += 1) {
    const coin = mesh(world.geometry.cylinder, gold, scene, [0, -10, 0], [0.24, 0.08, 0.24], [Math.PI / 2, 0, 0]);
    coin.visible = false;
    world.coins.push({ mesh: coin, velocity: new THREE.Vector3(), life: 0 });
  }
  const card = mesh(world.geometry.box, gold, scene, [0, 2.2, 2.5], [0.9, 0.06, 1.3], [THREE.MathUtils.degToRad(70), 0, 0]);
  card.visible = false;
  world.card = card;
}

function refreshVisuals() {
  if (!session) return;
  session.landmarks.forEach((landmark, i) => {
    if (world.landmarks[i]) applyLandmarkVisual(world.landmarks[i], landmark.step, landmark.damaged);
  });
  if (world.shieldRing) world.shieldRing.visible = session.shields > 0;
}

function updateRivalVisuals() {
  if (!session) return;
  world.rivals.forEach((view, i) => {
    const rival = session.rivals[i];
    if (!rival) return;
    if (view.shownShield !== rival.shield) {
      view.shownShield = rival.shield;
      view.shield.visible = rival.shield > 0;
    }
    const height = Math.max(0.16, Math.min(1.4, 0.3 + rival.vault / 3200));
    view.vault.scale.set(0.34, height, 0.34);
    view.vault.position.set(0, 0.22 + height / 2, 0.58);
  });
}

function highlightRival(targetId) {
  world.rivals.forEach((view, i) => {
    const match = targetId === `sparring-${i + 1}`;
    view.base.material = match ? view.highlightBase : view.normalBase;
  });
}

function clearRivalHighlights() {
  world.rivals.forEach((view) => { view.base.material = view.normalBase; });
}

function resetDominoes() {
  world.dominoes.forEach((stone) => stone.pivot.quaternion.copy(stone.rest));
  world.chain = null;
}

function spawnCoins(count) {
  let spawned = 0;
  for (const coin of world.coins) {
    if (spawned >= count) break;
    if (coin.life > 0) continue;
    coin.mesh.visible = true;
    coin.mesh.position.set((Math.random() - 0.5) * 2.4, 1.4, 4 + (Math.random() - 0.5) * 4);
    coin.velocity.set((Math.random() - 0.5) * 3.2, 3.2 + Math.random() * 1.8, (Math.random() - 0.5) * 1.8);
    coin.life = 0.9;
    spawned += 1;
  }
}

function showCard() {
  if (!world.card) return;
  world.card.visible = true;
  world.cardLife = world.cardDuration;
  world.card.scale.set(0.2, 0.06, 0.3);
}

function updateCoins(dt) {
  for (const coin of world.coins) {
    if (coin.life <= 0) continue;
    coin.life -= dt;
    coin.velocity.y -= 9.5 * dt;
    coin.mesh.position.addScaledVector(coin.velocity, dt);
    coin.mesh.rotation.z += dt * 5.5;
    const life = Math.max(0.01, Math.min(1, coin.life / 0.35));
    coin.mesh.scale.setScalar(life);
    if (coin.life <= 0) coin.mesh.visible = false;
  }
}

function updateDominoesFromChain() {
  const chain = world.chain;
  if (!chain || !chain.active) return;
  const elapsed = ((performance.now() - chain.start) / 1000) * (chain.speed || 1);
  const count = Math.min(chain.stones, world.dominoes.length);
  const stagger = 1.7 / count;
  const stepTime = settings.reducedMotion ? 0.04 : 0.14;
  for (let i = 0; i < count; i += 1) {
    const local = Math.max(0, Math.min(1, (elapsed - i * stagger) / stepTime));
    if (local <= 0) continue;
    const stone = world.dominoes[i];
    stone.pivot.quaternion.slerpQuaternions(stone.rest, stone.topple, local);
    if (!chain.played[i]) {
      chain.played[i] = true;
      audio.clack(i, chain.material);
    }
  }
}

function startChain(stones, materialName) {
  world.chain = { active: true, start: performance.now(), speed: FAST ? 4 : 1, stones, material: materialName, played: new Array(Math.min(stones, world.dominoes.length)).fill(false) };
  world.roccoHop = 0.35;
}

function handleEvent(ev, result) {
  switch (ev.kind) {
    case 'lineup':
      world.focusTarget = 1;
      break;
    case 'chain':
      startChain(ev.stones, ev.material || 'wood');
      break;
    case 'outcome_banner':
      showBanner(bannerFor(result));
      break;
    case 'big_moment':
      if (!settings.reducedMotion) world.shake = 0.16;
      if (result.outcome === 'jackpot') audio.bonanza();
      else if (result.outcome === 'raid') audio.raid();
      else if (result.outcome === 'wreck') audio.wreck();
      else audio.coin();
      break;
    case 'coins_fly':
      audio.coin();
      spawnCoins(Math.max(1, Math.min(16, ev.amount)));
      break;
    case 'card_flip':
      audio.card();
      showCard();
      break;
    case 'shield_glow':
      audio.shield();
      break;
    case 'raid_prompt':
      audio.raid();
      highlightRival(result.rewards.raidTargetId);
      break;
    case 'wreck_prompt':
      audio.wreck();
      highlightRival(result.rewards.wreckTargetId);
      break;
    case 'settled':
      world.focusTarget = 0;
      break;
  }
}

function playResult(result) {
  return new Promise((resolve) => {
    resetDominoes();
    const events = result.timeline || [];
    const start = performance.now();
    const timeScale = FAST ? 4 : 1;
    let index = 0;
    const tick = () => {
      const elapsed = ((performance.now() - start) / 1000) * timeScale;
      while (index < events.length && elapsed >= events[index].t) {
        handleEvent(events[index], result);
        index += 1;
      }
      const finished = events.length === 0 || (index >= events.length && elapsed >= events[events.length - 1].t + 0.45);
      if (finished) {
        resolve();
        return;
      }
      requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
  });
}

function renderHud() {
  if (!session) return;
  hud.coins.textContent = String(session.coins);
  hud.pushes.textContent = `${session.pushes}/${config.pushes.capacity}`;
  hud.shields.textContent = `${session.shields}/${config.shields.cap}`;
  hud.relics.textContent = `${session.uniqueCards}/${config.album.sets * config.album.cardsPerSet}`;
  laneButtons.forEach((btn) => {
    const selected = btn.dataset.lane === selectedLane;
    btn.classList.toggle('selected', selected);
    btn.setAttribute('aria-checked', String(selected));
    btn.disabled = busy;
  });
  sideButtons.forEach((btn) => { btn.disabled = busy; });
  devToggle.disabled = false;
  pushBtn.disabled = busy || session.pushes <= 0;
  pushBtn.textContent = busy ? 'RESOLVING...' : (session.pushes > 0 ? 'PUSH' : 'NO PUSHES');
}

function updateWorldChips() {
  if (!session || !world.camera) return;
  const width = appRoot.clientWidth || window.innerWidth;
  const height = appRoot.clientHeight || window.innerHeight;
  const damagedIndex = session.landmarks.findIndex((landmark) => landmark.damaged);
  const cheapestIndex = damagedIndex >= 0 ? damagedIndex : cheapestAffordableIndex(session);
  world.landmarks.forEach((view, i) => {
    const els = world.worldChipEls[i];
    const landmark = session.landmarks[i];
    if (!els || !landmark) return;
    const projected = view.anchor.clone().project(world.camera);
    const visible = projected.z > -1 && projected.z < 1 && Math.abs(projected.x) < 1.25 && Math.abs(projected.y) < 1.25;
    els.chip.style.display = visible ? 'flex' : 'none';
    if (!visible) return;
    const x = (projected.x * 0.5 + 0.5) * width;
    const y = (-projected.y * 0.5 + 0.5) * height;
    els.chip.style.transform = `translate(${Math.round(x)}px, ${Math.round(y)}px) translate(-50%, -50%)`;
    const complete = landmark.step >= landmark.steps.length;
    const nextCost = complete ? null : landmark.steps[landmark.step];
    const actionable = i === cheapestIndex && !busy && (landmark.damaged || (!complete && nextCost <= session.coins));
    els.chip.classList.toggle('resting', !actionable);
    els.chip.classList.toggle('locked', !actionable);
    els.button.disabled = !actionable;
    if (actionable) {
      els.state.textContent = landmark.damaged
        ? `Damaged · repair ${config.incoming.repairCoins}`
        : (landmark.step <= 0 ? 'Ruin' : (complete ? 'Grand' : `Repaired ${landmark.step}/${landmark.steps.length}`));
      els.button.textContent = landmark.damaged
        ? `Repair ${config.incoming.repairCoins}c`
        : (complete ? 'Complete' : `${landmark.name} ${nextCost}c`);
    } else {
      const compact = landmark.damaged
        ? 'Damaged'
        : (complete ? 'Grand' : (landmark.step <= 0 ? `Ruin ${nextCost}c` : `${landmark.step}/${landmark.steps.length} ${nextCost}c`));
      els.state.textContent = `${landmark.name} · ${compact}`;
      els.button.textContent = '—';
    }
  });
}

function selectLane(lane) {
  if (busy || !LANES.includes(lane)) return;
  selectedLane = lane;
  renderHud();
}

async function requestPush() {
  if (busy || !session) return;
  if (session.pushes <= 0) {
    showBanner('No pushes left. Use DEV reset or Daily cycle.');
    audio.error();
    return;
  }
  const result = push(session, selectedLane);
  if (!result.ok) {
    showBanner(result.error || 'Push refused');
    audio.error();
    return;
  }
  closeModal();
  clearPrompt();
  closeInviteBanner();
  busy = true;
  markFtue('first_push');
  if (result.outcome === 'raid') markFtue('first_raid');
  if (result.outcome === 'relic') markFtue('first_relic');
  renderHud();
  refreshVisuals();
  updateRivalVisuals();
  await playResult(result);
  busy = false;
  refreshVisuals();
  updateRivalVisuals();
  renderHud();
  if (result.outcome === 'raid' || result.outcome === 'wreck') showPrompt(result);
  if (ftueComplete() && !inviteShown) {
    inviteShown = true;
    showBanner('First session complete! Friends, guilds and notifications arrive after this value moment.', true);
  }
  refreshDevIfOpen();
}

async function requestUpgrade(index) {
  if (busy || !session) return;
  const landmark = session.landmarks[index];
  if (!landmark) return;
  const result = upgradeLandmark(session, index);
  if (!result.ok) {
    showBanner(result.error === 'NotEnoughCurrency' ? `Not enough coins for ${landmark.name}` : `Cannot build ${landmark.name}`);
    audio.error();
    return;
  }
  markFtue('first_upgrade');
  refreshVisuals();
  updateRivalVisuals();
  renderHud();
  world.pop = { index, start: performance.now(), duration: 280 };
  if (result.repaired) {
    audio.upgrade();
    showBanner(`Repaired ${landmark.name}! Rebuild reward +${config.incoming.rebuildRewardCoins}`);
  } else if (result.worldCompleted) {
    audio.bonanza();
    if (!settings.reducedMotion) world.shake = 0.14;
    showBanner(`${config.worlds[0].name} complete! Next world opens in G1.`);
  } else if (result.landmarkCompleted) {
    audio.bonanza();
    showBanner(`${landmark.name} is now GRAND!`);
  } else {
    audio.upgrade();
    showBanner(`${landmark.name} upgraded: step ${result.newStep}/${config.design.upgradeStepsPerLandmark}`);
  }
  if (ftueComplete() && !inviteShown) {
    inviteShown = true;
    showBanner('First session complete! Friends, guilds and notifications arrive after this value moment.', true);
  }
  refreshDevIfOpen();
}

function requestIncomingWreck() {
  if (busy || !session) return;
  const result = incomingWreck(session);
  refreshVisuals();
  updateRivalVisuals();
  renderHud();
  if (result.blocked) {
    audio.shield();
    showBanner('Shield blocked a Sparring wreck!');
  } else if (result.ok && result.landmarkIndex >= 0) {
    audio.wreck();
    showBanner(`A Sparring wreck damaged ${session.landmarks[result.landmarkIndex].name}. Tap it to repair.`);
  }
  refreshDevIfOpen();
}

function requestDailyCycle() {
  if (busy || !session) return;
  dailyCycle(session);
  refreshVisuals();
  updateRivalVisuals();
  renderHud();
  showBanner(`Daily cycle applied: +${config.daily.questsEventsCoins + config.daily.giftsCoins + config.daily.adsCoins} coins, Sparring vaults accrued, pushes refilled.`);
  refreshDevIfOpen();
}

function requestReset() {
  if (busy) return;
  closeModal();
  clearPrompt();
  closeInviteBanner();
  closeDev();
  session = createSession(config, seed);
  ftueOrder.length = 0;
  Object.keys(ftue).forEach((key) => { ftue[key] = null; });
  inviteShown = false;
  bannerEl.classList.remove('show');
  resetDominoes();
  refreshVisuals();
  updateRivalVisuals();
  renderHud();
  showBanner('Fresh session ready: Rocco is waiting for the first Push.');
}

function showPrompt(result) {
  prompt = { kind: result.outcome, result };
  const card = document.createElement('div');
  card.className = 'prompt-card';
  const title = document.createElement('h2');
  title.textContent = result.outcome === 'raid' ? 'RAID AVAILABLE' : 'WRECK AVAILABLE';
  const body = document.createElement('p');
  if (result.outcome === 'raid') {
    body.innerHTML = `<strong>Sparring Rival:</strong> ${result.rewards.raidTargetId}<span class="tag">SPARRING</span><br>Vault steal: <strong>${result.rewards.raidStolen} coins</strong> (cap ${config.rivals.stealCapCoins}). A capped share of the rival vault, never their wallet. Revenge invite sent.`;
  } else {
    body.innerHTML = `<strong>Sparring Rival:</strong> ${result.rewards.wreckTargetId}<span class="tag">SPARRING</span><br>${result.rewards.wreckShieldBroken ? 'Target shield broken.' : 'Target landmark damaged (temporary).'} No permanent loss and no paid item removed; the owner repairs at a discount.`;
  }
  const row = document.createElement('div');
  row.className = 'row';
  const primary = document.createElement('button');
  primary.type = 'button';
  primary.className = 'primary';
  primary.textContent = result.outcome === 'raid' ? 'RAID NOW' : 'WRECK NOW';
  primary.addEventListener('click', () => confirmPrompt());
  const later = document.createElement('button');
  later.type = 'button';
  later.textContent = 'LATER';
  later.addEventListener('click', () => clearPrompt());
  row.append(primary, later);
  card.append(title, body, row);
  promptRoot.replaceChildren(card);
  promptRoot.hidden = false;
}

function confirmPrompt() {
  if (!prompt) return;
  const { kind, result } = prompt;
  if (kind === 'raid') {
    audio.coin();
    showBanner(`Raid committed against ${result.rewards.raidTargetId} (Sparring): +${result.rewards.raidStolen} coins`);
  } else {
    audio.wreck();
    showBanner(result.rewards.wreckShieldBroken ? 'Wreck committed: Sparring shield broken' : 'Wreck committed: Sparring landmark damaged');
  }
  clearPrompt();
}

function clearPrompt() {
  prompt = null;
  promptRoot.hidden = true;
  promptRoot.replaceChildren();
  clearRivalHighlights();
}

function closeInviteBanner() {
  if (bannerTimer) clearTimeout(bannerTimer);
  bannerEl.classList.remove('show');
}

function modalHtml(panel) {
  if (panel === 'raid') {
    const rows = session.rivals.map((rival) => `<div class="rival-row"><div><strong>${escapeHtml(rival.name)}</strong><span class="tag">SPARRING</span></div><div>Vault ${rival.vault}c · Shield ${rival.shield > 0 ? 'yes' : 'no'} · Damaged ${rival.damagedLandmarks}</div></div>`).join('');
    return `<div class="modal-card" role="document"><h2>SPARRING RIVALS</h2><p>Raid and Wreck outcomes from Tumble target the richest labeled Sparring rival. Vault steal: ${(config.rivals.stealShareBp / 100).toFixed(1)}% capped at ${config.rivals.stealCapCoins} coins. Never a wallet.</p>${rows}<button type="button" class="close-btn" data-close>CLOSE</button></div>`;
  }
  if (panel === 'album') {
    const cards = Array.from({ length: config.album.cardsPerSet }, (_, c) => `<div class="album-card ${session.cards[c] ? 'owned' : ''}">${session.cards[c] ? `Relic ${c + 1}` : `Empty ${c + 1}`}</div>`).join('');
    return `<div class="modal-card" role="document"><h2>RELIC ALBUM</h2><p>Set 1 of ${config.album.sets} (${escapeHtml(config.worlds[0].name)}): 9 cards. Duplicate dust: ${config.album.duplicateDust}; craft a missing card for ${config.album.craftCostDust}.</p><p>Unique cards: <strong>${session.uniqueCards} / ${session.cards.length}</strong> · Duplicates: <strong>${session.duplicates}</strong> · Crafted: <strong>${session.crafted}</strong> · Dust: <strong>${session.dust}</strong></p><div class="album-grid">${cards}</div><button type="button" class="close-btn" data-close>CLOSE</button></div>`;
  }
  if (panel === 'events') {
    return `<div class="modal-card" role="document"><h2>EVENTS</h2><p>Event templates arrive in G1/G2: Tumble Rush · Vault Raid · Relic Hunt · Guild Parade.</p><p>Server-driven calendar, 48h safety window, kill switch.</p><button type="button" class="close-btn" data-close>CLOSE</button></div>`;
  }
  return `<div class="modal-card" role="document"><h2>SETTINGS</h2>
    <div class="setting-row"><span>Reduced motion (removes shake; ordered timeline preserved)</span><button type="button" data-setting="reducedMotion" class="${settings.reducedMotion ? 'on' : ''}">${settings.reducedMotion ? 'ON' : 'OFF'}</button></div>
    <div class="setting-row"><span>High contrast HUD</span><button type="button" data-setting="highContrast" class="${settings.highContrast ? 'on' : ''}">${settings.highContrast ? 'ON' : 'OFF'}</button></div>
    <div class="setting-row"><span>Haptics (short, optional; hook at G1)</span><button type="button" data-setting="haptics" class="${settings.haptics ? 'on' : ''}">${settings.haptics ? 'ON' : 'OFF'}</button></div>
    <div class="setting-row"><span>Audio</span><button type="button" data-setting="audio" class="${settings.audio ? 'on' : ''}">${settings.audio ? 'ON' : 'OFF'}</button></div>
    <button type="button" class="close-btn" data-close>CLOSE</button></div>`;
}

function escapeHtml(value) {
  return String(value).replace(/[&<>"']/g, (ch) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[ch]));
}

function openPanel(panel) {
  if (busy) return;
  modal = panel;
  promptRoot.hidden = true;
  modalRoot.innerHTML = modalHtml(panel);
  modalRoot.hidden = false;
  sideButtons.forEach((btn) => btn.setAttribute('aria-expanded', String(btn.dataset.panel === panel)));
  modalRoot.querySelector('[data-close]')?.addEventListener('click', () => closeModal());
  modalRoot.querySelectorAll('[data-setting]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const key = btn.dataset.setting;
      settings[key] = !settings[key];
      applySettings();
      if (key === 'audio') showBanner(settings.audio ? 'Audio on' : 'Audio muted');
      openPanel('settings');
    });
  });
}

function closeModal() {
  if (!modal) return;
  modal = null;
  modalRoot.hidden = true;
  modalRoot.replaceChildren();
  sideButtons.forEach((btn) => btn.setAttribute('aria-expanded', 'false'));
  if (prompt && !busy) promptRoot.hidden = false;
}

function renderDev() {
  if (!session) return;
  const last = session.lastResult;
  const ftueText = ['first_push', 'first_upgrade', 'first_raid', 'first_relic'].map((key) => ftue[key] === null ? `${key}=pending` : `${key}=${(ftue[key] / 1000).toFixed(2)}s`).join(' ');
  let text = `seed ${seed}  revision ${session.revision}  pushes ${session.pushes}/${config.pushes.capacity}\n`;
  text += `outcome ${last ? last.outcome : 'none'}  lane ${selectedLane}  shields ${session.shields}/${config.shields.cap}\n`;
  text += `FTUE: ${ftueText}\n`;
  text += `coins ${session.coins}  faucets T${session.faucets.tumble} R${session.faucets.raid} Q${session.faucets.questsEvents} G${session.faucets.giftsAds}  sinks ${session.sinks}  delta ${reconcile(session)}\n`;
  text += `upgrades ${session.upgrades}  raids ${session.raids}  wrecks ${session.wreckDamages}/${session.wreckShieldBreaks}  cards ${session.uniqueCards}/${session.cards.length}  dust ${session.dust}\n\n`;
  if (last && last.timeline) {
    text += `last ${last.outcome} (${last.lane}) coins +${last.rewards.coins} cards +${last.rewards.relicCards} shield +${last.rewards.shieldDelta}\n`;
    text += last.timeline.map((ev) => `  t=${ev.t.toFixed(2)} ${ev.kind}${ev.outcome ? ` ${ev.outcome}` : ''}${ev.amount ? ` amount=${ev.amount}` : ''}${ev.stones ? ` stones=${ev.stones}` : ''}`).join('\n');
  } else {
    text += 'no push yet; tap PUSH to commit a scripted FTUE outcome';
  }
  devPanel.innerHTML = `<div class="dev-card"><h2>DEV OVERLAY — ${escapeHtml(config.configVersion)}</h2><pre>${escapeHtml(text)}</pre><div class="dev-actions"><button type="button" data-dev="wreck">INCOMING WRECK</button><button type="button" data-dev="daily">DAILY CYCLE</button><button type="button" data-dev="reset">RESET SESSION</button><button type="button" data-dev="motion">REDUCED MOTION: ${settings.reducedMotion ? 'ON' : 'OFF'}</button><button type="button" data-dev="close" style="grid-column:1 / -1">CLOSE DEV</button></div></div>`;
  devPanel.querySelector('[data-dev="wreck"]')?.addEventListener('click', requestIncomingWreck);
  devPanel.querySelector('[data-dev="daily"]')?.addEventListener('click', requestDailyCycle);
  devPanel.querySelector('[data-dev="reset"]')?.addEventListener('click', requestReset);
  devPanel.querySelector('[data-dev="motion"]')?.addEventListener('click', () => { settings.reducedMotion = !settings.reducedMotion; refreshDevIfOpen(); });
  devPanel.querySelector('[data-dev="close"]')?.addEventListener('click', closeDev);
}

function openDev() {
  if (busy) return;
  devPanel.hidden = false;
  renderDev();
}

function closeDev() {
  devPanel.hidden = true;
  devPanel.replaceChildren();
}

function refreshDevIfOpen() {
  if (!devPanel.hidden) renderDev();
}

function bindUi() {
  laneButtons.forEach((btn) => btn.addEventListener('click', () => selectLane(btn.dataset.lane)));
  pushBtn.addEventListener('click', requestPush);
  sideButtons.forEach((btn) => btn.addEventListener('click', () => {
    if (modal === btn.dataset.panel) closeModal();
    else openPanel(btn.dataset.panel);
  }));
  devToggle.addEventListener('click', () => {
    if (devPanel.hidden) openDev(); else closeDev();
  });
  modalRoot.addEventListener('click', (event) => { if (event.target === modalRoot) closeModal(); });
  promptRoot.addEventListener('click', (event) => { if (event.target === promptRoot) clearPrompt(); });
  window.addEventListener('keydown', (event) => {
    if (event.key === 'Escape') {
      if (!devPanel.hidden) closeDev();
      else if (modal) closeModal();
      else if (prompt) clearPrompt();
    }
    if ((event.key === 'ArrowLeft' || event.key === 'ArrowRight') && !busy && !modal && devPanel.hidden) {
      const idx = LANES.indexOf(selectedLane);
      const next = (idx + (event.key === 'ArrowRight' ? 1 : LANES.length - 1)) % LANES.length;
      selectLane(LANES[next]);
    }
  });
}

function animateFrame() {
  const delta = Math.min(0.05, world.clock.getDelta());
  const now = performance.now();
  if (world.camera) {
    const speed = settings.reducedMotion ? 12 : 5.5;
    world.focusBlend += Math.max(-speed * delta, Math.min(speed * delta, world.focusTarget - world.focusBlend));
    const eased = world.focusBlend * world.focusBlend * (3 - 2 * world.focusBlend);
    const pos = world.cameraHome.clone().lerp(world.cameraFocus, eased);
    if (world.shake > 0.001 && !settings.reducedMotion) {
      pos.x += Math.sin(now * 0.043) * world.shake;
      pos.y += Math.sin(now * 0.031) * world.shake * 0.6;
      world.shake *= Math.exp(-delta * 12);
    } else {
      world.shake = 0;
    }
    world.camera.position.lerp(pos, 1 - Math.exp(-delta * 16));
    const look = world.lookHome.clone().lerp(world.lookFocus, eased);
    world.camera.lookAt(look);
  }
  updateDominoesFromChain();

  if (world.rocco) {
    let y = world.roccoBase.y;
    if (world.roccoHop > 0) {
      world.roccoHop = Math.max(0, world.roccoHop - delta);
      const k = world.roccoHop / 0.35;
      y += Math.sin(k * Math.PI) * 0.35;
      world.rocco.rotation.y = Math.sin(k * Math.PI) * -0.2;
    } else {
      y += settings.reducedMotion ? 0 : Math.sin(now * 0.0016) * 0.03;
      world.rocco.rotation.y *= Math.exp(-delta * 8);
    }
    world.rocco.position.set(world.roccoBase.x, y, world.roccoBase.z);
  }

  if (world.card && world.cardLife > 0) {
    world.cardLife -= delta;
    const progress = 1 - Math.max(0, world.cardLife / world.cardDuration);
    const scale = Math.max(0.05, Math.min(1, progress * 3)) * (1 - Math.max(0, (progress - 0.7) / 0.3) * 0.08);
    world.card.scale.set(0.9 * scale, 0.06, 1.3 * scale);
    world.card.rotation.set(THREE.MathUtils.degToRad(70), progress * Math.PI * 2, 0);
    world.card.position.y = 2.2 + Math.sin(progress * Math.PI) * 0.35;
    if (world.cardLife <= 0) world.card.visible = false;
  }

  if (world.pop) {
    const k = Math.min(1, (now - world.pop.start) / world.pop.duration);
    const record = world.landmarks[world.pop.index];
    if (record) record.group.scale.setScalar(1 + Math.sin(k * Math.PI) * 0.12);
    if (k >= 1) {
      if (record) record.group.scale.setScalar(record.baseScale);
      world.pop = null;
    }
  }

  world.landmarks.forEach((record) => {
    if (record.emblem.visible && record.shownStep >= record.blocks.length) record.emblem.rotation.y += delta * 1.8;
  });
  updateCoins(delta);
  updateRivalVisuals();
  updateWorldChips();
  world.renderer.render(world.scene, world.camera);
}

function snapshot() {
  if (!session) return { ready: false, error: errorRoot.hidden ? null : errorRoot.textContent };
  return {
    ready: window.greyboxDebug.ready === true,
    configVersion: config.configVersion,
    seed,
    busy,
    selectedLane,
    coins: session.coins,
    pushes: session.pushes,
    shields: session.shields,
    uniqueCards: session.uniqueCards,
    totalCards: session.cards.length,
    dust: session.dust,
    revision: session.revision,
    totalPushes: session.resolver.totalPushes,
    landmarks: session.landmarks.map((landmark) => ({
      id: landmark.id,
      name: landmark.name,
      step: landmark.step,
      damaged: landmark.damaged,
      nextCost: landmark.step >= landmark.steps.length ? null : landmark.steps[landmark.step],
    })),
    rivals: session.rivals.map((rival) => ({ id: rival.id, name: rival.name, vault: rival.vault, shield: rival.shield, damagedLandmarks: rival.damagedLandmarks, sparring: rival.sparring })),
    ftue: { ...ftue },
    ftueComplete: ftueComplete(),
    inviteShown,
    lastOutcome: session.lastResult ? session.lastResult.outcome : null,
    lastTimeline: session.lastResult ? session.lastResult.timeline : [],
    faucets: { ...session.faucets },
    sinks: session.sinks,
    reconcile: reconcile(session),
    totalFaucets: totalFaucets(session),
    upgrades: session.upgrades,
    raids: session.raids,
    maxShieldsHeld: session.maxShields,
    maxRaidSteal: session.maxRaidSteal,
    modal,
    prompt: prompt ? { kind: prompt.kind, outcome: prompt.result.outcome, rewards: prompt.result.rewards } : null,
    settings: { ...settings },
    render: world.renderer ? { calls: world.renderer.info.render.calls, triangles: world.renderer.info.render.triangles } : null,
    viewport: { width: appRoot.clientWidth, height: appRoot.clientHeight },
  };
}

async function init() {
  try {
    const seedParam = Number.parseInt(query.get('seed') || '', 10);
    if (Number.isFinite(seedParam)) seed = seedParam >>> 0;
    const response = await fetch(CONFIG_URL, { cache: 'no-store' });
    if (!response.ok) throw new Error(`config ${CONFIG_URL} returned ${response.status}`);
    config = await response.json();
    if (!config || config.schemaVersion !== 1 || !Array.isArray(config.lanes) || config.lanes.length !== 3) throw new Error('invalid Tumble config');
    session = createSession(config, seed);
    document.getElementById('hint').textContent = `One Push, no wager. Lane biases the server table. Tap a landmark chip to build. Config ${config.configVersion}`;
    createScene();
    bindUi();
    applySettings();
    refreshVisuals();
    updateRivalVisuals();
    renderHud();
    world.clock = new THREE.Clock();
    world.renderer.setAnimationLoop(animateFrame);
    window.addEventListener('error', (event) => showError(`Runtime error: ${event.message}`));
    window.greyboxDebug = {
      ready: false,
      snapshot,
      requestPush,
      requestUpgrade,
      requestReset,
      requestDailyCycle,
      requestIncomingWreck,
      selectLane,
    };
    window.greyboxDebug.ready = true;
  } catch (error) {
    showError(`Greybox could not start: ${error.message}`);
    console.error(error);
    window.greyboxDebug = { ready: false, error: String(error.message), snapshot: () => ({ ready: false, error: String(error.message) }) };
  }
}

init();
