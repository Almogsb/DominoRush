// Minimal second rendering adapter used by the presentation specs. It satisfies the adapter
// contract without drawing anything, which proves the presentation layer runs unchanged on a
// different renderer (the same seam an approved engine bridge would use).

import { MATERIAL_FINISHES, MATERIAL_PATTERNS, PARTICLE_SHAPES, SYMBOL_SHAPES } from '/js/shared/vocabulary.js';

export class RecordingRenderer {
  constructor() {
    this.capabilities = Object.freeze({
      name: 'recording',
      threeD: false,
      symbols: SYMBOL_SHAPES,
      finishes: MATERIAL_FINISHES,
      patterns: MATERIAL_PATTERNS,
      particleShapes: PARTICLE_SHAPES,
    });
    this.frames = 0;
    this.maxParticles = 0;
    this.phases = new Set();
  }

  attach() {}

  resize() {}

  setQuality(quality) {
    this.quality = quality;
  }

  render(frame) {
    this.frames += 1;
    this.maxParticles = Math.max(this.maxParticles, frame.effects.particles.count);
    this.phases.add(frame.phase);
  }

  dispose() {}
}
