// Rocco the Raccoon, now a glossy 3D toy (Three.js / WebGL2, vendored locally) with his five outfits.
// He shares the line palette (sky cyan, warm cream, gold, pink) and floats on a transparent canvas over the boardwalk.
// No WebGL? A compact vector Rocco is rendered instead, and reduced-motion users get a still pose.

import * as THREE from '../../visual/vendor/three.module.min.js';
import {
  PALETTE, clamp, supportsWebGL2, createRenderer, createSkyEnvironment,
  createBlobShadowTexture, roundedBoxGeometry, createGlowTexture, disposeTree,
} from './gfx3d.js';

export const roccoOutfits = ['explorer', 'pirate', 'chef', 'builder', 'astro'];

const OUTFIT_CLASS = {
  explorer: 'outfit-explorer',
  pirate: 'outfit-pirate',
  chef: 'outfit-chef',
  builder: 'outfit-builder',
  astro: 'outfit-astro',
};

const instances = new WeakMap();

function fallbackSvg(outfit) {
  const o = OUTFIT_CLASS[outfit] ? outfit : 'explorer';
  const hat = {
    explorer: '<path d="M78 62 Q120 24 162 62 L170 72 H70 Z" fill="#3fbf63" stroke="#176b32" stroke-width="5"/><rect x="66" y="66" width="112" height="12" rx="6" fill="#2f9a4d" stroke="#176b32" stroke-width="4"/><circle cx="120" cy="65" r="9" fill="#ffd45c" stroke="#8a4a00" stroke-width="3"/>',
    pirate: '<path d="M72 70 Q120 18 168 70 Z" fill="#2c3752" stroke="#141b2b" stroke-width="5"/><circle cx="120" cy="64" r="10" fill="#fff6c2"/><path d="M80 70 H160" stroke="#ffd45c" stroke-width="6"/>',
    chef: '<rect x="86" y="34" width="68" height="30" rx="10" fill="#fffdf5" stroke="#b96508" stroke-width="4"/><circle cx="88" cy="38" r="16" fill="#fffdf5" stroke="#b96508" stroke-width="4"/><circle cx="120" cy="30" r="18" fill="#fffdf5" stroke="#b96508" stroke-width="4"/><circle cx="152" cy="38" r="16" fill="#fffdf5" stroke="#b96508" stroke-width="4"/>',
    builder: '<path d="M78 68 Q120 24 162 68 Z" fill="#ffd23f" stroke="#b96508" stroke-width="5"/><path d="M112 34 H128 V66 H112 Z" fill="#ffe98a" stroke="#b96508" stroke-width="3"/>',
    astro: '<circle cx="120" cy="96" r="72" fill="rgba(190,245,255,0.35)" stroke="#8ee7ff" stroke-width="7"/><path d="M120 42 V24" stroke="#fff" stroke-width="6" stroke-linecap="round"/><circle cx="120" cy="22" r="7" fill="#ff8fb8"/>',
  }[o];
  const body = o === 'builder'
    ? '<rect x="78" y="142" width="84" height="62" rx="20" fill="#ff8f3a" stroke="#8a3b00" stroke-width="4"/>'
    : `<ellipse cx="120" cy="176" rx="48" ry="50" fill="${o === 'pirate' ? '#b91f27' : o === 'astro' ? '#ff8f3a' : '#8397b8'}"/>`;
  return `<svg class="rocco-svg ${OUTFIT_CLASS[o]}" viewBox="0 0 240 300" xmlns="http://www.w3.org/2000/svg" aria-hidden="true">
    <ellipse cx="120" cy="264" rx="72" ry="16" fill="rgba(20,50,70,0.22)"/>
    <path d="M168 236 Q220 220 222 170 Q200 196 172 190 Z" fill="#44557a" stroke="#2c3752" stroke-width="5"/>
    <path d="M170 222 Q204 214 212 186" stroke="#b9c6db" stroke-width="13" stroke-linecap="round" fill="none"/>
    ${body}
    <ellipse cx="120" cy="182" rx="30" ry="34" fill="#fff1dc"/>
    <circle cx="120" cy="106" r="58" fill="#8397b8" stroke="#44557a" stroke-width="5"/>
    <path d="M70 70 L82 28 L104 62 Z M170 70 L158 28 L136 62 Z" fill="#8397b8" stroke="#44557a" stroke-width="5"/>
    <ellipse cx="84" cy="48" rx="8" ry="12" fill="#ff9cb5"/><ellipse cx="156" cy="48" rx="8" ry="12" fill="#ff9cb5"/>
    <ellipse cx="92" cy="104" rx="24" ry="19" fill="#2c3752"/><ellipse cx="148" cy="104" rx="24" ry="19" fill="#2c3752"/>
    <circle cx="96" cy="103" r="11" fill="#fff"/><circle cx="144" cy="103" r="11" fill="#fff"/>
    <circle cx="98" cy="105" r="6" fill="#182238"/><circle cx="146" cy="105" r="6" fill="#182238"/>
    <circle cx="100" cy="102" r="2.5" fill="#fff"/><circle cx="148" cy="102" r="2.5" fill="#fff"/>
    <ellipse cx="120" cy="130" rx="28" ry="21" fill="#fff1dc"/>
    <ellipse cx="120" cy="121" rx="10" ry="8" fill="#3c2b3f"/>
    <path d="M108 138 Q120 148 132 138" fill="none" stroke="#4a2a09" stroke-width="4" stroke-linecap="round"/>
    ${hat}
  </svg>`;
}

