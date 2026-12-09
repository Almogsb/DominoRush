// Generated sound effects through the Web Audio API built into the approved browser. No audio files.
// Off by default (spec section 7.4); the composition root enables it after a user gesture. Sounds are
// triggered by presentation cues, so audio stays synchronized with the visuals.

import { createRng } from '../shared/math.js';

const MIN_GAP_MS = Object.freeze({
  place: 60, land: 60, fall: 45, push: 200, power: 70, reward: 55, suspense: 300, reveal: 120, combo: 300, chain: 150, finale: 1000,
});

export class WebAudioSound {
  constructor() {
    this.enabled = false;
    this.context = null;
    this.master = null;
    this.noise = null;
    this.last = new Map();
  }

  /** Returns whether sound is now enabled (false when the browser has no Web Audio support). */
  setEnabled(on) {
    this.enabled = on === true;
    if (this.enabled && !this.context) {
      const AudioContextType = typeof window !== 'undefined' ? window.AudioContext || window.webkitAudioContext : null;
      if (!AudioContextType) {
        this.enabled = false;
        return false;
      }
      this.context = new AudioContextType();
      this.master = this.context.createGain();
      this.master.gain.value = 0.32;
      this.master.connect(this.context.destination);
      this.noise = this.buildNoise();
    }
    if (this.context) {
      if (this.enabled) {
        this.context.resume();
      } else {
        this.context.suspend();
      }
    }
    return this.enabled;
  }

  buildNoise() {
    const length = Math.floor(this.context.sampleRate * 0.3);
    const buffer = this.context.createBuffer(1, length, this.context.sampleRate);
    const data = buffer.getChannelData(0);
    const rng = createRng(99);
    for (let i = 0; i < length; i += 1) {
      data[i] = rng.next() * 2 - 1;
    }
    return buffer;
  }

  play(name, intensity = 1) {
    if (!this.enabled || !this.context || this.context.state !== 'running') {
      return;
    }
    const t = this.context.currentTime;
    const gap = (MIN_GAP_MS[name] ?? 60) / 1000;
    if (t - (this.last.get(name) ?? -1) < gap) {
      return;
    }
    this.last.set(name, t);
    const k = Math.max(0.2, Math.min(2, intensity));
    switch (name) {
      case 'place':
        this.tone(t, 520, 0.07, 'triangle', 0.22);
        break;
      case 'land':
        this.thud(t, 0.45);
        break;
      case 'fall':
        this.click(t, 0.1);
        break;
      case 'push':
        this.sweep(t, 300, 900, 0.16, 'sine', 0.18);
        break;
      case 'power':
        this.tone(t, 880, 0.08, 'sine', 0.1 * k);
        break;
      case 'reward':
        this.tone(t, 1320, 0.09, 'sine', 0.1);
        this.tone(t + 0.05, 1760, 0.08, 'sine', 0.07);
        break;
      case 'suspense':
        this.sweep(t, 220, 660, 0.35, 'sawtooth', 0.04);
        break;
      case 'reveal':
        [880, 1109, 1319, 1760].forEach((f, i) => this.tone(t + i * 0.05, f, 0.12, 'triangle', 0.11));
        break;
      case 'combo':
        [660, 880, 1100].forEach((f, i) => this.tone(t + i * 0.06, f, 0.12, 'triangle', 0.11));
        break;
      case 'chain':
        this.sweep(t, 400, 400 + 600 * k, 0.2, 'square', 0.035);
        break;
      case 'finale':
        [523, 659, 784, 1047, 1319].forEach((f, i) => this.tone(t + i * 0.07, f, 0.35, 'triangle', 0.12));
        this.thud(t, 0.5);
        break;
      default:
        break;
    }
  }

  envelope(t, gain, duration) {
    const node = this.context.createGain();
    node.gain.setValueAtTime(0.0001, t);
    node.gain.exponentialRampToValueAtTime(Math.max(0.0002, gain), t + 0.006);
    node.gain.exponentialRampToValueAtTime(0.0001, t + duration);
    node.connect(this.master);
    return node;
  }

  tone(t, frequency, duration, type, gain) {
    const osc = this.context.createOscillator();
    osc.type = type;
    osc.frequency.setValueAtTime(frequency, t);
    osc.connect(this.envelope(t, gain, duration));
    osc.start(t);
    osc.stop(t + duration + 0.05);
  }

  sweep(t, from, to, duration, type, gain) {
    const osc = this.context.createOscillator();
    osc.type = type;
    osc.frequency.setValueAtTime(from, t);
    osc.frequency.exponentialRampToValueAtTime(to, t + duration);
    osc.connect(this.envelope(t, gain, duration));
    osc.start(t);
    osc.stop(t + duration + 0.05);
  }

  click(t, gain) {
    const source = this.context.createBufferSource();
    source.buffer = this.noise;
    const filter = this.context.createBiquadFilter();
    filter.type = 'bandpass';
    filter.frequency.value = 2400;
    source.connect(filter);
    filter.connect(this.envelope(t, gain, 0.035));
    source.start(t, 0, 0.05);
  }

  thud(t, gain) {
    const osc = this.context.createOscillator();
    osc.type = 'sine';
    osc.frequency.setValueAtTime(150, t);
    osc.frequency.exponentialRampToValueAtTime(55, t + 0.14);
    osc.connect(this.envelope(t, gain, 0.16));
    osc.start(t);
    osc.stop(t + 0.2);
    this.click(t, gain * 0.3);
  }
}
