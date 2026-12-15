// @ts-check
// Visual vocabulary shared by the theme configuration, the presentation layer and every rendering
// adapter. A renderer must be able to draw every symbol, finish, pattern and particle shape listed
// here; the browser presentation specs check this for the Canvas 2D adapter.

export const SYMBOL_SHAPES = Object.freeze([
  'coin', 'gem', 'bolt', 'flame', 'snowflake', 'magnet', 'star', 'question', 'chain', 'dot',
  'swords', 'shield',
]);

export const MATERIAL_FINISHES = Object.freeze(['metal', 'crystal', 'ice', 'ember', 'magic', 'matte', 'stone']);

export const MATERIAL_PATTERNS = Object.freeze([
  'none', 'sparkle', 'facets', 'bolts', 'embers', 'frost', 'waves', 'rainbow', 'swirl', 'links',
  'inlay', 'slashes', 'rivets',
]);

/** Scenery an environment may place along the track (procedural, seeded; see render/scenery.js). */
export const DECORATION_KINDS = Object.freeze([
  'tree', 'pine', 'palm', 'bush', 'flowers', 'rock', 'crystal', 'mushroom', 'deadTree', 'pillar',
]);

/** What stands along both edges of the track. */
export const EDGE_DECORATIONS = Object.freeze(['none', 'lantern', 'post', 'torch']);

export const PARTICLE_SHAPES = Object.freeze([
  'circle', 'spark', 'star', 'shard', 'coin', 'gem', 'flake', 'ember', 'confetti', 'dust', 'smoke',
]);

export const SYMBOL_LAYOUTS = Object.freeze(['double', 'single']);

/** The nine stone visuals named in docs/VISUAL_ANIMATION_REQUIREMENTS.md section 6. */
export const REQUIRED_STONE_TOKENS = Object.freeze([
  'stone-gold', 'stone-gem', 'stone-lightning', 'stone-fire', 'stone-freeze',
  'stone-magnet', 'stone-wild', 'stone-mystery', 'stone-chain',
]);

export const QUALITY_TIERS = Object.freeze(['low', 'medium', 'high']);