function mat(color, opts = {}) {
  return new THREE.MeshPhysicalMaterial({
    color: new THREE.Color(color),
    roughness: opts.roughness ?? 0.38,
    metalness: opts.metalness ?? 0,
    clearcoat: opts.clearcoat ?? 0.75,
    clearcoatRoughness: opts.clearcoatRoughness ?? 0.16,
    envMapIntensity: opts.envMapIntensity ?? 0.58,
    ...opts,
  });
}

function mesh(parent, geometry, material, x = 0, y = 0, z = 0, scale = null, rotation = null) {
  const m = new THREE.Mesh(geometry, material);
  m.position.set(x, y, z);
  if (scale) {
    if (Array.isArray(scale)) m.scale.set(scale[0], scale[1], scale[2]);
    else m.scale.setScalar(scale);
  }
  if (rotation) m.rotation.set(rotation[0], rotation[1], rotation[2]);
  parent.add(m);
  return m;
}

function buildRoccoModel(mats) {
  const root = new THREE.Group();
  const body = new THREE.Group();
  root.add(body);

  // torso + belly
  mesh(body, new THREE.SphereGeometry(0.62, 28, 22), mats.furMid, 0, 0.68, 0, [1, 1.08, 0.86]);
  mesh(body, new THREE.SphereGeometry(0.42, 24, 18), mats.belly, 0, 0.64, 0.3, [0.95, 1.05, 0.62]);
  // legs + feet
  for (const side of [-1, 1]) {
    mesh(body, new THREE.SphereGeometry(0.25, 18, 14), mats.furMid, side * 0.27, 0.23, 0.06, [0.9, 0.95, 1.05]);
    mesh(body, new THREE.SphereGeometry(0.2, 16, 12), mats.furDark, side * 0.27, 0.11, 0.27, [1.05, 0.65, 1.25]);
  }
  // arms
  const armL = new THREE.Group();
  armL.position.set(-0.56, 0.82, 0.08);
  armL.rotation.z = 0.55;
  const armR = new THREE.Group();
  armR.position.set(0.56, 0.82, 0.08);
  armR.rotation.z = -0.55;
  for (const [arm, side] of [[armL, -1], [armR, 1]]) {
    mesh(arm, new THREE.SphereGeometry(0.2, 16, 12), mats.furMid, 0, -0.18, 0, [0.8, 1.45, 0.8]);
    mesh(arm, new THREE.SphereGeometry(0.16, 16, 12), mats.furDark, 0, -0.42, 0.03, [1, 0.9, 1]);
    mesh(arm, new THREE.SphereGeometry(0.11, 12, 10), mats.belly, 0, -0.46, 0.12, [1, 0.8, 0.7]);
    body.add(arm);
    void side;
  }

  // striped chunky tail
  const tail = new THREE.Group();
  tail.position.set(0.38, 0.42, -0.28);
  const tailPts = [[0.08, 0.0, -0.05, 0.2], [0.34, 0.16, -0.14, 0.25], [0.58, 0.4, -0.2, 0.27], [0.74, 0.7, -0.22, 0.26], [0.78, 1.0, -0.18, 0.22], [0.68, 1.24, -0.1, 0.17]];
  tailPts.forEach(([x, y, z, r], i) => {
    mesh(tail, new THREE.SphereGeometry(r, 16, 12), i % 2 === 0 ? mats.furMid : mats.furDeep, x, y, z, [1, 1.05, 1]);
  });
  mesh(tail, new THREE.SphereGeometry(0.13, 12, 10), mats.furDeep, 0.62, 1.36, -0.04);
  body.add(tail);

  // head
  const head = new THREE.Group();
  head.position.set(0, 1.42, 0.04);
  root.add(head);
  mesh(head, new THREE.SphereGeometry(0.76, 32, 24), mats.furMid, 0, 0, 0, [1.04, 0.94, 0.95]);
  // cheek fluff
  for (const side of [-1, 1]) {
    mesh(head, new THREE.SphereGeometry(0.3, 16, 12), mats.furLight, side * 0.55, -0.19, 0.28, [0.85, 0.82, 0.85]);
    mesh(head, new THREE.SphereGeometry(0.14, 12, 10), mats.furLight, side * 0.7, -0.3, 0.32, [1, 0.8, 0.9], [0, 0, side * -0.5]);
  }
  // ears
  const ears = [];
  for (const side of [-1, 1]) {
    const ear = new THREE.Group();
    ear.position.set(side * 0.62, 0.52, 0.02);
    ear.rotation.z = side * -0.4;
    mesh(ear, new THREE.ConeGeometry(0.25, 0.54, 18), mats.furMid, 0, 0.18, 0, [1, 1, 0.72]);
    mesh(ear, new THREE.ConeGeometry(0.15, 0.34, 14), mats.pink, 0, 0.17, 0.11, [1, 1, 0.55]);
    head.add(ear);
    ears.push(ear);
  }
  // bandit mask + forehead stripe
  for (const side of [-1, 1]) {
    mesh(head, new THREE.SphereGeometry(0.28, 20, 14), mats.furDeep, side * 0.28, 0.06, 0.55, [1.05, 0.78, 0.42], [0, 0, side * 0.16]);
    mesh(head, new THREE.SphereGeometry(0.12, 12, 10), mats.furLight, side * 0.27, 0.3, 0.6, [1.15, 0.42, 0.45], [0, 0, side * 0.22]);
  }
  mesh(head, new THREE.SphereGeometry(0.18, 14, 12), mats.furDeep, 0, 0.28, 0.62, [0.55, 1.05, 0.42]);
  // eyes
  const eyes = [];
  for (const side of [-1, 1]) {
    const eye = new THREE.Group();
    eye.position.set(side * 0.27, 0.06, 0.66);
    mesh(eye, new THREE.SphereGeometry(0.17, 18, 14), mats.white, 0, 0, 0, [0.92, 1.12, 0.55]);
    mesh(eye, new THREE.SphereGeometry(0.115, 16, 12), mats.iris, 0, -0.005, 0.07, [0.9, 1.1, 0.5]);
    mesh(eye, new THREE.SphereGeometry(0.06, 14, 10), mats.pupil, 0, 0.0, 0.11, [0.95, 1.05, 0.45]);
    mesh(eye, new THREE.SphereGeometry(0.035, 10, 8), mats.white, -0.035, 0.05, 0.15);
    mesh(eye, new THREE.SphereGeometry(0.018, 8, 6), mats.white, 0.035, -0.035, 0.15);
    head.add(eye);
    eyes.push(eye);
  }
  // muzzle, nose, smile, blush, whiskers
  mesh(head, new THREE.SphereGeometry(0.36, 24, 18), mats.belly, 0, -0.2, 0.52, [1, 0.82, 0.78]);
  mesh(head, new THREE.SphereGeometry(0.36, 24, 18), mats.belly, 0, -0.27, 0.48, [0.86, 0.62, 0.7]);
  mesh(head, new THREE.SphereGeometry(0.115, 18, 14), mats.nose, 0, -0.09, 0.84, [1.12, 0.85, 0.9]);
  mesh(head, new THREE.SphereGeometry(0.03, 8, 6), mats.white, -0.035, -0.06, 0.94, [1, 0.6, 0.5]);
  const mouth = new THREE.Mesh(new THREE.TorusGeometry(0.11, 0.02, 8, 22, Math.PI * 0.9), mats.ink);
  mouth.position.set(0, -0.27, 0.83);
  mouth.rotation.set(-0.12, 0, Math.PI * 1.05);
  head.add(mouth);
  mesh(head, new THREE.CylinderGeometry(0.016, 0.016, 0.12, 6), mats.ink, 0, -0.19, 0.88, null, [0.2, 0, 0]);
  for (const side of [-1, 1]) {
    mesh(head, new THREE.SphereGeometry(0.13, 14, 10), mats.blush, side * 0.47, -0.17, 0.5, [1, 0.62, 0.35]);
    for (let w = 0; w < 2; w++) {
      const whisker = mesh(head, new THREE.CylinderGeometry(0.009, 0.009, 0.36, 5), mats.whisker, side * 0.5, -0.22 - w * 0.06, 0.72, null, [0, 0, side * (Math.PI / 2 + 0.25 - w * 0.32)]);
      whisker.rotation.y = side * -0.35;
    }
  }
  // little hair tuft
  mesh(head, new THREE.SphereGeometry(0.12, 12, 10), mats.furLight, 0.02, 0.68, 0.12, [1, 0.75, 0.9]);
  mesh(head, new THREE.SphereGeometry(0.09, 10, 8), mats.furMid, -0.12, 0.67, 0.14, [1, 0.7, 0.9]);

  return { root, body, head, armL, armR, tail, ears, eyes, mouth };
}

