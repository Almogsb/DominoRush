// The owner's tower as a bright 3D toy diorama (Three.js / WebGL2, vendored locally).
// It shares the main line palette: cyan sky, toy-green island, gold/cream stone and glossy vinyl materials.
// Every visual layer is driven by the committed TowerView; the Canvas 2D scene remains the no-WebGL fallback.

import * as THREE from '../../visual/vendor/three.module.min.js';
import {
  PALETTE, clamp, lerp, easeOutBack, easeOutCubic,
  supportsWebGL2, createRenderer, createSkyEnvironment, createCanvasTexture, createGlowTexture,
  createBlobShadowTexture, roundedBoxGeometry, shieldGeometry, disposeTree,
} from './gfx3d.js';
import { createTowerScene2D } from './tower-scene-2d.js';

const ZONE_ORDER = ['Base', 'Gallery', 'Pillar', 'Crown', 'Summit'];
const TIER_BASE_H = { Base: 0.94, Gallery: 0.8, Pillar: 0.86, Crown: 0.78, Summit: 0.9 };
const TIER_BASE_W = { Base: 2.3, Gallery: 1.96, Pillar: 1.72, Crown: 1.52, Summit: 1.3 };

function makePlazaTexture() {
  return createCanvasTexture(512, 512, (ctx, w, h) => {
    const cx = w / 2;
    const cy = h / 2;
    ctx.clearRect(0, 0, w, h);
    const ring = ctx.createRadialGradient(cx, cy, 10, cx, cy, w / 2);
    ring.addColorStop(0, '#fff8e7');
    ring.addColorStop(0.55, '#ffecb8');
    ring.addColorStop(0.82, '#ffd45c');
    ring.addColorStop(0.97, '#f4a51c');
    ring.addColorStop(1, '#c66a13');
    ctx.fillStyle = ring;
    ctx.beginPath();
    ctx.arc(cx, cy, w / 2, 0, Math.PI * 2);
    ctx.fill();
    ctx.strokeStyle = 'rgba(185,101,8,0.55)';
    ctx.lineWidth = 10;
    for (const r of [0.42, 0.7, 0.92]) {
      ctx.beginPath();
      ctx.arc(cx, cy, w * 0.5 * r, 0, Math.PI * 2);
      ctx.stroke();
    }
    for (let i = 0; i < 16; i++) {
      const a = (i / 16) * Math.PI * 2;
      ctx.save();
      ctx.translate(cx + Math.cos(a) * w * 0.36, cy + Math.sin(a) * w * 0.36);
      ctx.rotate(a);
      ctx.fillStyle = i % 2 === 0 ? '#fff8e7' : '#ffe08a';
      ctx.strokeStyle = '#c66a13';
      ctx.lineWidth = 5;
      const tw = w * 0.105;
      const th = w * 0.082;
      ctx.beginPath();
      ctx.roundRect(-tw / 2, -th / 2, tw, th, 12);
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = '#6b3c10';
      for (let p = 0; p < (i % 4) + 1; p++) {
        ctx.beginPath();
        ctx.arc(-tw * 0.22, -th * 0.22 + p * (th * 0.2), th * 0.075, 0, Math.PI * 2);
        ctx.fill();
      }
      for (let p = 0; p < ((i + 2) % 4) + 1; p++) {
        ctx.beginPath();
        ctx.arc(tw * 0.22, -th * 0.22 + p * (th * 0.2), th * 0.075, 0, Math.PI * 2);
        ctx.fill();
      }
      ctx.restore();
    }
  });
}

function createMaterials() {
  const std = (color, opts = {}) => new THREE.MeshStandardMaterial({ color: new THREE.Color(color), roughness: 0.5, metalness: 0, envMapIntensity: 0.55, ...opts });
  const phys = (color, opts = {}) => new THREE.MeshPhysicalMaterial({
    color: new THREE.Color(color), roughness: 0.3, metalness: 0, clearcoat: 0.75, clearcoatRoughness: 0.16, envMapIntensity: 0.55, ...opts,
  });
  return {
    stoneLight: phys(PALETTE.stoneLight, { roughness: 0.44, clearcoat: 0.45 }),
    stoneWarm: phys(PALETTE.stoneMid, { roughness: 0.46, clearcoat: 0.42 }),
    stoneShade: phys(PALETTE.stoneShade, { roughness: 0.52, clearcoat: 0.35 }),
    gold: std(PALETTE.gold, { roughness: 0.22, metalness: 0.72, envMapIntensity: 1.25 }),
    goldWarm: std(PALETTE.goldMid, { roughness: 0.28, metalness: 0.6 }),
    goldPale: phys(PALETTE.goldLight, { roughness: 0.3, clearcoat: 0.7 }),
    roofBlue: phys(PALETTE.blue, { roughness: 0.25, clearcoat: 0.95 }),
    roofDeep: phys(PALETTE.blueDark, { roughness: 0.3, clearcoat: 0.8 }),
    roofPink: phys(PALETTE.red, { roughness: 0.28, clearcoat: 0.95 }),
    roofRed: phys(PALETTE.redDark, { roughness: 0.32, clearcoat: 0.85 }),
    roofMint: phys(PALETTE.mintDark, { roughness: 0.3, clearcoat: 0.85 }),
    wood: phys(PALETTE.wood, { roughness: 0.52, clearcoat: 0.35 }),
    woodDark: phys(PALETTE.woodDark, { roughness: 0.6, clearcoat: 0.25 }),
    grass: phys(PALETTE.grassMid, { roughness: 0.65, clearcoat: 0.25 }),
    grassLight: phys(PALETTE.grassLight, { roughness: 0.62, clearcoat: 0.25 }),
    grassDark: phys(PALETTE.grassDark, { roughness: 0.7, clearcoat: 0.2 }),
    rock: phys('#c98d5b', { roughness: 0.78, clearcoat: 0.12 }),
    rockDark: phys('#9a633c', { roughness: 0.82, clearcoat: 0.1 }),
    cloud: new THREE.MeshStandardMaterial({ color: new THREE.Color('#ffffff'), roughness: 1, metalness: 0, emissive: new THREE.Color('#dff6ff'), emissiveIntensity: 0.22 }),
    windowGlow: new THREE.MeshStandardMaterial({ color: new THREE.Color('#fff2a0'), emissive: new THREE.Color('#ffd45c'), emissiveIntensity: 1.55, roughness: 0.3 }),
    windowCool: phys('#7fd8ff', { roughness: 0.12, clearcoat: 1, metalness: 0.05 }),
    bannerRed: phys(PALETTE.red, { roughness: 0.55, clearcoat: 0.2, side: THREE.DoubleSide }),
    bannerPink: phys(PALETTE.pink, { roughness: 0.55, clearcoat: 0.2, side: THREE.DoubleSide }),
    bannerBlue: phys(PALETTE.blue, { roughness: 0.5, clearcoat: 0.25, side: THREE.DoubleSide }),
    mint: phys(PALETTE.mint, { roughness: 0.25, clearcoat: 0.9, emissive: new THREE.Color('#3fd99b'), emissiveIntensity: 0.22 }),
    shieldEmpty: phys('#5b6b86', { roughness: 0.5, clearcoat: 0.35, transparent: true, opacity: 0.55 }),
    crystal: phys(PALETTE.blueLight, { roughness: 0.08, clearcoat: 1, metalness: 0.1, emissive: new THREE.Color('#35c8ff'), emissiveIntensity: 0.55 }),
    crystalPink: phys(PALETTE.pinkLight, { roughness: 0.08, clearcoat: 1, metalness: 0.1, emissive: new THREE.Color('#ff6fae'), emissiveIntensity: 0.5 }),
    glass: new THREE.MeshPhysicalMaterial({ color: new THREE.Color('#d9f9ff'), roughness: 0.05, metalness: 0, clearcoat: 1, transparent: true, opacity: 0.3, depthWrite: false }),
    coin: std('#ffd23f', { roughness: 0.22, metalness: 0.75, envMapIntensity: 1.3 }),
    leaf: phys('#3ecf55', { roughness: 0.55, clearcoat: 0.2 }),
    leafLight: phys('#8be76a', { roughness: 0.55, clearcoat: 0.2 }),
    flower: phys('#ff8fb8', { roughness: 0.4, clearcoat: 0.5 }),
    flowerYellow: phys('#ffe36e', { roughness: 0.4, clearcoat: 0.5 }),
  };
}

