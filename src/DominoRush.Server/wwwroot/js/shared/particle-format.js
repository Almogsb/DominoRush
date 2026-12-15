// @ts-check
// Particle data format shared by the presentation layer (which writes particle pools) and rendering
// adapters (which read them). Particles store small indices; these tables resolve them.

import { PARTICLE_SHAPES } from './vocabulary.js';

export const ParticleFlag = Object.freeze({
  Additive: 1,
  Homing: 2,
  Bounce: 4,
  Twinkle: 8,
  Sway: 16,
  Flip: 32,
});

/** Shared color table: particles store an index, renderers look the color up here. */
export const palette = [];
const paletteIndexByColor = new Map();

export function paletteIndex(color) {
  let index = paletteIndexByColor.get(color);
  if (index === undefined) {
    index = palette.length;
    palette.push(color);
    paletteIndexByColor.set(color, index);
  }
  return index;
}

const shapeIndexByName = new Map(PARTICLE_SHAPES.map((name, index) => [name, index]));

export function shapeIndex(name) {
  return shapeIndexByName.get(name) ?? 0;
}

export function shapeName(index) {
  return PARTICLE_SHAPES[index] ?? 'circle';
}
