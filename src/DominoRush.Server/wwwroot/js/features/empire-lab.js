// Empire lab: fixed sample views (levels, tiers, themes, palettes, variants) drawn with the game's Empire scene code.
// registry.js first: it owns the feature list, so the screens it imports evaluate before it (as in the game).
import './registry.js';
import { drawEmpire } from './empire-scene.js';

const IDS = ['Palace', 'Gardens', 'Bridges', 'LightningTower', 'LegacyTemple', 'ChainReactor', 'Statues'];
const LAYERS = [['base', 1], ['towers', 2], ['statues', 4], ['effects', 6]];

function sample(title, themeId, paletteVariant, variantId, levels, inTier = IDS.length) {
  return {
    title,
    view: {
      world: { themeId, paletteVariant, displayName: title },
      buildings: IDS.map((id, i) => ({
        id,
        displayName: id,
        level: levels[i] || 0,
        inTier: i < inTier,
        variantId,
        layers: LAYERS.filter(([, at]) => (levels[i] || 0) >= at).map(([layer]) => layer),
      })),
    },
  };
}

const SAMPLES = [
  sample('Empire I: Meadow, first levels', 'meadow', 'day', 'classic', [1, 1, 0, 2], 4),
  sample('Empire I: Meadow complete', 'meadow', 'day', 'classic', [3, 3, 3, 3], 4),
  sample('Empire II: Golden Temple, festival', 'golden-temple', 'festival', 'royal', [5, 4, 5, 5, 2, 5], 6),
  sample('Empire III: Frozen Kingdom, night', 'frozen-kingdom', 'night', 'crystal', [7, 7, 6, 7, 7, 7, 6]),
  sample('Generated: Space Invasion, dusk', 'space-invasion', 'dusk', 'lantern', [9, 8, 9, 9, 9, 9, 9]),
  sample('Generated: Dragon Awakening, day', 'dragon-awakening', 'day', 'mossy', [11, 10, 11, 9, 11, 11, 11]),
  sample('Generated: Meadow, banners', 'meadow', 'dusk', 'banner', [6, 6, 6, 6, 6, 6, 6]),
];

const grid = document.getElementById('empire-lab-grid');
for (const { title, view } of SAMPLES) {
  const figure = document.createElement('figure');
  figure.className = 'empire-lab-item card-paper';
  const canvas = document.createElement('canvas');
  const width = 560;
  const height = 240;
  canvas.width = width * 2;
  canvas.height = height * 2;
  canvas.style.width = `${width}px`;
  canvas.style.height = `${height}px`;
  canvas.setAttribute('role', 'img');
  canvas.setAttribute('aria-label', title);
  const caption = document.createElement('figcaption');
  caption.textContent = title;
  figure.append(canvas, caption);
  grid.append(figure);
  const ctx = canvas.getContext('2d');
  ctx.setTransform(2, 0, 0, 2, 0, 0);
  drawEmpire(ctx, width, height, view, 0.4);
}

// The real Machine and Empire screens with sample views (their buttons answer with a lab notice instead of a server call).
import machine from './machine.js';
import empire from './empire.js';

const labHost = {
  intent: async () => { throw new Error('The lab has no server.'); },
  read: async () => null,
  toast() {},
};

const NAMES = { LightningTower: 'Lightning Tower', LegacyTemple: 'Legacy Temple', ChainReactor: 'Chain Reactor' };
const UNLOCKS = {
  Gardens: 'Level 4: +2% TOPPLE Coins',
  LightningTower: 'Level 3: +5% Lightning strikes',
  ChainReactor: 'Level 5: +1 Chain replay',
  Statues: 'Level 6: +5% Fire bursts',
};
const UNLOCK_AT = { Gardens: 4, LightningTower: 3, ChainReactor: 5, Statues: 6 };
const COSTS = [0, 643, 0, 0, 957, 0, 0];

const tierTwo = SAMPLES[2].view;
const sampleBoot = {
  meta: {
    machine: {
      power: 9,
      tracks: [
        { id: 'Capacity', displayName: 'Capacity', effectKind: 'TurnCapacity', level: 2, maxLevel: 8, nextCost: 675, bonusNow: 10, bonusNext: 13, affordable: true, blocked: null },
        { id: 'StoneDiscovery', displayName: 'Stone Discovery', effectKind: 'DiscoveryLevels', level: 1, maxLevel: 3, nextCost: 1600, bonusNow: 1, bonusNext: 2, affordable: true, blocked: null },
        { id: 'ChainMastery', displayName: 'Chain Mastery', effectKind: 'ExtraChainReplays', level: 0, maxLevel: 2, nextCost: 2000, bonusNow: 0, bonusNext: 1, affordable: false, blocked: null },
        { id: 'LegacyVault', displayName: 'Legacy Vault', effectKind: 'ExtraLegacySlots', level: 2, maxLevel: 2, nextCost: null, bonusNow: 2, bonusNext: null, affordable: false, blocked: 'MaxLevel' },
        { id: 'RewardEngine', displayName: 'Reward Engine', effectKind: 'RewardBonusBasisPoints', level: 4, maxLevel: 10, nextCost: 1537, bonusNow: 1428, bonusNext: 1666, affordable: true, blocked: null },
        { id: 'ShieldCapacity', displayName: 'Shield Capacity', effectKind: 'ExtraShieldCapacity', level: 0, maxLevel: 3, nextCost: 600, bonusNow: 0, bonusNext: 1, affordable: true, blocked: null },
      ],
    },
    empire: {
      tier: 1,
      tierName: 'Empire II',
      totalLevels: 26,
      complete: false,
      world: { index: 1, id: 'golden-temple', displayName: 'Golden Temple', themeId: 'golden-temple', paletteVariant: 'festival', generated: false, levelCap: 5, costMultiplierBasisPoints: 15000 },
      nextWorld: { index: 2, id: 'frozen-kingdom', displayName: 'Frozen Kingdom', themeId: 'frozen-kingdom', paletteVariant: 'night', generated: false, levelCap: 7, costMultiplierBasisPoints: 22000 },
      layerOrder: ['base', 'towers', 'statues', 'effects'],
      buildings: tierTwo.buildings.map((b, i) => ({
        ...b,
        displayName: NAMES[b.id] || b.id,
        maxLevel: 5,
        nextCost: b.inTier && b.level < 5 ? COSTS[i] : null,
        unlockText: UNLOCKS[b.id] || null,
        unlockActive: Boolean(UNLOCK_AT[b.id] && b.level >= UNLOCK_AT[b.id]),
        affordable: b.inTier && b.level < 5 && COSTS[i] <= 1000,
      })),
    },
  },
};

for (const [module, label] of [[machine, 'Machine screen'], [empire, 'Empire screen']]) {
  const sheet = document.createElement('section');
  sheet.className = 'feature-sheet empire-lab-sheet';
  const head = document.createElement('div');
  head.className = 'feature-sheet-head';
  const title = document.createElement('h2');
  title.className = 'feature-title';
  title.textContent = module.title;
  head.append(title);
  const body = document.createElement('div');
  body.className = 'feature-body';
  const container = document.createElement('div');
  container.className = `feature-screen feature-${module.id}`;
  container.setAttribute('aria-label', label);
  body.append(container);
  sheet.append(head, body);
  document.querySelector('.empire-lab').append(sheet);
  module.mount(container, labHost);
  module.update(container, sampleBoot, labHost);
}