function addMesh(parent, geometry, material, x = 0, y = 0, z = 0, opts = {}) {
  const mesh = new THREE.Mesh(geometry, material);
  mesh.position.set(x, y, z);
  if (opts.rotation) mesh.rotation.set(opts.rotation[0], opts.rotation[1], opts.rotation[2]);
  if (opts.scale) {
    if (Array.isArray(opts.scale)) mesh.scale.set(opts.scale[0], opts.scale[1], opts.scale[2]);
    else mesh.scale.setScalar(opts.scale);
  }
  mesh.castShadow = opts.cast !== false;
  mesh.receiveShadow = opts.receive !== false;
  if (opts.name) mesh.name = opts.name;
  if (opts.data) Object.assign(mesh.userData, opts.data);
  parent.add(mesh);
  return mesh;
}

function addTorus(parent, radius, tube, material, x, y, z, rotation = [Math.PI / 2, 0, 0], cast = false) {
  return addMesh(parent, new THREE.TorusGeometry(radius, tube, 10, 40), material, x, y, z, { rotation, cast, receive: false });
}

function buildDominoTile(width, length, leftPips, rightPips, mats, inkMat, x, y, z, rotY = 0) {
  const g = new THREE.Group();
  g.position.set(x, y, z);
  g.rotation.y = rotY;
  addMesh(g, roundedBoxGeometry(width, 0.13, length, 0.06), mats.stoneLight, 0, 0, 0);
  addMesh(g, roundedBoxGeometry(width * 1.06, 0.08, length * 1.04, 0.05), mats.goldPale, 0, -0.02, 0);
  addMesh(g, new THREE.BoxGeometry(width * 0.05, 0.03, length * 0.86), mats.goldWarm, 0, 0.071, 0, { cast: false });
  const pipGeo = new THREE.SphereGeometry(Math.min(width, length) * 0.085, 10, 8);
  const layouts = {
    1: [[0, 0]],
    2: [[0, -0.24], [0, 0.24]],
    3: [[-0.22, -0.24], [0, 0], [0.22, 0.24]],
    4: [[-0.22, -0.24], [-0.22, 0.24], [0.22, -0.24], [0.22, 0.24]],
    5: [[-0.22, -0.24], [-0.22, 0.24], [0, 0], [0.22, -0.24], [0.22, 0.24]],
    6: [[-0.22, -0.26], [-0.22, 0], [-0.22, 0.26], [0.22, -0.26], [0.22, 0], [0.22, 0.26]],
  };
  for (const [xSide, count] of [[-0.225, leftPips], [0.225, rightPips]]) {
    for (const [px, pz] of layouts[count] ?? layouts[1]) {
      addMesh(g, pipGeo, inkMat, (px + 0.225) * width * 0.82 + xSide * width * 0.14, 0.075, pz * length * 0.82, { cast: false });
    }
  }
  return g;
}

