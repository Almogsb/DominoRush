// Graphics quality with graceful degradation. In "auto" the tier starts from a device hint and
// steps down when frames are consistently slow, and back up (never above the hint) when they are
// consistently fast. Frame times are supplied by the caller; nothing here reads a clock.

import { QUALITY_TIERS } from '../shared/vocabulary.js';

const SLOW_FRAME_MS = 24;
const FAST_FRAME_MS = 13;
// Gaps above this are throttling (background or occluded views) or hitches, not rendering cost.
const MAX_SAMPLE_MS = 100;
const DOWNGRADE_AFTER_MS = 1500;
const UPGRADE_AFTER_MS = 10000;
// While the scene is idle no frames are sampled, so a heavy sequence must not leave quality
// downgraded forever: after a short quiet period the tier returns to the device ceiling.
const IDLE_UPGRADE_AFTER_MS = 2000;

export class QualityController {
  constructor(preference = 'auto', autoCeiling = 'high') {
    this.autoCeiling = QUALITY_TIERS.includes(autoCeiling) ? autoCeiling : 'high';
    this.preference = 'auto';
    this.tier = this.autoCeiling;
    this.average = 16;
    this.slowFor = 0;
    this.fastFor = 0;
    this.setPreference(preference);
  }

  setPreference(preference) {
    this.preference = preference === 'auto' || QUALITY_TIERS.includes(preference) ? preference : 'auto';
    this.tier = this.preference === 'auto' ? this.autoCeiling : this.preference;
    this.slowFor = 0;
    this.fastFor = 0;
    return this.tier;
  }

  /** Restores the ceiling (auto only) and clears the counters; returns the new tier. */
  reset() {
    this.slowFor = 0;
    this.fastFor = 0;
    this.average = 16;
    if (this.preference === 'auto') {
      this.tier = this.autoCeiling;
    }
    return this.tier;
  }

  /**
   * Idle time is cheap, so count it as fast time. A degraded tier is restored after
   * IDLE_UPGRADE_AFTER_MS of quiet; a manual choice never changes. Returns true on a change.
   */
  noteIdle(elapsedMs) {
    if (this.preference !== 'auto' || !(elapsedMs > 0)) {
      return false;
    }
    if (this.tier === this.autoCeiling) {
      this.fastFor = 0;
      return false;
    }
    this.fastFor += elapsedMs;
    this.slowFor = 0;
    if (this.fastFor >= IDLE_UPGRADE_AFTER_MS) {
      this.tier = this.autoCeiling;
      this.fastFor = 0;
      this.average = 16;
      return true;
    }
    return false;
  }

  /** Feeds one frame time; returns true when the tier changed. */
  sample(frameMs) {
    if (this.preference !== 'auto' || !(frameMs > 0) || frameMs > MAX_SAMPLE_MS) {
      return false;
    }
    this.average += (frameMs - this.average) * 0.05;
    const index = QUALITY_TIERS.indexOf(this.tier);
    if (this.average > SLOW_FRAME_MS) {
      this.slowFor += frameMs;
      this.fastFor = 0;
      if (this.slowFor >= DOWNGRADE_AFTER_MS && index > 0) {
        this.tier = QUALITY_TIERS[index - 1];
        this.slowFor = 0;
        this.average = 16;
        return true;
      }
    } else if (this.average < FAST_FRAME_MS) {
      this.fastFor += frameMs;
      this.slowFor = 0;
      if (this.fastFor >= UPGRADE_AFTER_MS && index < QUALITY_TIERS.indexOf(this.autoCeiling)) {
        this.tier = QUALITY_TIERS[index + 1];
        this.fastFor = 0;
        return true;
      }
    } else {
      this.slowFor = 0;
      this.fastFor = 0;
    }
    return false;
  }
}