function buildOutfits(model, mats) {
  const { root, body, head } = model;
  const outfits = {};
  const add = (parent, tag, geo, material, x, y, z, scale, rotation) => {
    const m = mesh(parent, geo, material, x, y, z, scale, rotation);
    m.userData.outfit = tag;
    return m;
  };
  const group = (name) => {
    const g = new THREE.Group();
    g.name = OUTFIT_CLASS[name];
    g.visible = false;
    root.add(g);
    return g;
  };

  // Explorer: green cap, badge, satchel
  const explorer = group('explorer');
  const cap = new THREE.Group();
  cap.position.set(0, 0.52, 0.02);
  cap.rotation.x = -0.09;
  add(cap, 'explorer', new THREE.SphereGeometry(0.84, 28, 18, 0, Math.PI * 2, 0, Math.PI * 0.58), mats.capGreen, 0, 0, 0, [1.02, 0.7, 1.0]);
  add(cap, 'explorer', new THREE.SphereGeometry(0.74, 22, 14, 0, Math.PI * 2, 0, Math.PI * 0.46), mats.capGreenLight, 0, 0.03, -0.02, [1.0, 0.8, 0.98]);
  add(cap, 'explorer', new THREE.CylinderGeometry(0.56, 0.78, 0.075, 28), mats.capGreenDark, 0, -0.02, 0.47, [1.1, 1, 0.72], [0.14, 0, 0]);
  add(cap, 'explorer', new THREE.CylinderGeometry(0.085, 0.085, 0.05, 18), mats.gold, 0, 0.13, 0.8, null, [Math.PI / 2, 0, 0]);
  add(cap, 'explorer', new THREE.SphereGeometry(0.055, 12, 10), mats.goldPale, 0, 0.13, 0.84);
  head.add(cap);
  const satchel = new THREE.Group();
  add(satchel, 'explorer', roundedBoxGeometry(0.13, 1.36, 0.085, 0.05), mats.bagStrap, 0.01, 0.7, 0.58, null, [0.04, 0, 0.66]);
  add(satchel, 'explorer', roundedBoxGeometry(0.13, 1.05, 0.07, 0.05), mats.bagStrap, 0.02, 0.74, -0.44, null, [-0.04, 0, -0.66]);
  add(satchel, 'explorer', roundedBoxGeometry(0.34, 0.3, 0.18, 0.07), mats.bag, 0.66, 0.4, 0.12, null, [0, 0.3, -0.1]);
  add(satchel, 'explorer', roundedBoxGeometry(0.36, 0.12, 0.2, 0.05), mats.bagFlap, 0.66, 0.5, 0.13, null, [0, 0.3, -0.1]);
  add(satchel, 'explorer', new THREE.SphereGeometry(0.045, 10, 8), mats.gold, 0.7, 0.42, 0.24);
  body.add(satchel);
  outfits.explorer = [explorer, cap, satchel];

  // Pirate: tricorn hat, eyepatch, red sash
  const pirate = group('pirate');
  const hat = new THREE.Group();
  hat.position.set(0, 0.55, 0.02);
  hat.rotation.x = -0.06;
  add(hat, 'pirate', new THREE.CylinderGeometry(0.72, 0.85, 0.11, 26), mats.pirateDark, 0, 0, 0, [1.1, 1, 0.95]);
  add(hat, 'pirate', new THREE.ConeGeometry(0.8, 0.3, 20), mats.pirateDark, 0, 0.18, 0.0, [1.1, 1, 0.9]);
  add(hat, 'pirate', new THREE.TorusGeometry(0.65, 0.055, 8, 30), mats.gold, 0, 0.04, 0.06, null, [Math.PI / 2, 0, 0]);
  add(hat, 'pirate', new THREE.SphereGeometry(0.095, 12, 10), mats.bone, 0, 0.19, 0.6);
  head.add(hat);
  const patch = new THREE.Group();
  add(patch, 'pirate', roundedBoxGeometry(0.3, 0.27, 0.06, 0.08), mats.patch, -0.27, 0.07, 0.76);
  const patchStrap = new THREE.Mesh(new THREE.TorusGeometry(0.84, 0.028, 6, 34), mats.patch);
  patchStrap.rotation.set(0, 0, 0.42);
  patchStrap.position.set(0, 0.02, 0.04);
  patch.add(patchStrap);
  head.add(patch);
  const sash = new THREE.Mesh(new THREE.TorusGeometry(0.62, 0.06, 8, 28), mats.pirateRed);
  sash.position.set(0, 0.74, 0.02);
  sash.rotation.set(Math.PI / 2, 0.28, 0.55);
  sash.scale.set(1, 1.03, 0.6);
  pirate.add(sash);
  outfits.pirate = [pirate, hat, patch];

  // Builder: yellow hard hat, orange vest
  const builder = group('builder');
  const hardHat = new THREE.Group();
  hardHat.position.set(0, 0.5, 0.02);
  add(hardHat, 'builder', new THREE.SphereGeometry(0.84, 28, 18, 0, Math.PI * 2, 0, Math.PI * 0.58), mats.hatYellow, 0, 0, 0, [1.02, 0.7, 1.02]);
  add(hardHat, 'builder', new THREE.CylinderGeometry(0.56, 0.78, 0.075, 28), mats.hatYellowDark, 0, -0.02, 0.45, [1.1, 1, 0.74], [0.12, 0, 0]);
  add(hardHat, 'builder', roundedBoxGeometry(0.15, 0.075, 0.78, 0.04), mats.hatYellowLight, 0, 0.56, 0.08, null, [-0.07, 0, 0]);
  head.add(hardHat);
  const vest = new THREE.Group();
  for (const side of [-1, 1]) {
    add(vest, 'builder', roundedBoxGeometry(0.25, 0.56, 0.16, 0.075), mats.vestOrange, side * 0.29, 0.7, 0.47, null, [0, side * -0.32, side * 0.05]);
    add(vest, 'builder', roundedBoxGeometry(0.23, 0.075, 0.17, 0.03), mats.vestStripe, side * 0.29, 0.56, 0.5, null, [0, side * -0.32, side * 0.05]);
    add(vest, 'builder', roundedBoxGeometry(0.2, 0.075, 0.17, 0.03), mats.vestStripe, side * 0.3, 0.72, 0.51, null, [0, side * -0.32, side * 0.05]);
  }
  add(vest, 'builder', roundedBoxGeometry(0.7, 0.56, 0.16, 0.07), mats.vestOrangeDark, 0, 0.7, -0.44);
  const belt = new THREE.Mesh(new THREE.TorusGeometry(0.58, 0.055, 8, 28), mats.bag);
  belt.position.set(0, 0.4, 0);
  belt.rotation.x = Math.PI / 2;
  belt.scale.set(1, 1, 0.86);
  vest.add(belt);
  add(vest, 'builder', new THREE.SphereGeometry(0.09, 12, 10), mats.gold, 0, 0.4, 0.5, [1, 0.75, 0.5]);
  body.add(vest);
  outfits.builder = [builder, hardHat, vest];

  // Chef: tall toque, apron, neckerchief
  const chef = group('chef');
  const toque = new THREE.Group();
  toque.position.set(0, 0.55, 0.02);
  add(toque, 'chef', new THREE.CylinderGeometry(0.58, 0.66, 0.26, 24), mats.chefWhite, 0, 0.14, 0);
  add(toque, 'chef', new THREE.TorusGeometry(0.62, 0.07, 8, 26), mats.chefBand, 0, 0.01, 0, null, [Math.PI / 2, 0, 0]);
  for (const [x, y, z, r] of [[-0.34, 0.34, 0.02, 0.29], [0.0, 0.4, 0.0, 0.33], [0.34, 0.34, 0.02, 0.29], [0.15, 0.33, 0.22, 0.25]]) {
    add(toque, 'chef', new THREE.SphereGeometry(r, 18, 14), mats.chefWhite, x, y, z);
  }
  head.add(toque);
  const apron = new THREE.Group();
  add(apron, 'chef', roundedBoxGeometry(0.72, 0.72, 0.12, 0.16), mats.chefApron, 0, 0.72, 0.42);
  add(apron, 'chef', roundedBoxGeometry(0.34, 0.2, 0.1, 0.06), mats.chefApronShade, 0, 0.55, 0.49);
  for (const side of [-1, 1]) {
    add(apron, 'chef', new THREE.TorusGeometry(0.28, 0.035, 8, 18), mats.chefApron, side * 0.27, 1.04, 0.2, null, [0.2, side * 0.4, 0]);
  }
  const scarf = new THREE.Mesh(new THREE.TorusGeometry(0.44, 0.07, 8, 24), mats.pirateRed);
  scarf.position.set(0, 1.06, 0.02);
  scarf.rotation.x = Math.PI / 2;
  body.add(scarf);
  body.add(apron);
  outfits.chef = [chef, toque, apron];

  // Astro: glass bubble helmet, suit collar, antenna
  const astro = group('astro');
  const helmet = new THREE.Group();
  add(helmet, 'astro', new THREE.SphereGeometry(0.98, 30, 22), mats.helmetGlass, 0, 1.34, 0.03);
  add(helmet, 'astro', new THREE.TorusGeometry(0.7, 0.095, 10, 32), mats.astroOrange, 0, 0.84, 0.02, null, [Math.PI / 2, 0, 0]);
  add(helmet, 'astro', new THREE.CylinderGeometry(0.03, 0.03, 0.3, 8), mats.astroMetal, 0.54, 2.18, 0.02);
  add(helmet, 'astro', new THREE.SphereGeometry(0.085, 12, 10), mats.crystalPink, 0.54, 2.36, 0.02);
  root.add(helmet);
  const suit = new THREE.Group();
  add(suit, 'astro', roundedBoxGeometry(0.5, 0.34, 0.16, 0.08), mats.astroChest, 0, 0.66, 0.52);
  add(suit, 'astro', new THREE.SphereGeometry(0.07, 10, 8), mats.crystalBlue, -0.14, 0.71, 0.61);
  add(suit, 'astro', new THREE.SphereGeometry(0.055, 10, 8), mats.crystalPink, 0.04, 0.69, 0.61);
  add(suit, 'astro', new THREE.SphereGeometry(0.055, 10, 8), mats.hatYellow, 0.18, 0.65, 0.61);
  body.add(suit);
  outfits.astro = [astro, helmet, suit];

  return outfits;
}