function createTower3D(canvas, { onSelectZone } = {}) {
  const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches ?? false;
  const renderer = createRenderer(canvas, { alpha: false, shadows: true, dprMax: 2, exposure: 0.9 });
  const scene = new THREE.Scene();
  const env = createSkyEnvironment(renderer, {
    top: '#46ccff', mid: '#118cf0', horizon: '#a8f0ff', bottom: PALETTE.grassLight,
  });
  scene.environment = env.environment;
  scene.background = env.background;
  scene.fog = new THREE.Fog('#a5eaff', 19, 42);

  const camera = new THREE.PerspectiveCamera(33, 1, 0.1, 90);
  const cam = { yaw: 0.4, pitch: 0.2, radius: 11.8, targetY: 2.4, userYaw: 0, userPitch: 0, desiredRadius: 11.8, desiredTargetY: 2.4, pointerX: 0, pointerY: 0 };
  const clock = { t: 0, last: performance.now() };

  // ------------------------------------------------------------------ lighting
  const hemi = new THREE.HemisphereLight(0xe2f8ff, 0xffcf9a, 0.6);
  scene.add(hemi);
  const sun = new THREE.DirectionalLight(0xffeec2, 2.2);
  sun.position.set(-5.6, 10, 7.2);
  sun.castShadow = true;
  sun.shadow.mapSize.set(1024, 1024);
  sun.shadow.camera.left = -5.2;
  sun.shadow.camera.right = 5.2;
  sun.shadow.camera.top = 6;
  sun.shadow.camera.bottom = -2.5;
  sun.shadow.camera.near = 0.5;
  sun.shadow.camera.far = 26;
  sun.shadow.bias = -0.0006;
  sun.shadow.normalBias = 0.025;
  sun.shadow.radius = 3;
  scene.add(sun);
  const fill = new THREE.DirectionalLight(0x7fdcff, 0.38);
  fill.position.set(6, 4.2, -4.5);
  scene.add(fill);
  const rim = new THREE.PointLight(0xff9ecf, 9, 14, 2);
  rim.position.set(2.6, 4.4, -2.8);
  scene.add(rim);

  const mats = createMaterials();
  const inkMat = new THREE.MeshStandardMaterial({ color: new THREE.Color(PALETTE.ink), roughness: 0.5 });
  mats.ink = inkMat;
  const glowTex = createGlowTexture('#fff3b0');
  const blobTex = createBlobShadowTexture();
  const plazaTex = makePlazaTexture();
  const sunGlow = new THREE.Sprite(new THREE.SpriteMaterial({ map: glowTex, color: new THREE.Color('#fff4bc'), transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, opacity: 0.55 }));
  sunGlow.position.set(5.4, 6.4, -12);
  sunGlow.scale.set(8.5, 8.5, 1);
  scene.add(sunGlow);

  const world = new THREE.Group();
  scene.add(world);

  // ------------------------------------------------------------------ island + scenery
  const island = new THREE.Group();
  world.add(island);
  const topMat = new THREE.MeshPhysicalMaterial({ map: plazaTex, roughness: 0.52, metalness: 0, clearcoat: 0.3, envMapIntensity: 0.55 });
  addMesh(island, new THREE.CircleGeometry(1.9, 56), topMat, 0, 0.035, 0, { rotation: [-Math.PI / 2, 0, 0], cast: false });
  addTorus(island, 1.92, 0.065, mats.gold, 0, 0.045, 0);
  const islandGeo = new THREE.CylinderGeometry(3.0, 2.55, 0.7, 44, 4);
  const islandMesh = new THREE.Mesh(islandGeo, [mats.rock, mats.grass, mats.rockDark]);
  islandMesh.position.y = -0.35;
  islandMesh.castShadow = true;
  islandMesh.receiveShadow = true;
  island.add(islandMesh);
  addTorus(island, 2.98, 0.24, mats.grassMid ?? mats.grass, 0, 0.05, 0);
  addTorus(island, 2.74, 0.16, mats.grassLight, 0, -0.42, 0);
  const rockCone = addMesh(island, new THREE.ConeGeometry(1.85, 2.35, 10, 3), mats.rock, 0, -1.65, 0, { rotation: [Math.PI, 0.2, 0] });
  rockCone.scale.set(1, 1, 0.85);
  addMesh(island, new THREE.ConeGeometry(0.8, 1.35, 8, 2), mats.rockDark, -0.9, -1.45, 0.3, { rotation: [Math.PI, 0, 0.2] });
  addMesh(island, new THREE.ConeGeometry(0.65, 1.05, 8, 2), mats.rock, 1.05, -1.2, -0.45, { rotation: [Math.PI, 0, -0.25] });

  // fluffy grass puffs around the island rim
  const puffGeo = new THREE.SphereGeometry(0.34, 10, 8);
  for (let i = 0; i < 22; i++) {
    const a = (i / 22) * Math.PI * 2;
    addMesh(island, puffGeo, i % 3 === 0 ? mats.grassLight : mats.grass, Math.cos(a) * 2.78, 0.1 + (i % 2) * 0.03, Math.sin(a) * 2.78, { scale: [1.15, 0.7, 1.15], cast: false });
  }

  // blob shadow under the island for depth
  const blob = new THREE.Mesh(new THREE.PlaneGeometry(8.2, 8.2), new THREE.MeshBasicMaterial({ map: blobTex, transparent: true, depthWrite: false, opacity: 0.55 }));
  blob.rotation.x = -Math.PI / 2;
  blob.position.y = -2.95;
  world.add(blob);

  // domino stepping stones leading to the door
  const pathTiles = [
    [1, 2, 0, 2.25, 0.03, 0.28], [3, 1, 0.12, 1.78, 0.02, -0.08], [2, 4, -0.08, 1.3, 0.02, 0.1], [5, 2, 0.04, 0.84, 0.02, -0.04],
  ];
  for (const [l, r, x, z, y, rot] of pathTiles) {
    island.add(buildDominoTile(0.52, 0.72, l, r, mats, inkMat, x, y, z, rot));
  }

  // toy trees, bushes and flowers
  function makeTree(x, z, scale, tone = 0) {
    const g = new THREE.Group();
    g.position.set(x, 0.06, z);
    g.scale.setScalar(scale);
    addMesh(g, new THREE.CylinderGeometry(0.09, 0.13, 0.62, 8), mats.wood, 0, 0.31, 0);
    addMesh(g, new THREE.SphereGeometry(0.42, 12, 10), tone ? mats.leafLight : mats.leaf, 0, 0.85, 0);
    addMesh(g, new THREE.SphereGeometry(0.3, 12, 10), mats.leafLight, -0.25, 0.68, 0.12);
    addMesh(g, new THREE.SphereGeometry(0.29, 12, 10), tone ? mats.leaf : mats.leafLight, 0.27, 0.72, -0.08);
    island.add(g);
  }
  makeTree(-2.25, -0.95, 0.95, 0);
  makeTree(2.25, -1.1, 1.05, 1);
  makeTree(-1.55, -1.95, 0.72, 1);
  makeTree(1.65, -1.9, 0.68, 0);
  for (const [x, z, s] of [[-2.5, 0.9, 0.8], [2.45, 0.75, 0.9], [-1.0, -2.35, 0.7], [0.9, -2.3, 0.75]]) {
    addMesh(island, new THREE.SphereGeometry(0.28, 10, 8), mats.leaf, x, 0.16, z, { scale: [1.15 * s, 0.9 * s, 1.15 * s] });
    addMesh(island, new THREE.SphereGeometry(0.22, 10, 8), mats.leafLight, x + 0.22 * (x < 0 ? 1 : -1), 0.15, z + 0.08);
  }
  const stemGeo = new THREE.CylinderGeometry(0.015, 0.02, 0.26, 6);
  const petalGeo = new THREE.SphereGeometry(0.075, 8, 6);
  for (let i = 0; i < 10; i++) {
    const a = 0.55 + (i / 10) * Math.PI * 1.15;
    const r = 2.15 + (i % 2) * 0.26;
    const x = Math.cos(a) * r;
    const z = Math.sin(a) * r;
    addMesh(island, stemGeo, mats.grassDark, x, 0.17, z, { cast: false });
    addMesh(island, petalGeo, i % 2 === 0 ? mats.flower : mats.flowerYellow, x, 0.34, z, { scale: [1, 0.55, 1], cast: false });
    addMesh(island, new THREE.SphereGeometry(0.03, 6, 5), mats.gold, x, 0.375, z, { cast: false });
  }

  // tiny treasure chest + coin pile beside the path
  const chest = new THREE.Group();
  chest.position.set(1.55, 0.06, 0.35);
  chest.rotation.y = -0.45;
  addMesh(chest, roundedBoxGeometry(0.52, 0.28, 0.36, 0.06), mats.wood, 0, 0.14, 0);
  addMesh(chest, roundedBoxGeometry(0.56, 0.06, 0.4, 0.04), mats.gold, 0, 0.29, 0);
  addMesh(chest, new THREE.BoxGeometry(0.07, 0.3, 0.38), mats.gold, 0, 0.14, 0);
  addMesh(chest, new THREE.SphereGeometry(0.055, 8, 8), mats.gold, 0, 0.19, 0.2);
  island.add(chest);
  const coinGeo = new THREE.CylinderGeometry(0.09, 0.09, 0.035, 14);
  for (let i = 0; i < 7; i++) {
    const cx = 1.96 + Math.cos(i * 1.9) * 0.22;
    const cz = 0.52 + Math.sin(i * 1.3) * 0.18;
    addMesh(island, coinGeo, mats.coin, cx, 0.055 + (i % 3) * 0.038, cz, { rotation: [0, i, (i % 2 ? 0.12 : 0) - 0.06] });
  }

  // lanterns flanking the tower door
  for (const side of [-1, 1]) {
    const lg = new THREE.Group();
    lg.position.set(side * 0.82, 0.06, 0.98);
    addMesh(lg, new THREE.CylinderGeometry(0.05, 0.07, 0.72, 8), mats.goldWarm, 0, 0.36, 0);
    addMesh(lg, new THREE.SphereGeometry(0.12, 12, 10), mats.windowGlow, 0, 0.82, 0);
    addMesh(lg, new THREE.ConeGeometry(0.16, 0.16, 10), mats.roofPink, 0, 1.0, 0);
    addMesh(lg, new THREE.CylinderGeometry(0.11, 0.11, 0.05, 10), mats.gold, 0, 0.68, 0);
    const halo = new THREE.Sprite(new THREE.SpriteMaterial({ map: glowTex, color: new THREE.Color('#ffd45c'), transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, opacity: 0.75 }));
    halo.scale.set(0.9, 0.9, 1);
    halo.position.set(0, 0.82, 0);
    lg.add(halo);
    island.add(lg);
  }

  // ------------------------------------------------------------------ clouds and floating islands
  const clouds = [];
  function addCloud(x, y, z, s, speed) {
    const g = new THREE.Group();
    const puffs = [[0, 0, 0, 0.62], [0.5, 0.08, 0.06, 0.48], [-0.48, 0.04, 0.02, 0.44], [0.18, 0.28, -0.02, 0.42], [-0.18, -0.05, 0.2, 0.34]];
    for (const [px, py, pz, r] of puffs) {
      addMesh(g, new THREE.SphereGeometry(r, 12, 10), mats.cloud, px, py, pz, { cast: false, receive: false, scale: [1.15, 0.84, 1] });
    }
    g.position.set(x, y, z);
    g.scale.setScalar(s);
    world.add(g);
    clouds.push({ group: g, baseX: x, speed, phase: x });
  }
  addCloud(-5.6, 4.9, -5.2, 1.35, 0.16);
  addCloud(5.2, 5.35, -6.0, 1.5, 0.12);
  addCloud(-2.8, 6.25, -8.2, 1.15, 0.2);
  addCloud(6.4, 2.9, -4.0, 0.95, 0.14);
  addCloud(-6.5, 2.4, -3.2, 0.88, 0.18);
  addCloud(0.6, 6.7, -9.2, 1.05, 0.1);
  // cloud sea under the island
  for (let i = 0; i < 12; i++) {
    const a = (i / 12) * Math.PI * 2 + 0.3;
    const r = 5.8 + (i % 3) * 1.5;
    addCloud(Math.cos(a) * r, -2.6 - (i % 2) * 0.5, Math.sin(a) * r, 1.4 + (i % 3) * 0.3, 0.06);
  }

  function addFloatingIsland(x, y, z, s, tree = true) {
    const g = new THREE.Group();
    g.position.set(x, y, z);
    g.scale.setScalar(s);
    addMesh(g, new THREE.CylinderGeometry(0.9, 0.75, 0.22, 18), mats.grass, 0, 0, 0, { cast: false });
    addMesh(g, new THREE.ConeGeometry(0.72, 1.0, 9), mats.rock, 0, -0.58, 0, { rotation: [Math.PI, 0, 0], cast: false });
    if (tree) {
      addMesh(g, new THREE.CylinderGeometry(0.05, 0.07, 0.35, 6), mats.wood, 0.15, 0.28, 0.05, { cast: false });
      addMesh(g, new THREE.SphereGeometry(0.26, 10, 8), mats.leafLight, 0.15, 0.58, 0.05, { cast: false });
    }
    world.add(g);
    return g;
  }
  const distant = [
    addFloatingIsland(-7.6, 2.3, -8.2, 1.25),
    addFloatingIsland(7.8, 1.55, -9.0, 1.4),
    addFloatingIsland(4.8, 4.3, -11.5, 0.95, false),
    addFloatingIsland(-9.4, 4.1, -12.0, 0.85, false),
  ];

  // sparkle dust around the tower
  const sparkleGeo = new THREE.BufferGeometry();
  const sparkleCount = 130;
  const sparklePos = new Float32Array(sparkleCount * 3);
  const sparkleBase = [];
  for (let i = 0; i < sparkleCount; i++) {
    const a = Math.random() * Math.PI * 2;
    const r = 1.3 + Math.random() * 2.4;
    const y = 0.3 + Math.random() * 5.8;
    sparkleBase.push({ a, r, y, speed: 0.15 + Math.random() * 0.35, phase: Math.random() * 6.28 });
    sparklePos[i * 3] = Math.cos(a) * r;
    sparklePos[i * 3 + 1] = y;
    sparklePos[i * 3 + 2] = Math.sin(a) * r;
  }
  sparkleGeo.setAttribute('position', new THREE.BufferAttribute(sparklePos, 3));
  const sparkleMat = new THREE.PointsMaterial({ size: 0.15, map: glowTex, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, color: 0xfff2b0, opacity: 0.85, sizeAttenuation: true });
  const sparkles = new THREE.Points(sparkleGeo, sparkleMat);
  world.add(sparkles);

  // ------------------------------------------------------------------ tower building
  let tower = null;
  let zones = [];
  let tiers = new Map();
  let selectedId = null;
  let selectionRing = null;
  let selectionPointer = null;
  let selectionPointerMaterial = null;
  let towerHeight = 3.2;
  let introStart = 0;
  let celebrateQueue = [];
  let particles = null;

  function tierPalette(index, zoneId) {
    const key = zoneId || ZONE_ORDER[index] || ZONE_ORDER[ZONE_ORDER.length - 1];
    if (key === 'Base') return { body: mats.stoneWarm, trim: mats.stoneLight, roof: mats.roofBlue, accent: mats.gold };
    if (key === 'Gallery') return { body: mats.stoneLight, trim: mats.goldPale, roof: mats.roofMint, accent: mats.gold };
    if (key === 'Pillar') return { body: mats.stoneLight, trim: mats.stoneWarm, roof: mats.roofBlue, accent: mats.gold };
    if (key === 'Crown') return { body: mats.stoneWarm, trim: mats.goldPale, roof: mats.roofPink, accent: mats.gold };
    return { body: mats.stoneLight, trim: mats.goldPale, roof: mats.roofPink, accent: mats.gold };
  }

  function addWindow(tier, x, y, z, scale, facing = 'front', lit = true) {
    const w = 0.2 * scale;
    const h = 0.36 * scale;
    const g = new THREE.Group();
    g.position.set(x, y, z);
    if (facing === 'left') g.rotation.y = -Math.PI / 2;
    if (facing === 'right') g.rotation.y = Math.PI / 2;
    addMesh(g, roundedBoxGeometry(w * 1.32, h * 1.22, 0.05, 0.04), mats.goldWarm, 0, 0, 0, { cast: false });
    addMesh(g, roundedBoxGeometry(w * 0.95, h * 0.92, 0.065, 0.085), lit ? mats.windowGlow : mats.windowCool, 0, 0, 0.015, { cast: false });
    addMesh(g, new THREE.BoxGeometry(w * 0.075, h * 0.92, 0.075), mats.goldWarm, 0, 0, 0.025, { cast: false });
    addMesh(g, new THREE.BoxGeometry(w * 0.95, h * 0.07, 0.075), mats.goldWarm, 0, h * 0.1, 0.025, { cast: false });
    tier.add(g);
    return g;
  }

  function addBanner(tier, x, y, z, colorMat, phase, scale = 1, rotY = 0) {
    const g = new THREE.Group();
    g.position.set(x, y, z);
    g.rotation.y = rotY;
    addMesh(g, new THREE.CylinderGeometry(0.035 * scale, 0.035 * scale, 0.54 * scale, 8), mats.gold, 0, 0, 0.04, { cast: false });
    const cloth = new THREE.Group();
    cloth.position.set(0, -0.04 * scale, 0.04);
    addMesh(cloth, roundedBoxGeometry(0.2 * scale, 0.38 * scale, 0.035 * scale, 0.03), colorMat, 0, -0.19 * scale, 0);
    addMesh(cloth, roundedBoxGeometry(0.21 * scale, 0.05 * scale, 0.04 * scale, 0.02), mats.goldPale, 0, -0.035 * scale, 0, { cast: false });
    addMesh(cloth, new THREE.SphereGeometry(0.045 * scale, 10, 8), mats.goldPale, 0, -0.2 * scale, 0.03, { cast: false });
    g.add(cloth);
    tier.add(g);
    tier.userData.sway.push({ node: cloth, phase, amp: 0.1 });
    return g;
  }

  function addTurret(tier, x, y, z, radius, height, roofMat, scale = 1) {
    const g = new THREE.Group();
    g.position.set(x, y, z);
    addMesh(g, new THREE.CylinderGeometry(radius, radius * 1.05, height, 12), mats.stoneLight, 0, height / 2, 0);
    addMesh(g, new THREE.CylinderGeometry(radius * 1.14, radius * 1.14, height * 0.09, 12), mats.gold, 0, height * 0.96, 0);
    addMesh(g, new THREE.ConeGeometry(radius * 1.45, height * 0.62, 12), roofMat, 0, height * 1.28, 0);
    addMesh(g, new THREE.SphereGeometry(radius * 0.3, 8, 8), mats.gold, 0, height * 1.64, 0, { cast: false });
    if (height > 0.36 * scale) addWindow(g, 0, height * 0.58, radius * 1.01, 0.55, 'front', true);
    tier.add(g);
    return g;
  }

  function buildTier(zone, index, width, height, level, maxLevel, ratio) {
    const tier = new THREE.Group();
    tier.userData.zoneId = zone.zoneId;
    tier.userData.sway = [];
    const pal = tierPalette(index, zone.zoneId);
    const round = zone.zoneId === 'Pillar';
    const w = width;
    const d = width * 0.8;
    const bodyH = height * 0.86;

    if (round) {
      addMesh(tier, new THREE.CylinderGeometry(w * 0.42, w * 0.47, bodyH, 16), pal.body, 0, bodyH / 2, 0);
      addMesh(tier, new THREE.CylinderGeometry(w * 0.49, w * 0.49, 0.11, 16), pal.accent, 0, 0.06, 0);
      addMesh(tier, new THREE.CylinderGeometry(w * 0.5, w * 0.44, 0.13, 16), pal.trim, 0, bodyH + 0.02, 0);
      addTorus(tier, w * 0.43, 0.05, pal.accent, 0, bodyH * 0.34, 0);
      addTorus(tier, w * 0.45, 0.045, pal.accent, 0, bodyH * 0.72, 0);
    } else {
      addMesh(tier, roundedBoxGeometry(w, bodyH, d, 0.16), pal.body, 0, bodyH / 2, 0);
      addMesh(tier, roundedBoxGeometry(w + 0.1, 0.12, d + 0.1, 0.06), pal.trim, 0, 0.06, 0);
      addMesh(tier, roundedBoxGeometry(w + 0.16, 0.14, d + 0.16, 0.07), pal.trim, 0, bodyH - 0.02, 0);
      addMesh(tier, roundedBoxGeometry(w + 0.12, 0.065, d + 0.12, 0.04), pal.accent, 0, bodyH + 0.085, 0);
      for (const sx of [-1, 1]) {
        addMesh(tier, roundedBoxGeometry(0.14, bodyH * 0.96, 0.16, 0.06), pal.trim, sx * (w / 2 - 0.01), bodyH / 2, d / 2 - 0.01);
        addMesh(tier, roundedBoxGeometry(0.16, bodyH * 0.96, 0.14, 0.06), pal.trim, sx * (w / 2 - 0.01), bodyH / 2, -d / 2 + 0.01);
      }
      // crenellations
      const count = Math.min(9, 4 + Math.floor(level / 2));
      const step = (w - 0.22) / (count - 1);
      for (let i = 0; i < count; i++) {
        const x = -w / 2 + 0.11 + i * step;
        addMesh(tier, roundedBoxGeometry(0.19, 0.17, 0.16, 0.05), pal.trim, x, bodyH + 0.18, d / 2 - 0.1);
        addMesh(tier, roundedBoxGeometry(0.19, 0.17, 0.16, 0.05), pal.trim, x, bodyH + 0.18, -d / 2 + 0.1);
      }
      const sideCount = Math.max(2, Math.round(count * 0.55));
      for (let i = 0; i < sideCount; i++) {
        const z = -d / 2 + 0.24 + (i * (d - 0.48)) / Math.max(1, sideCount - 1);
        addMesh(tier, roundedBoxGeometry(0.16, 0.17, 0.19, 0.05), pal.trim, w / 2 - 0.1, bodyH + 0.18, z);
        addMesh(tier, roundedBoxGeometry(0.16, 0.17, 0.19, 0.05), pal.trim, -w / 2 + 0.1, bodyH + 0.18, z);
      }
    }

    // gold level bands
    if (level >= 3) {
      const bandGeo = round ? new THREE.TorusGeometry(w * 0.435, 0.035, 8, 32) : roundedBoxGeometry(w + 0.06, 0.055, d + 0.06, 0.03);
      if (round) {
        addTorus(tier, w * 0.435, 0.038, mats.gold, 0, bodyH * 0.58, 0);
      } else {
        addMesh(tier, bandGeo, mats.gold, 0, bodyH * 0.58, 0, { cast: false });
      }
    }

    // front windows + door
    const winCount = Math.min(4, 2 + Math.floor(level / 3));
    if (zone.zoneId === 'Base') {
      const doorW = Math.min(0.56, w * 0.3);
      const doorH = Math.min(bodyH * 0.62, 0.66);
      const dz = d / 2 + 0.045;
      addMesh(tier, roundedBoxGeometry(doorW + 0.16, doorH + 0.14, 0.1, doorW * 0.42), mats.gold, 0, doorH / 2 + 0.04, dz);
      addMesh(tier, roundedBoxGeometry(doorW, doorH, 0.13, doorW * 0.4), mats.woodDark, 0, doorH / 2 + 0.02, dz + 0.035);
      addMesh(tier, roundedBoxGeometry(doorW * 0.7, doorH * 0.78, 0.06, doorW * 0.28), mats.wood, 0, doorH * 0.42, dz + 0.09, { cast: false });
      addMesh(tier, new THREE.SphereGeometry(0.045, 10, 8), mats.goldPale, doorW * 0.27, doorH * 0.46, dz + 0.14, { cast: false });
      for (const side of [-1, 1]) {
        addWindow(tier, side * (doorW * 0.92 + 0.22), bodyH * 0.42, dz, 0.82, 'front', true);
      }
      // front steps
      addMesh(tier, roundedBoxGeometry(w * 0.62, 0.09, 0.34, 0.05), mats.stoneLight, 0, 0.005, d / 2 + 0.17);
      addMesh(tier, roundedBoxGeometry(w * 0.48, 0.1, 0.24, 0.05), mats.stoneWarm, 0, 0.09, d / 2 + 0.12);
    } else {
      for (let k = 0; k < winCount; k++) {
        const wx = -w * 0.32 + (k * w * 0.64) / Math.max(1, winCount - 1);
        addWindow(tier, wx, bodyH * 0.46, d / 2 + 0.03, 0.82 + (level >= 6 ? 0.08 : 0), 'front', level >= 2);
      }
      addWindow(tier, w / 2 + 0.01, bodyH * 0.48, 0, 0.74, 'right', true);
      addWindow(tier, -w / 2 - 0.01, bodyH * 0.48, 0, 0.74, 'left', true);
    }

    // banners
    if (level >= 2) {
      const color = zone.zoneId === 'Crown' || zone.zoneId === 'Summit' ? mats.bannerRed : index % 2 === 0 ? mats.bannerPink : mats.bannerBlue;
      const bx = w * 0.34;
      addBanner(tier, -bx, bodyH * 0.76, d / 2 + 0.07, color, index * 1.7, 0.9 + Math.min(0.28, ratio * 0.3));
      if (level >= 7) addBanner(tier, bx, bodyH * 0.76, d / 2 + 0.07, mats.bannerBlue, index * 1.7 + 2.1, 0.88 + Math.min(0.25, ratio * 0.3));
    }

    // balcony / gallery rail
    if ((zone.zoneId === 'Gallery' || zone.zoneId === 'Crown') && level >= 3) {
      const by = bodyH * 0.18;
      addMesh(tier, roundedBoxGeometry(w * 0.86, 0.09, 0.24, 0.045), pal.trim, 0, by, d / 2 + 0.14);
      addMesh(tier, roundedBoxGeometry(w * 0.88, 0.035, 0.045, 0.02), mats.gold, 0, by + 0.22, d / 2 + 0.25, { cast: false });
      const railN = Math.round(w / 0.22);
      for (let r = 0; r < railN; r++) {
        const rx = -w * 0.43 + (r * w * 0.86) / Math.max(1, railN - 1);
        addMesh(tier, new THREE.CylinderGeometry(0.018, 0.018, 0.22, 6), mats.gold, rx, by + 0.11, d / 2 + 0.25, { cast: false });
      }
    }

    // corner turrets scale with level
    const turretLevel = level >= 4 ? 1 : 0;
    if (turretLevel) {
      const tr = Math.min(0.16, w * 0.085 + ratio * 0.025);
      const th = height * (0.62 + ratio * 0.28);
      const corners = level >= 9 ? [[-1, 1], [1, 1], [-1, -1], [1, -1]] : [[-1, 1], [1, 1]];
      for (const [sx, sz] of corners) {
        addTurret(tier, sx * (w / 2 - 0.03), bodyH * 0.42, sz * (d / 2 - 0.03), tr, th, pal.roof, 1);
      }
    }

    // gem medallion for high levels
    if (level >= 6) {
      const my = zone.zoneId === 'Base' ? bodyH * 0.82 : bodyH * 0.78;
      const mz = d / 2 + 0.1;
      addMesh(tier, new THREE.CylinderGeometry(0.16, 0.16, 0.05, 16), mats.gold, 0, my, mz, { rotation: [Math.PI / 2, 0, 0], cast: false });
      const gem = addMesh(tier, new THREE.OctahedronGeometry(0.1, 0), index % 2 ? mats.crystalPink : mats.crystal, 0, my, mz + 0.04, { cast: false });
      gem.rotation.z = Math.PI / 4;
      tier.userData.gems ??= [];
      tier.userData.gems.push(gem);
    }

    // shields: active ones glow mint, empty ones are dark glass
    const shieldCount = Math.min(10, Math.max(0, zone.maxShields || 0));
    if (shieldCount > 0) {
      const shSize = Math.min(0.22, (w * 0.72) / (shieldCount * 1.12));
      const geo = shieldGeometry(shSize, 0.055);
      const filled = Math.min(shieldCount, zone.shields || 0);
      for (let i = 0; i < shieldCount; i++) {
        const sx = shieldCount === 1 ? 0 : -w * 0.36 + (i * w * 0.72) / (shieldCount - 1);
        const sy = height * 0.93 + 0.13;
        const mesh = addMesh(tier, geo, i < filled ? mats.mint : mats.shieldEmpty, sx, sy, d / 2 + 0.16, { cast: false });
        mesh.userData.bob = { baseY: sy, phase: i * 0.7 };
        tier.userData.bobbing ??= [];
        tier.userData.bobbing.push(mesh);
      }
    }

    // tribute coin stacks on the tier ledge
    const stack = Math.min(4, Math.ceil(ratio * 4));
    if (stack > 0) {
      for (let i = 0; i < stack; i++) {
        addMesh(tier, coinGeo, mats.coin, -w * 0.38, height * 0.94 + 0.03 + i * 0.04, d / 2 - 0.05, { scale: 0.8, cast: false });
      }
    }

    if (zone.zoneId === 'Summit') {
      // crown + glass lantern + beacon + flag
      const topBase = bodyH;
      addMesh(tier, new THREE.CylinderGeometry(w * 0.36, w * 0.42, 0.24, 16), pal.trim, 0, topBase + 0.12, 0);
      const crownRing = addTorus(tier, w * 0.34, 0.055, mats.gold, 0, topBase + 0.3, 0);
      crownRing.castShadow = true;
      const spikeCount = 8;
      for (let i = 0; i < spikeCount; i++) {
        const a = (i / spikeCount) * Math.PI * 2;
        const sx = Math.cos(a) * w * 0.33;
        const sz = Math.sin(a) * w * 0.33;
        addMesh(tier, new THREE.ConeGeometry(0.07, 0.22, 6), mats.gold, sx, topBase + 0.45, sz);
        addMesh(tier, new THREE.SphereGeometry(0.035, 8, 6), i % 2 ? mats.crystal : mats.crystalPink, sx, topBase + 0.58, sz, { cast: false });
      }
      const dome = addMesh(tier, new THREE.SphereGeometry(w * 0.3, 22, 16, 0, Math.PI * 2, 0, Math.PI / 2), mats.glass, 0, topBase + 0.21, 0, { cast: false });
      dome.renderOrder = 2;
      const crystal = addMesh(tier, new THREE.OctahedronGeometry(0.16 + ratio * 0.05, 0), mats.crystal, 0, topBase + 0.42, 0, { cast: false });
      crystal.scale.y = 1.35;
      tier.userData.spinner = crystal;
      const halo = new THREE.Sprite(new THREE.SpriteMaterial({ map: glowTex, color: new THREE.Color('#8ee7ff'), transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, opacity: 0.8 }));
      halo.scale.set(1.2, 1.2, 1);
      halo.position.set(0, topBase + 0.42, 0);
      tier.add(halo);
      const spireBase = topBase + 0.52;
      addMesh(tier, new THREE.CylinderGeometry(0.035, 0.055, 0.62, 8), mats.gold, 0, spireBase + 0.31, 0);
      const flag = new THREE.Group();
      flag.position.set(0, spireBase + 0.58, 0);
      addMesh(flag, new THREE.BoxGeometry(0.34, 0.22, 0.035), mats.bannerRed, 0.19, 0, 0);
      addMesh(flag, new THREE.SphereGeometry(0.045, 8, 8), mats.goldPale, 0.12, 0, 0.035, { cast: false });
      addMesh(flag, new THREE.SphereGeometry(0.035, 8, 8), mats.goldPale, 0.24, -0.03, 0.035, { cast: false });
      tier.add(flag);
      tier.userData.flag = flag;
      if (level >= 8) {
        const haloRing = addTorus(tier, w * 0.42, 0.028, mats.gold, 0, topBase + 0.42, 0, [0.35, 0, 0], false);
        haloRing.material = mats.goldPale;
        tier.userData.haloRing = haloRing;
      }
    } else if (level >= 7 || zone.zoneId === 'Crown') {
      // pretty mid-tier roof collar
      addMesh(tier, new THREE.CylinderGeometry(w * 0.42, w * 0.46, 0.14, 16), pal.roof, 0, height * 0.94, 0);
    }

    tier.position.y = 0; // positioned by caller
    return tier;
  }

  function disposeGeometries(root) {
    const geometries = new Set();
    root.traverse((node) => {
      if (node.geometry) geometries.add(node.geometry);
    });
    for (const geo of geometries) geo.dispose?.();
  }

  function disposeTower() {
    if (!tower) return;
    world.remove(tower);
    disposeGeometries(tower);
    if (selectionRing) {
      world.remove(selectionRing);
      selectionRing.geometry?.dispose?.();
      selectionRing.material?.dispose?.();
      selectionRing = null;
    }
    if (selectionPointer) {
      world.remove(selectionPointer);
      disposeGeometries(selectionPointer);
      if (selectionPointerMaterial) selectionPointerMaterial.dispose();
      selectionPointer = null;
      selectionPointerMaterial = null;
    }
    tower = null;
    tiers = new Map();
  }

  function buildTower(view) {
    disposeTower();
    zones = Array.isArray(view?.zones) ? view.zones : [];
    tower = new THREE.Group();
    world.add(tower);
    const totalLevels = zones.reduce((s, z) => s + (z.level || 0), 0);
    const maxLevels = Math.max(1, zones.reduce((s, z) => s + (z.maxLevel || 10), 0));
    const prestige = clamp(totalLevels / maxLevels, 0, 1);
    let y = 0.07;
    const built = [];
    zones.forEach((zone, i) => {
      const maxLevel = Math.max(1, zone.maxLevel || 10);
      const ratio = clamp((zone.level || 1) / maxLevel, 0, 1);
      const baseH = TIER_BASE_H[zone.zoneId] ?? TIER_BASE_H[ZONE_ORDER[i]] ?? 0.82;
      const baseW = TIER_BASE_W[zone.zoneId] ?? TIER_BASE_W[ZONE_ORDER[i]] ?? 1.6;
      const height = baseH * (0.72 + 0.58 * ratio);
      const width = baseW * (0.9 + 0.12 * prestige) * (0.95 + 0.08 * ratio);
      const tier = buildTier(zone, i, width, height, zone.level || 1, maxLevel, ratio);
      tier.position.y = y;
      tier.userData.height = height;
      tier.userData.width = width;
      tier.userData.centerY = y + height * 0.5;
      tower.add(tier);
      tiers.set(zone.zoneId, tier);
      built.push({ zone, tier, y, height, width });
      y += height;
    });
    towerHeight = y + 1.2;
    // foundation ring under the first tier
    if (built.length > 0) {
      const first = built[0];
      addMesh(tower, new THREE.CylinderGeometry(first.width * 0.58, first.width * 0.64, 0.1, 28), mats.gold, 0, 0.05, 0, { cast: false });
      addMesh(tower, new THREE.CylinderGeometry(first.width * 0.62, first.width * 0.66, 0.07, 28), mats.stoneLight, 0, 0.01, 0, { cast: false });
    }

    // selection ring + pointer
    const ringMat = new THREE.MeshStandardMaterial({ color: new THREE.Color('#ffe36e'), emissive: new THREE.Color('#ffb800'), emissiveIntensity: 1.1, roughness: 0.3, metalness: 0.3, transparent: true, opacity: 0.0 });
    selectionRing = new THREE.Mesh(new THREE.TorusGeometry(1, 0.035, 10, 48), ringMat);
    selectionRing.rotation.x = Math.PI / 2;
    selectionRing.visible = false;
    world.add(selectionRing);
    selectionPointer = new THREE.Group();
    const pointerMat = new THREE.MeshStandardMaterial({ color: new THREE.Color('#fff6c2'), emissive: new THREE.Color('#ffd45c'), emissiveIntensity: 0.8, roughness: 0.3 });
    selectionPointerMaterial = pointerMat;
    addMesh(selectionPointer, new THREE.ConeGeometry(0.15, 0.28, 8), pointerMat, 0, 0, 0, { rotation: [Math.PI, 0, 0], cast: false });
    addMesh(selectionPointer, new THREE.SphereGeometry(0.075, 10, 8), mats.goldPale, 0, -0.18, 0, { cast: false });
    selectionPointer.visible = false;
    world.add(selectionPointer);

    // camera fit: keep the whole tower, the crown flag and a slice of the island in frame
    cam.desiredTargetY = clamp(towerHeight * 0.44, 1.9, 3.0);
    cam.desiredRadius = clamp(13.2 - towerHeight * 0.22, 10.8, 12.6);
    introStart = performance.now();
    applySelection();
  }

  function applySelection() {
    if (!selectionRing || !selectionPointer) return;
    const tier = selectedId ? tiers.get(selectedId) : null;
    if (!tier) {
      selectionRing.visible = false;
      selectionPointer.visible = false;
      return;
    }
    const w = tier.userData.width;
    selectionRing.visible = true;
    selectionRing.position.set(0, tier.position.y + 0.2, 0);
    selectionRing.scale.set(w * 0.78, w * 0.86, 1.2);
    selectionPointer.visible = true;
    selectionPointer.position.set(0, tier.position.y + tier.userData.height + 0.06, w * 0.56);
  }

  // ------------------------------------------------------------------ particles + celebration
  function ensureParticles() {
    if (particles) return;
    const max = 220;
    particles = {
      points: null,
      pos: new Float32Array(max * 3),
      col: new Float32Array(max * 3),
      vel: [],
      life: new Float32Array(max),
      maxLife: new Float32Array(max),
      cursor: 0,
      max,
    };
    const geo = new THREE.BufferGeometry();
    geo.setAttribute('position', new THREE.BufferAttribute(particles.pos, 3));
    geo.setAttribute('color', new THREE.BufferAttribute(particles.col, 3));
    const mat = new THREE.PointsMaterial({ size: 0.13, vertexColors: true, map: glowTex, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, opacity: 0.95, sizeAttenuation: true });
    particles.points = new THREE.Points(geo, mat);
    particles.points.frustumCulled = false;
    world.add(particles.points);
    for (let i = 0; i < max; i++) {
      particles.pos[i * 3 + 1] = -100;
      particles.vel.push(new THREE.Vector3());
    }
  }

  function burst(worldPos, kind = 'upgrade', count = 54) {
    ensureParticles();
    const palette = kind === 'collect'
      ? ['#ffe36e', '#ffd23f', '#fff6c2', '#ffb800']
      : ['#ffe36e', '#ff8fb8', '#7ee36b', '#6fd8ff', '#c79bff', '#ffffff'];
    const color = new THREE.Color();
    for (let i = 0; i < count; i++) {
      const idx = particles.cursor;
      particles.cursor = (particles.cursor + 1) % particles.max;
      const a = Math.random() * Math.PI * 2;
      const rise = kind === 'collect' ? 1.4 + Math.random() * 2.2 : 1.1 + Math.random() * 2.8;
      const speed = 0.7 + Math.random() * 1.9;
      particles.pos[idx * 3] = worldPos.x + (Math.random() - 0.5) * 0.35;
      particles.pos[idx * 3 + 1] = worldPos.y + (Math.random() - 0.5) * 0.25;
      particles.pos[idx * 3 + 2] = worldPos.z + (Math.random() - 0.5) * 0.35;
      particles.vel[idx].set(Math.cos(a) * speed, rise, Math.sin(a) * speed);
      particles.life[idx] = 0.9 + Math.random() * 0.8;
      particles.maxLife[idx] = particles.life[idx];
      color.set(palette[i % palette.length]);
      particles.col[idx * 3] = color.r;
      particles.col[idx * 3 + 1] = color.g;
      particles.col[idx * 3 + 2] = color.b;
    }
    particles.points.geometry.attributes.position.needsUpdate = true;
    particles.points.geometry.attributes.color.needsUpdate = true;
    celebrateQueue.push({ pos: worldPos.clone(), t: 0, kind });
  }

  function updateParticles(dt) {
    if (!particles) return;
    let dirty = false;
    for (let i = 0; i < particles.max; i++) {
      if (particles.life[i] <= 0) continue;
      dirty = true;
      particles.life[i] -= dt;
      if (particles.life[i] <= 0) {
        particles.pos[i * 3 + 1] = -100;
        continue;
      }
      const v = particles.vel[i];
      particles.pos[i * 3] += v.x * dt;
      particles.pos[i * 3 + 1] += v.y * dt;
      particles.pos[i * 3 + 2] += v.z * dt;
      v.y -= 2.9 * dt;
      v.multiplyScalar(1 - Math.min(0.9, 0.8 * dt));
    }
    if (dirty) particles.points.geometry.attributes.position.needsUpdate = true;
  }

  // ------------------------------------------------------------------ view state
  let view = null;
  let running = false;
  let raf = 0;
  let lastNow = performance.now();
  let disposed = false;
  let width = 1;
  let height = 1;

  function select(zoneId) {
    selectedId = zoneId && tiers.has(zoneId) ? zoneId : selectedId;
    applySelection();
    if (!running) renderOnce();
  }

  function setView(nextView) {
    view = nextView || {};
    const prevSelected = selectedId;
    buildTower(view);
    if (prevSelected && tiers.has(prevSelected)) selectedId = prevSelected;
    applySelection();
    if (!running) renderOnce();
  }

  function celebrate(zoneId, kind = 'upgrade') {
    const tier = tiers.get(zoneId) || tiers.values().next().value;
    if (!tier) return;
    const pos = new THREE.Vector3(0, tier.position.y + tier.userData.height * 0.58, 0);
    if (!reducedMotion) {
      for (let k = 0; k < (kind === 'collect' ? 2 : 1); k++) burst(pos, kind, kind === 'collect' ? 64 : 58);
      tier.userData.pulse = performance.now();
    } else {
      burst(pos, kind, 18);
      updateParticles(0.016);
    }
    if (!running) renderOnce();
  }

  // ------------------------------------------------------------------ pointer interaction
  const raycaster = new THREE.Raycaster();
  const pointer = new THREE.Vector2();
  let drag = null;
  let hoverPoint = null;

  function canvasPoint(event) {
    const rect = canvas.getBoundingClientRect();
    return { x: event.clientX - rect.left, y: event.clientY - rect.top, w: Math.max(1, rect.width), h: Math.max(1, rect.height) };
  }

  function pickZone(event) {
    if (!tower) return null;
    const p = canvasPoint(event);
    pointer.x = (p.x / p.w) * 2 - 1;
    pointer.y = -(p.y / p.h) * 2 + 1;
    raycaster.setFromCamera(pointer, camera);
    const hits = raycaster.intersectObject(tower, true);
    for (const hit of hits) {
      let node = hit.object;
      while (node && node !== tower) {
        if (node.userData?.zoneId) return node.userData.zoneId;
        node = node.parent;
      }
    }
    return null;
  }

  function onPointerDown(event) {
    if (event.button !== undefined && event.button !== 0 && event.pointerType === 'mouse') return;
    const p = canvasPoint(event);
    drag = { id: event.pointerId, x: p.x, y: p.y, startYaw: cam.userYaw, startPitch: cam.userPitch, moved: false, t: performance.now() };
    try { canvas.setPointerCapture(event.pointerId); } catch { /* ignore */ }
  }

  function onPointerMove(event) {
    const p = canvasPoint(event);
    hoverPoint = { x: (p.x / p.w) * 2 - 1, y: (p.y / p.h) * 2 - 1 };
    if (drag && drag.id === event.pointerId) {
      const dx = p.x - drag.x;
      const dy = p.y - drag.y;
      if (Math.abs(dx) + Math.abs(dy) > 5) drag.moved = true;
      if (drag.moved) {
        cam.userYaw = drag.startYaw - dx * 0.007;
        cam.userPitch = clamp(drag.startPitch + dy * 0.003, -0.18, 0.28);
        canvas.style.cursor = 'grabbing';
            if (!running) renderOnce();
      }
    } else if (event.pointerType === 'mouse') {
      const zoneId = pickZone(event);
      canvas.style.cursor = zoneId ? 'pointer' : 'grab';
    }
  }

  function onPointerUp(event) {
    if (!drag || drag.id !== event.pointerId) return;
    const wasDrag = drag.moved;
    drag = null;
    canvas.style.cursor = 'grab';
    try { canvas.releasePointerCapture(event.pointerId); } catch { /* ignore */ }
    if (!wasDrag) {
      const zoneId = pickZone(event);
      if (zoneId && onSelectZone) onSelectZone(zoneId);
    }
  }

  function onPointerLeave() {
    hoverPoint = null;
    if (!drag) canvas.style.cursor = 'grab';
  }

  canvas.style.cursor = 'grab';
  canvas.style.touchAction = 'pan-y';
  canvas.addEventListener('pointerdown', onPointerDown);
  canvas.addEventListener('pointermove', onPointerMove);
  canvas.addEventListener('pointerup', onPointerUp);
  canvas.addEventListener('pointercancel', onPointerUp);
  canvas.addEventListener('pointerleave', onPointerLeave);

  // ------------------------------------------------------------------ frame loop
  function resize() {
    if (disposed) return;
    width = Math.max(1, canvas.clientWidth || 600);
    height = Math.max(1, canvas.clientHeight || 360);
    renderer.setPixelRatio(Math.min(2, window.devicePixelRatio || 1));
    renderer.setSize(width, height, false);
    camera.aspect = width / height;
    camera.updateProjectionMatrix();
    if (!running) renderOnce();
  }

  function animateTower(t, dt) {
    if (!tower) return;
    const intro = reducedMotion ? 1 : clamp((performance.now() - introStart) / 700, 0, 1);
    tower.scale.y = intro < 1 ? 0.86 + 0.14 * easeOutBack(intro) : 1;
    tower.position.y = intro < 1 ? (1 - easeOutCubic(intro)) * -0.25 : 0;
    for (const tier of tiers.values()) {
      const sway = tier.userData.sway || [];
      for (const item of sway) {
        item.node.rotation.z = reducedMotion ? 0 : Math.sin(t * 2.3 + item.phase) * item.amp;
        item.node.rotation.x = reducedMotion ? 0 : Math.sin(t * 1.7 + item.phase * 1.3) * 0.06;
      }
      if (tier.userData.flag && !reducedMotion) {
        tier.userData.flag.rotation.y = Math.sin(t * 2.8) * 0.24 + 0.08;
        tier.userData.flag.scale.x = 1 + Math.sin(t * 2.1) * 0.09;
      }
      if (tier.userData.spinner && !reducedMotion) {
        tier.userData.spinner.rotation.y = t * 1.25;
        tier.userData.spinner.position.y += Math.sin(t * 2.1) * 0.0006;
      }
      if (tier.userData.haloRing && !reducedMotion) tier.userData.haloRing.rotation.z = t * 0.45;
      for (const gem of tier.userData.gems || []) {
        if (!reducedMotion) gem.rotation.y = t * 1.4;
      }
      for (const bob of tier.userData.bobbing || []) {
        if (!reducedMotion) bob.position.y = bob.userData.bob.baseY + Math.sin(t * 2.2 + bob.userData.bob.phase) * 0.035;
      }
      if (tier.userData.pulse) {
        const age = (performance.now() - tier.userData.pulse) / 750;
        if (age >= 1) {
          delete tier.userData.pulse;
        } else if (!reducedMotion) {
          const bounce = Math.sin(clamp(age, 0, 1) * Math.PI) * 0.07;
          tier.scale.set(1 + bounce * 0.45, 1 + bounce, 1 + bounce * 0.45);
        }
      } else if (!reducedMotion && tier.scale.x !== 1) {
        tier.scale.set(1, 1, 1);
      }
    }
    if (selectionRing && selectionRing.visible) {
      const p = 1 + (reducedMotion ? 0 : Math.sin(t * 4.2) * 0.045);
      const tier = tiers.get(selectedId);
      if (tier) {
        const s = tier.userData.width;
        selectionRing.scale.set(s * 0.78 * p, s * 0.86 * p, 1.2);
        selectionRing.position.y = tier.position.y + 0.2 + (reducedMotion ? 0 : Math.sin(t * 2.8) * 0.025);
        selectionRing.material.opacity = 0.72 + (reducedMotion ? 0 : Math.sin(t * 4.2) * 0.22);
      }
    }
    if (selectionPointer && selectionPointer.visible) {
      const tier = tiers.get(selectedId);
      if (tier) selectionPointer.position.set(0, tier.position.y + tier.userData.height + 0.06 + (reducedMotion ? 0 : Math.sin(t * 3.4) * 0.07), tier.userData.width * 0.56);
      if (!reducedMotion) selectionPointer.rotation.y = Math.sin(t * 1.8) * 0.22;
    }
    void dt;
  }

  function animateWorld(t, dt) {
    if (reducedMotion) return;
    for (const c of clouds) {
      const span = 18;
      c.group.position.x = c.baseX + Math.sin(t * c.speed * 0.35 + c.phase * 0.2) * 1.6;
      c.group.position.y += Math.sin(t * c.speed + c.phase) * 0.0009;
      if (c.group.position.x > span) c.group.position.x -= span * 2;
    }
    distant.forEach((g, i) => {
      g.position.y += Math.sin(t * 0.52 + i * 1.7) * 0.0009;
      g.rotation.y = Math.sin(t * 0.14 + i) * 0.08;
    });
    if (sparkles) {
      sparkles.rotation.y = t * 0.035;
      const arr = sparkles.geometry.attributes.position.array;
      for (let i = 0; i < sparkleCount; i++) {
        const base = sparkleBase[i];
        arr[i * 3] = Math.cos(base.a + t * base.speed) * base.r;
        arr[i * 3 + 1] = base.y + Math.sin(t * base.speed * 1.6 + base.phase) * 0.22;
        arr[i * 3 + 2] = Math.sin(base.a + t * base.speed) * base.r;
      }
      sparkles.geometry.attributes.position.needsUpdate = true;
    }
    updateParticles(dt);
    for (const q of celebrateQueue) {
      q.t += dt;
    }
    celebrateQueue = celebrateQueue.filter((q) => q.t < 1.1);
  }

  function updateCamera(t, dt) {
    const k = reducedMotion ? 1 : 1 - Math.pow(0.002, dt);
    cam.targetY = lerp(cam.targetY, cam.desiredTargetY, k);
    cam.radius = lerp(cam.radius, cam.desiredRadius, k);
    const idleYaw = reducedMotion ? 0 : Math.sin(t * 0.18) * 0.07;
    const px = (hoverPoint?.x ?? 0) * (reducedMotion ? 0 : 1);
    const py = (hoverPoint?.y ?? 0) * (reducedMotion ? 0 : 1);
    cam.yaw = lerp(cam.yaw, 0.4 + cam.userYaw + idleYaw + px * 0.085, 1 - Math.pow(0.006, dt));
    cam.pitch = lerp(cam.pitch, 0.2 + cam.userPitch - py * 0.045, 1 - Math.pow(0.006, dt));
    const cosP = Math.cos(cam.pitch);
    camera.position.set(
      Math.sin(cam.yaw) * cam.radius * cosP,
      cam.targetY + Math.sin(cam.pitch) * cam.radius,
      Math.cos(cam.yaw) * cam.radius * cosP,
    );
    camera.lookAt(0, cam.targetY, 0);
  }

  function renderOnce() {
    if (disposed) return;
    updateCamera(clock.t, 0.016);
    animateTower(clock.t, 0.016);
    animateWorld(clock.t, 0.016);
    renderer.render(scene, camera);
  }

  function frame(now) {
    if (!running || disposed) return;
    const dt = Math.min(0.05, Math.max(0.001, (now - lastNow) / 1000));
    lastNow = now;
    clock.t += dt;
    updateCamera(clock.t, dt);
    animateTower(clock.t, dt);
    animateWorld(clock.t, dt);
    renderer.render(scene, camera);
    raf = requestAnimationFrame(frame);
  }

  function start() {
    if (running || disposed) return;
    running = true;
    resize();
    if (reducedMotion) {
      running = false;
      renderOnce();
      return;
    }
    lastNow = performance.now();
    raf = requestAnimationFrame(frame);
  }

  function stop() {
    running = false;
    cancelAnimationFrame(raf);
  }

  function onVisibility() {
    if (document.hidden) {
      stop();
    } else if (!running && !disposed) {
      start();
    }
  }

  window.addEventListener('resize', resize);
  document.addEventListener('visibilitychange', onVisibility);
  const ro = typeof ResizeObserver !== 'undefined' ? new ResizeObserver(resize) : null;
  ro?.observe(canvas);

  return {
    setView,
    select,
    celebrate,
    start,
    stop,
    resize,
    dispose() {
      disposed = true;
      stop();
      window.removeEventListener('resize', resize);
      document.removeEventListener('visibilitychange', onVisibility);
      ro?.disconnect();
      canvas.removeEventListener('pointerdown', onPointerDown);
      canvas.removeEventListener('pointermove', onPointerMove);
      canvas.removeEventListener('pointerup', onPointerUp);
      canvas.removeEventListener('pointercancel', onPointerUp);
      canvas.removeEventListener('pointerleave', onPointerLeave);
      disposeTower();
      if (particles) {
        world.remove(particles.points);
        particles.points.geometry.dispose();
        particles.points.material.dispose();
        particles = null;
      }
      disposeTree(world);
      sunGlow.material.dispose();
      env.dispose();
      glowTex.dispose();
      blobTex.dispose();
      plazaTex.dispose();
      renderer.dispose();
      try { renderer.forceContextLoss(); } catch { /* ignore */ }
    },
  };
}

export function createTowerScene(canvas, options = {}) {
  if (!canvas) return null;
  if (!supportsWebGL2()) return createTowerScene2D(canvas, options);
  try {
    return createTower3D(canvas, options);
  } catch (error) {
    console.warn('Tower 3D unavailable, using 2D fallback:', error);
    return createTowerScene2D(canvas, options);
  }
}
