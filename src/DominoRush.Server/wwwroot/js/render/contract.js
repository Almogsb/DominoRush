// Rendering adapter contract.
//
// The presentation layer (js/presentation) produces one frame snapshot per tick: camera, projection
// view, stones with their poses, effect pools and banners. An adapter turns that snapshot into
// pixels with one concrete technology. The composition root (js/app.js) chooses the adapter; the
// presentation layer never imports one, so replacing Canvas 2D (for example with an approved engine
// bridge) does not touch the presentation layer or any game rule.
//
// Adapters must treat the frame as read-only, must not call the game API, and must not read clocks
// or random sources (the frame carries time; visuals are seeded).

import { MATERIAL_FINISHES, MATERIAL_PATTERNS, PARTICLE_SHAPES, SYMBOL_SHAPES } from '../shared/vocabulary.js';

export const RENDERER_METHODS = Object.freeze(['attach', 'resize', 'setQuality', 'render', 'dispose']);

/**
 * Optional capabilities. An adapter may implement them; callers must check before use.
 *
 * - setEnvironment(id): switches the scenery palette (sky, ground, mountains, trees, track-side
 *   lights) to the theme's `environments[id]`, for example 'meadow' (the default),
 *   'golden-temple', 'frozen-kingdom', 'space-invasion' or 'dragon-awakening'. Unknown ids fall
 *   back to the theme's default environment. Purely visual: it never changes a frame, a cue or a
 *   result. Adapters that support it report `capabilities.environments === true`.
 */
export const OPTIONAL_RENDERER_METHODS = Object.freeze(['setEnvironment']);

export const DEFAULT_ENVIRONMENT_ID = 'meadow';

/** Whether an adapter can switch environments (see setEnvironment above). */
export function supportsEnvironments(renderer) {
  return Boolean(renderer && typeof renderer.setEnvironment === 'function' && renderer.capabilities && renderer.capabilities.environments === true);
}

/** Throws if an object does not implement the adapter contract. */
export function assertRenderer(renderer) {
  for (const method of RENDERER_METHODS) {
    if (!renderer || typeof renderer[method] !== 'function') {
      throw new TypeError(`Rendering adapter is missing ${method}().`);
    }
  }
  const caps = renderer.capabilities;
  if (!caps || typeof caps.name !== 'string') {
    throw new TypeError('Rendering adapter must describe its capabilities.');
  }
  return renderer;
}

/** Vocabulary entries an adapter cannot draw; empty for a complete adapter. */
export function missingVocabulary(renderer) {
  const caps = renderer.capabilities || {};
  const lacks = (list, supported) => list.filter((item) => !(supported || []).includes(item));
  return [
    ...lacks(SYMBOL_SHAPES, caps.symbols).map((s) => `symbol:${s}`),
    ...lacks(MATERIAL_FINISHES, caps.finishes).map((s) => `finish:${s}`),
    ...lacks(MATERIAL_PATTERNS, caps.patterns).map((s) => `pattern:${s}`),
    ...lacks(PARTICLE_SHAPES, caps.particleShapes).map((s) => `particle:${s}`),
  ];
}