function createRocco3D(host, outfit) {
  const canvas = document.createElement('canvas');
  canvas.className = 'rocco-canvas';
  canvas.setAttribute('aria-hidden', 'true');
  host.replaceChildren(canvas);
  host.classList.add('has-3d');
  const renderer = createRenderer(canvas, { alpha: true, shadows: false, dprMax: 2, exposure: 0.9 });
  const scene = new THREE.Scene();
  const env = createSkyEnvironment(renderer, {
    top: '#7fe8ff', mid: '#2bb7ff', horizon: '#fff6df', bottom: '#ffd9a8', sun: true,
  });
  scene.environment = env.environment;

  const camera = new THREE.PerspectiveCamera(27, 0.82, 0.1, 40);
  camera.position.set(0, 1.3, 6.65);
  camera.lookAt(0, 1.22, 0);

  scene.add(new THREE.HemisphereLight(0xe6fbff, 0xffd7ad, 0.68));
  const key = new THREE.DirectionalLight(0xfff0d2, 2.15);
  key.position.set(3.0, 4.6, 4.2);
  scene.add(key);
  const rim = new THREE.DirectionalLight(0xffa6cf, 0.85);
  rim.position.set(-3.2, 2.4, -2.8);
  scene.add(rim);
  const fill = new THREE.DirectionalLight(0x7fe2ff, 0.38);
  fill.position.set(-2.4, 1.2, 3.2);
  scene.add(fill);

  const mats = {
    furLight: mat(PALETTE.furLight, { roughness: 0.42 }),
    furMid: mat(PALETTE.furMid, { roughness: 0.44 }),
    furDark: mat(PALETTE.furDark, { roughness: 0.46 }),
    furDeep: mat(PALETTE.furDeep, { roughness: 0.5 }),
    belly: mat(PALETTE.belly, { roughness: 0.5, clearcoat: 0.35 }),
    white: mat('#ffffff', { roughness: 0.22, clearcoat: 0.9 }),
    iris: mat('#3e7fd6', { roughness: 0.16, clearcoat: 1 }),
    pupil: mat(PALETTE.eye, { roughness: 0.12, clearcoat: 1 }),
    nose: mat('#4a3340', { roughness: 0.24, clearcoat: 0.9 }),
    blush: mat('#ff9bb8', { roughness: 0.5, transparent: true, opacity: 0.55 }),
    whisker: new THREE.MeshStandardMaterial({ color: new THREE.Color('#f4f7ff'), roughness: 0.6, transparent: true, opacity: 0.75 }),
    ink: mat('#3c2530', { roughness: 0.45 }),
    pink: mat(PALETTE.pinkLight, { roughness: 0.4 }),
    gold: mat(PALETTE.gold, { roughness: 0.22, metalness: 0.65 }),
    goldPale: mat(PALETTE.goldLight, { roughness: 0.3 }),
    capGreen: mat('#3fbf63', { roughness: 0.4 }),
    capGreenDark: mat('#2b9850', { roughness: 0.42 }),
    capGreenLight: mat('#6fe08c', { roughness: 0.38 }),
    bag: mat('#b7743a', { roughness: 0.55, clearcoat: 0.3 }),
    bagFlap: mat('#d6954f', { roughness: 0.5, clearcoat: 0.35 }),
    bagStrap: mat('#8a5327', { roughness: 0.6, clearcoat: 0.2 }),
    pirateDark: mat('#2c3752', { roughness: 0.48 }),
    pirateRed: mat(PALETTE.red, { roughness: 0.45 }),
    bone: mat('#fff6e0', { roughness: 0.4 }),
    patch: mat('#1a2132', { roughness: 0.4 }),
    hatYellow: mat('#ffd23f', { roughness: 0.3, clearcoat: 0.8 }),
    hatYellowDark: mat('#f0aa1c', { roughness: 0.35 }),
    hatYellowLight: mat('#fff0a0', { roughness: 0.3 }),
    vestOrange: mat('#ff8f3a', { roughness: 0.42 }),
    vestOrangeDark: mat('#e46f1c', { roughness: 0.45 }),
    vestStripe: mat('#fff4a8', { roughness: 0.3 }),
    chefWhite: mat('#fffdf5', { roughness: 0.42 }),
    chefBand: mat('#ffe9c2', { roughness: 0.45 }),
    chefApron: mat('#fffdf5', { roughness: 0.48, clearcoat: 0.3 }),
    chefApronShade: mat('#ffeecb', { roughness: 0.5 }),
    helmetGlass: new THREE.MeshPhysicalMaterial({ color: new THREE.Color('#d6f9ff'), roughness: 0.04, metalness: 0, clearcoat: 1, transparent: true, opacity: 0.26, depthWrite: false }),
    astroOrange: mat('#ff8f3a', { roughness: 0.35 }),
    astroMetal: mat('#dfe9f5', { roughness: 0.22, metalness: 0.55 }),
    astroChest: mat('#f6f9ff', { roughness: 0.4 }),
    crystalPink: mat(PALETTE.pinkLight, { roughness: 0.12, clearcoat: 1, emissive: new THREE.Color('#ff5e9e'), emissiveIntensity: 0.45 }),
    crystalBlue: mat(PALETTE.blueLight, { roughness: 0.12, clearcoat: 1, emissive: new THREE.Color('#28c8ff'), emissiveIntensity: 0.45 }),
  };

  const model = buildRoccoModel(mats);
  const outfits = buildOutfits(model, mats);
  const holder = new THREE.Group();
  holder.add(model.root);
  holder.scale.setScalar(1.04);
  holder.position.y = -0.04;
  scene.add(holder);

  const blobTex = createBlobShadowTexture();
  const blob = new THREE.Mesh(new THREE.PlaneGeometry(2.0, 1.1), new THREE.MeshBasicMaterial({ map: blobTex, transparent: true, depthWrite: false, opacity: 0.72 }));
  blob.rotation.x = -Math.PI / 2;
  blob.position.set(0, 0.02, 0);
  scene.add(blob);
  const glowTex = createGlowTexture('#ffffff');
  const glow = new THREE.Sprite(new THREE.SpriteMaterial({ map: glowTex, color: new THREE.Color('#fff3b0'), transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, opacity: 0.16 }));
  glow.scale.set(3.2, 3.2, 1);
  glow.position.set(0, 1.1, -0.8);
  scene.add(glow);

  const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches ?? false;
  let currentOutfit = null;
  let outfitBounce = 0;
  let running = false;
  let visible = true;
  let raf = 0;
  let lastNow = performance.now();
  let t = 0;
  let disposed = false;
  let width = 1;
  let height = 1;
  const pointer = { x: 0, y: 0 };
  const state = { blinkAt: 2.6, blinking: 0, waveAt: 4.2, waving: 0, earTwitch: 0 };

  function setOutfit(name) {
    const key = OUTFIT_CLASS[name] ? name : 'explorer';
    if (currentOutfit === key) return;
    currentOutfit = key;
    host.dataset.outfit = key;
    for (const [outfitName, nodes] of Object.entries(outfits)) {
      const on = outfitName === key;
      for (const node of nodes) node.visible = on;
    }
    outfitBounce = 1;
    if (reducedMotion) pose(0);
    else if (!running) renderOnce();
  }

  function resize() {
    if (disposed) return;
    const w = host.clientWidth || 120;
    width = Math.max(1, w);
    height = Math.max(1, Math.round(w * 1.22));
    canvas.style.width = '100%';
    canvas.style.height = 'auto';
    renderer.setPixelRatio(Math.min(2, window.devicePixelRatio || 1));
    renderer.setSize(width, height, false);
    camera.aspect = width / height;
    camera.updateProjectionMatrix();
    if (!running) renderOnce();
  }

  function pose(now) {
    const idle = reducedMotion ? 0 : Math.sin(t * 1.75) * 0.028;
    const bounce = outfitBounce > 0 ? Math.sin(clamp(outfitBounce, 0, 1) * Math.PI) * 0.11 : 0;
    model.root.position.y = idle + bounce;
    model.root.rotation.z = reducedMotion ? 0 : Math.sin(t * 0.9 + 0.4) * 0.018;
    model.head.rotation.y = (reducedMotion ? 0 : clamp(pointer.x, -1, 1) * 0.26) + (reducedMotion ? 0 : Math.sin(t * 0.62) * 0.07);
    model.head.rotation.x = reducedMotion ? -0.02 : clamp(pointer.y, -1, 1) * 0.1 + Math.sin(t * 0.8 + 1.1) * 0.025;
    model.head.rotation.z = reducedMotion ? 0 : Math.sin(t * 0.73) * 0.035;
    model.tail.rotation.z = reducedMotion ? 0.06 : 0.08 + Math.sin(t * 2.1) * 0.13;
    model.tail.rotation.x = reducedMotion ? 0 : Math.sin(t * 1.4 + 0.7) * 0.06;
    const wave = state.waving > 0 && !reducedMotion ? Math.sin(t * 7.5) * 0.18 - 0.45 : 0;
    model.armL.rotation.z = 0.55 + (reducedMotion ? 0 : Math.sin(t * 1.6) * 0.035);
    model.armR.rotation.z = -0.55 + wave;
    const twitch = state.earTwitch > 0 ? Math.sin(state.earTwitch * 18) * 0.12 : 0;
    model.ears[0].rotation.z = 0.28 + twitch;
    model.ears[1].rotation.z = -0.28 - (state.earTwitch > 0.2 ? twitch * 0.6 : 0);
    const blink = state.blinking > 0 ? 0.12 + Math.abs(Math.sin(state.blinking * Math.PI * 2.2)) * 0.88 : 1;
    for (const eye of model.eyes) eye.scale.y = blink;
    glow.material.opacity = reducedMotion ? 0.16 : 0.13 + Math.sin(t * 1.3) * 0.035;
    void now;
  }

  function update(dt) {
    t += dt;
    outfitBounce = Math.max(0, outfitBounce - dt * 2.6);
    if (outfitBounce === 0 && !reducedMotion) outfitBounce = 0;
    state.blinkAt -= dt;
    if (state.blinkAt <= 0) {
      state.blinkAt = 3.2 + Math.random() * 2.4;
      state.blinking = 0.14;
    }
    if (state.blinking > 0) state.blinking = Math.max(0, state.blinking - dt);
    state.waveAt -= dt;
    if (state.waveAt <= 0) {
      state.waveAt = 6.5 + Math.random() * 4.5;
      state.waving = 1.4;
    }
    if (state.waving > 0) state.waving = Math.max(0, state.waving - dt);
    if (Math.random() < dt * 0.35) state.earTwitch = 0.35;
    if (state.earTwitch > 0) state.earTwitch = Math.max(0, state.earTwitch - dt);
  }

  function renderOnce() {
    if (disposed) return;
    pose(t);
    renderer.render(scene, camera);
  }

  function frame(now) {
    if (!running || disposed) return;
    const dt = Math.min(0.05, Math.max(0.001, (now - lastNow) / 1000));
    lastNow = now;
    update(dt);
    pose(now);
    renderer.render(scene, camera);
    raf = requestAnimationFrame(frame);
  }

  function start() {
    if (running || disposed || !visible || reducedMotion) return;
    running = true;
    lastNow = performance.now();
    raf = requestAnimationFrame(frame);
  }

  function stop() {
    running = false;
    cancelAnimationFrame(raf);
  }

  function onPointerMove(event) {
    const rect = host.getBoundingClientRect();
    if (rect.width <= 0 || rect.height <= 0) return;
    pointer.x = clamp(((event.clientX - rect.left) / rect.width) * 2 - 1, -1, 1) * 0.7 + clamp((event.clientX / window.innerWidth) * 2 - 1, -1, 1) * 0.5;
    pointer.y = clamp(-(((event.clientY - rect.top) / rect.height) * 2 - 1), -1, 1) * 0.4;
  }

  function onVisibility() {
    if (document.hidden) stop();
    else start();
  }

  const io = typeof IntersectionObserver !== 'undefined' ? new IntersectionObserver((entries) => {
    visible = entries.some((e) => e.isIntersecting);
    if (visible && !document.hidden) start();
    else stop();
  }) : null;
  const ro = typeof ResizeObserver !== 'undefined' ? new ResizeObserver(resize) : null;

  setOutfit(outfit);
  resize();
  requestAnimationFrame(() => { resize(); start(); if (reducedMotion) renderOnce(); });
  io?.observe(host);
  ro?.observe(host);
  window.addEventListener('pointermove', onPointerMove, { passive: true });
  window.addEventListener('resize', resize);
  document.addEventListener('visibilitychange', onVisibility);

  return {
    setOutfit,
    dispose() {
      disposed = true;
      stop();
      io?.disconnect();
      ro?.disconnect();
      window.removeEventListener('pointermove', onPointerMove);
      window.removeEventListener('resize', resize);
      document.removeEventListener('visibilitychange', onVisibility);
      disposeTree(scene);
      for (const m of Object.values(mats)) m.dispose?.();
      env.dispose();
      blobTex.dispose();
      glowTex.dispose();
      renderer.dispose();
      try { renderer.forceContextLoss(); } catch { /* ignore */ }
      host.classList.remove('has-3d');
      try { host.__rocco = null; } catch { /* ignore */ }
    },
  };
}

export function mountRocco(host, outfit = 'explorer') {
  if (!host) return;
  const existing = instances.get(host);
  if (existing) {
    existing.setOutfit(outfit);
    return;
  }
  if (!supportsWebGL2()) {
    host.classList.remove('has-3d');
    host.dataset.outfit = outfit;
    host.innerHTML = fallbackSvg(outfit);
    instances.set(host, { setOutfit(name) { host.dataset.outfit = name; host.innerHTML = fallbackSvg(name); }, dispose() { host.replaceChildren(); } });
    return;
  }
  try {
    const instance = createRocco3D(host, outfit);
    instances.set(host, instance);
  } catch (error) {
    console.warn('Rocco 3D unavailable, using vector fallback:', error);
    host.classList.remove('has-3d');
    host.dataset.outfit = outfit;
    host.innerHTML = fallbackSvg(outfit);
    instances.set(host, { setOutfit(name) { host.dataset.outfit = name; host.innerHTML = fallbackSvg(name); }, dispose() { host.replaceChildren(); } });
  }
}

export function setRoccoOutfit(host, outfit = 'explorer') {
  if (!host) return;
  const instance = instances.get(host);
  if (instance) {
    instance.setOutfit(outfit);
    return;
  }
  host.dataset.outfit = outfit;
  if (!host.querySelector('svg, canvas')) {
    mountRocco(host, outfit);
  }
}

// Re-export a small helper for tests and tooling that need the canonical list.
export function roccoOutfitClass(name) {
  return OUTFIT_CLASS[name] ?? OUTFIT_CLASS.explorer;
}

