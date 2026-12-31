// Domino Rush 2.0 - the first-person line scene.
// A low, toy-bright boardwalk, a floating reveal tile and a domino wave that answers every strike.
const STONES = {
  Gold: { light: '#ffe873', mid: '#ffc22e', dark: '#a95a00', glow: '#ffe98a', emblem: 'coin' },
  Gem: { light: '#9df4ff', mid: '#37c6f4', dark: '#0b5f9e', glow: '#9df4ff', emblem: 'gem' },
  Mystery: { light: '#e3c2ff', mid: '#9b5cf0', dark: '#5a259f', glow: '#d9a7ff', emblem: 'mystery' },
  Wild: { light: '#ffc2e0', mid: '#f056a1', dark: '#a01d61', glow: '#ff9ecf', emblem: 'wild' },
  Fire: { light: '#ffc07a', mid: '#f35a2b', dark: '#a92412', glow: '#ffb15c', emblem: 'fire' },
  Chain: { light: '#fff0a1', mid: '#e0a322', dark: '#8b5a06', glow: '#ffe27a', emblem: 'chain' },
  Attack: { light: '#ff9a92', mid: '#e2333f', dark: '#8d1220', glow: '#ff7b74', emblem: 'attack' },
  Shield: { light: '#b6ffe0', mid: '#2cc98c', dark: '#0c6b49', glow: '#8ef0bd', emblem: 'shield' },
  Key: { light: '#fff3b0', mid: '#e9c13a', dark: '#8f6a08', glow: '#ffe9a3', emblem: 'key' },
  Echo: { light: '#d9c8ff', mid: '#7c5cff', dark: '#3b238f', glow: '#c9b6ff', emblem: 'echo' },
  Bomb: { light: '#d5dbe8', mid: '#5b6578', dark: '#272d3a', glow: '#ffd27a', emblem: 'bomb' },
  Skip: { light: '#c9f7ff', mid: '#45c8e8', dark: '#0f6a8a', glow: '#aef0ff', emblem: 'skip' },
  Unrevealed: { light: '#fff8e7', mid: '#ffd45c', dark: '#b96508', glow: '#ffe9b8', emblem: 'back' },
};

const DISPLAY_FONT = '"Arial Rounded MT Bold", "Segoe UI Rounded", system-ui, sans-serif';
const TAU = Math.PI * 2;
const STONE_H = 1.66;
const STONE_W = 0.96;
const SPACING = 1.15;
const HEAD_AHEAD = 4.4;
const CAM_OFFSET = 0.28;
const AHEAD_STONES = 8;
const CONFETTI = ['#ff8fb8', '#ffe36e', '#7ee36b', '#6fd8ff', '#c79bff', '#ff9a5c'];

const clamp = (value, min, max) => Math.max(min, Math.min(max, value));
const easeOutCubic = (t) => 1 - Math.pow(1 - t, 3);
const easeInOutCubic = (t) => (t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2);
const easeOutBack = (t) => {
  const c = 1.70158;
  return 1 + (c + 1) * Math.pow(t - 1, 3) + c * Math.pow(t - 1, 2);
};

function roundedPath(ctx, x, y, w, h, radius) {
  const r = Math.max(0, Math.min(radius, w / 2, h / 2));
  ctx.beginPath();
  ctx.moveTo(x + r, y);
  ctx.lineTo(x + w - r, y);
  ctx.quadraticCurveTo(x + w, y, x + w, y + r);
  ctx.lineTo(x + w, y + h - r);
  ctx.quadraticCurveTo(x + w, y + h, x + w - r, y + h);
  ctx.lineTo(x + r, y + h);
  ctx.quadraticCurveTo(x, y + h, x, y + h - r);
  ctx.lineTo(x, y + r);
  ctx.quadraticCurveTo(x, y, x + r, y);
  ctx.closePath();
}

function starPath(ctx, cx, cy, outer, inner, points = 5) {
  ctx.beginPath();
  for (let i = 0; i < points * 2; i++) {
    const radius = i % 2 === 0 ? outer : inner;
    const angle = -Math.PI / 2 + (i * Math.PI) / points;
    const x = cx + Math.cos(angle) * radius;
    const y = cy + Math.sin(angle) * radius;
    if (i === 0) ctx.moveTo(x, y);
    else ctx.lineTo(x, y);
  }
  ctx.closePath();
}

export function createLineScene(canvas, stage) {
  const ctx = canvas?.getContext('2d');
  if (!ctx) return null;

  const reduceMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches ?? false;
  const view = {
    w: 1,
    h: 1,
    dpr: 1,
    horizon: 1,
    focal: 1,
    camZ: 0,
    camX: pathX(HEAD_AHEAD) - CAM_OFFSET,
    camY: 1.9,
    shake: 0,
    push: 0,
    roll: 0,
    flash: 0,
    flashColor: '#ffffff',
    breakGlow: 0,
  };
  const head = {
    typeId: 'Unrevealed',
    left: 0,
    right: 0,
    z: HEAD_AHEAD,
    mode: 'idle',
    started: 0,
    duration: 520,
    matched: true,
    flip: 1,
    alpha: 1,
    landedAt: 0,
    brokenAt: 0,
    pressAt: -1000,
    flipped: false,
    lastTrailAt: 0,
    resolved: null,
  };
  let lineStones = [];
  let particles = [];
  let rings = [];
  let pops = [];
  let nextZ = HEAD_AHEAD;
  let sequence = 0;
  let started = false;
  let disposed = false;
  let raf = 0;
  let last = 0;

  function pathX(z) {
    const d = z - HEAD_AHEAD;
    return -1.9 * Math.sin(d * 0.34) - 0.3 * Math.sin(d * 0.13);
  }

  function project(x, y, z) {
    const d = Math.max(0.3, z - view.camZ);
    const s = view.focal / d;
    return {
      x: view.w * 0.5 + (x - view.camX) * s,
      y: view.horizon - (y - view.camY) * s,
      d,
      s,
    };
  }

  function resize() {
    view.dpr = Math.min(2, window.devicePixelRatio || 1);
    view.w = Math.max(1, stage?.clientWidth || window.innerWidth || 1);
    view.h = Math.max(1, stage?.clientHeight || window.innerHeight || 1);
    canvas.width = Math.round(view.w * view.dpr);
    canvas.height = Math.round(view.h * view.dpr);
    view.horizon = view.h * 0.34;
    view.focal = view.h * 0.78;
    view.camY = view.h < 560 ? 2.05 : 1.9;
  }

  function advance() {
    nextZ += SPACING;
    head.z = nextZ;
  }

  function reveal(item, duration) {
    if (head.resolved) {
      const done = head.resolved;
      head.resolved = null;
      done();
    }
    if (head.mode === 'landed') advance();
    head.typeId = item.typeId;
    head.left = item.leftPip ?? 0;
    head.right = item.rightPip ?? 0;
    head.z = nextZ;
    head.mode = 'reveal';
    head.started = performance.now();
    head.duration = Math.max(260, Math.min(620, duration || 520));
    head.matched = item.matched !== false;
    head.flip = 0;
    head.alpha = 1;
    head.flipped = false;
    head.lastTrailAt = 0;
    return new Promise((resolve) => {
      head.resolved = resolve;
    });
  }

  function finish(broke) {
    if (head.resolved) {
      const done = head.resolved;
      head.resolved = null;
      done();
    }
    if (broke) {
      beginBreak(performance.now());
      return;
    }
    if (head.mode === 'landed') advance();
    head.z = nextZ;
    head.typeId = 'Unrevealed';
    head.left = 0;
    head.right = 0;
    head.mode = 'enter';
    head.started = performance.now();
    head.flip = 1;
    head.alpha = 1;
  }

  function press() {
    head.pressAt = performance.now();
    view.push = Math.min(1, view.push + 0.28);
    pops = [];
    const p = project(pathX(head.z), STONE_H * 0.5, head.z);
    burst(p.x, p.y, STONES[head.typeId]?.glow ?? '#ffe98a', 4, 'spark', 130);
  }

  function celebrate(color = '#ffe98a', count = 34) {
    if (reduceMotion) return;
    const w = view.w;
    const h = view.h;
    view.flash = Math.max(view.flash, 0.13);
    view.flashColor = color;
    ring(w / 2, h * 0.58, color, 1.3);
    for (let i = 0; i < count; i++) {
      const x = Math.random() * w;
      particles.push({
        kind: 'confetti',
        x,
        y: -20 - Math.random() * 80,
        vx: (Math.random() - 0.5) * 130,
        vy: 130 + Math.random() * 240,
        g: 120,
        drag: 0.3,
        size: 3 + Math.random() * 5,
        color: CONFETTI[i % CONFETTI.length],
        rot: Math.random() * TAU,
        spin: (Math.random() - 0.5) * 9,
        life: 2.2 + Math.random() * 1.2,
        max: 3.4,
      });
    }
  }

  function floatText(text, color = '#ffe98a') {
    const p = project(pathX(head.z), STONE_H + 0.4, head.z);
    pops.push({ text, color, x: p.x, y: Math.min(p.y, view.h * 0.36), life: 1.5, max: 1.5, lift: 52 });
  }

  function beginBreak(now) {
    if (head.mode === 'broken') return;
    head.mode = 'broken';
    head.brokenAt = now;
    view.shake = 1;
    view.push = 0.9;
    view.breakGlow = 1;
    view.flash = 0.32;
    view.flashColor = '#ff5b53';
    const p = project(pathX(head.z), STONE_H * 0.5, head.z);
    burst(p.x, p.y, '#ff8d7d', 34, 'spark', 420);
    burst(p.x, p.y + 20, '#8a4a00', 16, 'dust', 220);
    ring(p.x, p.y + 30, '#ff8d7d', 1.1);
  }

  function completeReveal(now) {
    if (head.mode !== 'reveal') return;
    const meta = STONES[head.typeId] ?? STONES.Unrevealed;
    const p = project(pathX(head.z), 0, head.z);
    if (head.matched) {
      lineStones.push({
        id: ++sequence,
        typeId: head.typeId,
        left: head.left,
        right: head.right,
        z: head.z + 0.45,
        tilt: Math.PI * 0.5,
        alpha: 1,
      });
      burst(p.x, p.y - 8, meta.glow, 30, 'spark', 360);
      burst(p.x, p.y, meta.light, 12, 'confetti', 320);
      ring(p.x, p.y, meta.glow, 0.9);
      view.shake = Math.max(view.shake, 0.55);
      view.push = Math.max(view.push, 0.55);
      view.flash = Math.max(view.flash, 0.09);
      view.flashColor = meta.light;
      head.mode = 'landed';
      head.landedAt = now;
    } else {
      beginBreak(now);
    }
    const done = head.resolved;
    head.resolved = null;
    done?.();
  }

  function burst(x, y, color, count, kind, speed) {
    const cap = 150;
    for (let i = 0; i < count && particles.length < cap; i++) {
      const angle = Math.random() * TAU;
      const force = speed * (0.25 + Math.random() * 0.75);
      const gravity = kind === 'confetti' ? 420 : kind === 'dust' ? 120 : 760;
      const life = kind === 'dust' ? 0.9 + Math.random() * 0.7 : 0.55 + Math.random() * 0.7;
      particles.push({
        kind,
        x,
        y,
        vx: Math.cos(angle) * force,
        vy: Math.sin(angle) * force - (kind === 'dust' ? 60 : 120),
        g: gravity,
        drag: kind === 'spark' ? 0.7 : 1.4,
        size: kind === 'spark' ? 2 + Math.random() * 5 : kind === 'dust' ? 4 + Math.random() * 9 : 3 + Math.random() * 4,
        color: kind === 'confetti' ? CONFETTI[Math.floor(Math.random() * CONFETTI.length)] : color,
        rot: Math.random() * TAU,
        spin: (Math.random() - 0.5) * 10,
        life,
        max: life,
      });
    }
  }

  function ring(x, y, color, scale) {
    rings.push({ x, y, color, life: 0.62, max: 0.62, scale });
  }

  function update(now, dt) {
    const k = reduceMotion ? 1 : 1 - Math.pow(0.0008, dt);
    view.camZ += (nextZ - HEAD_AHEAD - view.camZ) * k;
    view.camX += (pathX(nextZ) - CAM_OFFSET - view.camX) * k;
    view.shake *= Math.pow(0.02, dt);
    view.push *= Math.pow(0.02, dt);
    view.flash *= Math.pow(0.02, dt);
    view.breakGlow *= Math.pow(0.12, dt);

    if (head.mode === 'reveal') {
      const q = (now - head.started) / head.duration;
      if (!head.flipped && q >= 0.42) {
        head.flipped = true;
        const meta = STONES[head.typeId] ?? STONES.Unrevealed;
        const p = project(pathX(head.z), STONE_H * 0.58, head.z);
        burst(p.x, p.y, meta.glow, 12, 'spark', 220);
        ring(p.x, p.y, meta.glow, 0.55);
        view.flash = Math.max(view.flash, 0.07);
        view.flashColor = meta.light;
      }
      if (head.matched && q > 0.55 && now - head.lastTrailAt > 55) {
        head.lastTrailAt = now;
        const meta = STONES[head.typeId] ?? STONES.Unrevealed;
        const p = project(pathX(head.z), STONE_H * (0.35 + Math.random() * 0.5), head.z);
        burst(p.x, p.y, meta.glow, 2, 'spark', 90);
      }
      if (q >= 1) completeReveal(now);
    } else if (head.mode === 'enter') {
      if (now - head.started > 420) head.mode = 'idle';
    } else if (head.mode === 'broken') {
      if (now - head.brokenAt > 1300) {
        head.mode = 'enter';
        head.started = now;
        head.typeId = 'Unrevealed';
        head.left = 0;
        head.right = 0;
        head.flip = 1;
      }
    }

    particles = particles.filter((p) => {
      p.life -= dt;
      p.x += p.vx * dt;
      p.y += p.vy * dt;
      p.vy += p.g * dt;
      p.vx *= 1 - Math.min(0.96, p.drag * dt);
      p.rot += p.spin * dt;
      return p.life > 0;
    });
    rings = rings.filter((r) => {
      r.life -= dt;
      return r.life > 0;
    });
    pops = pops.filter((p) => {
      p.life -= dt;
      p.y -= p.lift * dt;
      p.lift *= 1 - Math.min(0.95, 2 * dt);
      return p.life > 0;
    });
    lineStones = lineStones.filter((stone) => stone.z - view.camZ > 0.45);
  }

  function drawEmblem(typeId, cx, cy, r) {
    const meta = STONES[typeId] ?? STONES.Unrevealed;
    ctx.save();
    ctx.translate(cx, cy);
    ctx.lineJoin = 'round';
    ctx.lineCap = 'round';

    if (meta.emblem === 'back') {
      ctx.fillStyle = '#fff8e7';
      ctx.strokeStyle = '#8a5600';
      ctx.lineWidth = Math.max(1.5, r * 0.1);
      ctx.beginPath();
      ctx.arc(0, 0, r, 0, TAU);
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = '#b96508';
      ctx.font = `900 ${r * 1.7}px ${DISPLAY_FONT}`;
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText('?', 0, r * 0.08);
      ctx.fillStyle = '#fff0a0';
      starPath(ctx, -r * 0.78, -r * 0.72, r * 0.18, r * 0.06, 4);
      ctx.fill();
      starPath(ctx, r * 0.8, r * 0.72, r * 0.13, r * 0.05, 4);
      ctx.fill();
      ctx.restore();
      return;
    }

    if (meta.emblem === 'coin') {
      ctx.fillStyle = '#ffe873';
      ctx.strokeStyle = '#8a4a00';
      ctx.lineWidth = Math.max(1.5, r * 0.1);
      ctx.beginPath();
      ctx.arc(0, 0, r, 0, TAU);
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = '#f7a51a';
      starPath(ctx, 0, 0, r * 0.62, r * 0.27, 5);
      ctx.fill();
      ctx.strokeStyle = '#fff4b0';
      ctx.lineWidth = r * 0.07;
      ctx.stroke();
    } else if (meta.emblem === 'gem') {
      ctx.fillStyle = '#bff8ff';
      ctx.strokeStyle = '#084e80';
      ctx.lineWidth = Math.max(1.5, r * 0.1);
      ctx.beginPath();
      ctx.moveTo(0, -r);
      ctx.lineTo(r * 0.9, -r * 0.2);
      ctx.lineTo(r * 0.55, r);
      ctx.lineTo(-r * 0.55, r);
      ctx.lineTo(-r * 0.9, -r * 0.2);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = '#65dfff';
      ctx.beginPath();
      ctx.moveTo(0, -r * 0.85);
      ctx.lineTo(r * 0.5, -r * 0.15);
      ctx.lineTo(0, r * 0.2);
      ctx.lineTo(-r * 0.5, -r * 0.15);
      ctx.closePath();
      ctx.fill();
      ctx.fillStyle = '#ffffff';
      ctx.globalAlpha = 0.75;
      ctx.beginPath();
      ctx.moveTo(-r * 0.1, -r * 0.7);
      ctx.lineTo(r * 0.16, -r * 0.6);
      ctx.lineTo(-r * 0.02, r * 0.1);
      ctx.closePath();
      ctx.fill();
      ctx.globalAlpha = 1;
    } else if (meta.emblem === 'mystery') {
      ctx.fillStyle = '#fff6d6';
      ctx.strokeStyle = '#4a1c86';
      ctx.lineWidth = Math.max(2, r * 0.12);
      ctx.font = `900 ${r * 2.1}px ${DISPLAY_FONT}`;
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.strokeText('?', 0, r * 0.06);
      ctx.fillText('?', 0, r * 0.06);
      ctx.fillStyle = '#ffe98a';
      starPath(ctx, -r * 0.75, -r * 0.8, r * 0.2, r * 0.07, 4);
      ctx.fill();
      starPath(ctx, r * 0.8, r * 0.72, r * 0.16, r * 0.06, 4);
      ctx.fill();
    } else if (meta.emblem === 'wild') {
      ctx.fillStyle = '#fff0f8';
      ctx.strokeStyle = '#7a1249';
      ctx.lineWidth = Math.max(1.5, r * 0.09);
      starPath(ctx, 0, 0, r, r * 0.42, 4);
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = '#ff6db6';
      ctx.beginPath();
      ctx.arc(0, 0, r * 0.28, 0, TAU);
      ctx.fill();
    } else if (meta.emblem === 'fire') {
      ctx.fillStyle = '#ffe07a';
      ctx.strokeStyle = '#7d2408';
      ctx.lineWidth = Math.max(1.5, r * 0.09);
      ctx.beginPath();
      ctx.moveTo(0, r);
      ctx.bezierCurveTo(-r * 1.05, r * 0.25, -r * 0.45, -r * 0.2, -r * 0.18, -r);
      ctx.bezierCurveTo(r * 0.05, -r * 0.35, r * 0.2, -r * 0.2, r * 0.28, -r * 0.08);
      ctx.bezierCurveTo(r * 0.9, r * 0.35, r * 0.55, r * 0.9, 0, r);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = '#ff8a3d';
      ctx.beginPath();
      ctx.moveTo(0, r * 0.72);
      ctx.bezierCurveTo(-r * 0.55, r * 0.2, -r * 0.12, -r * 0.05, 0, -r * 0.45);
      ctx.bezierCurveTo(r * 0.5, r * 0.1, r * 0.4, r * 0.5, 0, r * 0.72);
      ctx.fill();
    } else if (meta.emblem === 'chain') {
      ctx.strokeStyle = '#fff4b0';
      ctx.lineWidth = r * 0.34;
      ctx.beginPath();
      ctx.ellipse(-r * 0.38, 0, r * 0.55, r * 0.34, -0.2, 0, TAU);
      ctx.stroke();
      ctx.strokeStyle = '#b77a10';
      ctx.lineWidth = r * 0.22;
      ctx.beginPath();
      ctx.ellipse(r * 0.38, 0, r * 0.55, r * 0.34, -0.2, 0, TAU);
      ctx.stroke();
      ctx.strokeStyle = '#fff6c2';
      ctx.lineWidth = r * 0.12;
      ctx.beginPath();
      ctx.ellipse(r * 0.38, 0, r * 0.55, r * 0.34, -0.2, 0, TAU);
      ctx.stroke();
    } else if (meta.emblem === 'attack') {
      ctx.strokeStyle = '#fff3d0';
      ctx.lineWidth = r * 0.3;
      ctx.beginPath();
      ctx.moveTo(-r * 0.8, r * 0.8);
      ctx.lineTo(r * 0.8, -r * 0.8);
      ctx.moveTo(r * 0.8, r * 0.8);
      ctx.lineTo(-r * 0.8, -r * 0.8);
      ctx.stroke();
      ctx.strokeStyle = '#8d1220';
      ctx.lineWidth = r * 0.16;
      ctx.beginPath();
      ctx.moveTo(-r * 0.8, r * 0.8);
      ctx.lineTo(r * 0.8, -r * 0.8);
      ctx.moveTo(r * 0.8, r * 0.8);
      ctx.lineTo(-r * 0.8, -r * 0.8);
      ctx.stroke();
      ctx.fillStyle = '#ffd84d';
      ctx.beginPath();
      ctx.arc(0, 0, r * 0.2, 0, TAU);
      ctx.fill();
    } else if (meta.emblem === 'shield') {
      ctx.fillStyle = '#e9fff2';
      ctx.strokeStyle = '#064d32';
      ctx.lineWidth = Math.max(1.5, r * 0.1);
      ctx.beginPath();
      ctx.moveTo(0, -r);
      ctx.lineTo(r * 0.85, -r * 0.62);
      ctx.lineTo(r * 0.72, r * 0.35);
      ctx.quadraticCurveTo(r * 0.35, r * 0.95, 0, r);
      ctx.quadraticCurveTo(-r * 0.35, r * 0.95, -r * 0.72, r * 0.35);
      ctx.lineTo(-r * 0.85, -r * 0.62);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = '#2cc98c';
      starPath(ctx, 0, -r * 0.05, r * 0.45, r * 0.2, 5);
      ctx.fill();
    } else if (meta.emblem === 'key') {
      ctx.strokeStyle = '#6b4a00';
      ctx.fillStyle = '#ffd84d';
      ctx.lineWidth = Math.max(1.5, r * 0.14);
      ctx.beginPath();
      ctx.arc(-r * 0.35, -r * 0.35, r * 0.5, 0, TAU);
      ctx.fill();
      ctx.stroke();
      ctx.beginPath();
      ctx.moveTo(-r * 0.05, 0);
      ctx.lineTo(r * 0.85, r * 0.8);
      ctx.lineTo(r * 0.55, r * 0.95);
      ctx.moveTo(r * 0.3, r * 0.45);
      ctx.lineTo(r * 0.62, r * 0.15);
      ctx.stroke();
      ctx.fillStyle = '#6b4a00';
      ctx.beginPath();
      ctx.arc(-r * 0.35, -r * 0.35, r * 0.16, 0, TAU);
      ctx.fill();
    } else if (meta.emblem === 'echo') {
      ctx.fillStyle = '#ffe98a';
      ctx.beginPath();
      ctx.arc(-r * 0.62, 0, r * 0.18, 0, TAU);
      ctx.fill();
      ctx.strokeStyle = '#f4efff';
      ctx.lineWidth = Math.max(1.5, r * 0.14);
      for (let i = 0; i < 3; i++) {
        ctx.beginPath();
        ctx.arc(-r * 0.56, 0, r * (0.36 + i * 0.31), -0.68, 0.68);
        ctx.stroke();
      }
    } else if (meta.emblem === 'bomb') {
      ctx.fillStyle = '#2b3140';
      ctx.strokeStyle = '#11151f';
      ctx.lineWidth = Math.max(1.5, r * 0.1);
      ctx.beginPath();
      ctx.arc(-r * 0.1, r * 0.15, r * 0.72, 0, TAU);
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = '#fff6d6';
      ctx.globalAlpha = 0.55;
      ctx.beginPath();
      ctx.arc(-r * 0.35, -r * 0.12, r * 0.18, 0, TAU);
      ctx.fill();
      ctx.globalAlpha = 1;
      ctx.strokeStyle = '#b9832a';
      ctx.lineWidth = Math.max(1.5, r * 0.12);
      ctx.beginPath();
      ctx.moveTo(r * 0.25, -r * 0.42);
      ctx.quadraticCurveTo(r * 0.62, -r * 0.75, r * 0.82, -r * 0.35);
      ctx.stroke();
      ctx.fillStyle = '#ffe36e';
      starPath(ctx, r * 0.86, -r * 0.3, r * 0.26, r * 0.1, 4);
      ctx.fill();
    } else if (meta.emblem === 'skip') {
      ctx.fillStyle = '#f2fdff';
      ctx.strokeStyle = '#0b4f66';
      ctx.lineWidth = Math.max(1.2, r * 0.08);
      for (const offset of [-0.28, 0.18]) {
        ctx.beginPath();
        ctx.moveTo(r * (offset - 0.2), -r * 0.6);
        ctx.lineTo(r * (offset + 0.34), 0);
        ctx.lineTo(r * (offset - 0.2), r * 0.6);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();
      }
      ctx.fillRect(r * 0.58, -r * 0.6, r * 0.2, r * 1.2);
    } else {
      ctx.fillStyle = '#fff6c2';
      ctx.strokeStyle = '#8a5a00';
      ctx.lineWidth = Math.max(1.5, r * 0.1);
      starPath(ctx, 0, 0, r, r * 0.45, 5);
      ctx.fill();
      ctx.stroke();
    }

    ctx.restore();
  }

  function drawEdgeStuds(w, h, left, right) {
    const stud = Math.max(1.8, w * 0.085);
    const spots = (count) => (count <= 0 ? [] : count === 1 ? [0] : [-0.24, 0.24]);
    const yFor = (offset) => -h * 0.52 + offset * h;
    ctx.lineWidth = Math.max(1, stud * 0.45);
    ctx.strokeStyle = '#6b3d0b';
    for (const side of [-1, 1]) {
      const pips = side === -1 ? left : right;
      for (const offset of spots(pips)) {
        const x = side * (w / 2 - stud * 0.2);
        const y = yFor(offset);
        ctx.fillStyle = side === -1 ? '#fff8e7' : '#fff3c2';
        ctx.beginPath();
        ctx.arc(x, y, stud, 0, TAU);
        ctx.fill();
        ctx.stroke();
        ctx.fillStyle = '#f0a51a';
        ctx.beginPath();
        ctx.arc(x, y, stud * 0.42, 0, TAU);
        ctx.fill();
      }
    }
  }

  function drawTile(w, h, typeId, left, right, alpha, options = {}) {
    if (w < 2 || h < 2) return;
    const meta = STONES[typeId] ?? STONES.Unrevealed;
    const radius = Math.min(w, h) * 0.14;
    ctx.save();
    ctx.globalAlpha = clamp(alpha, 0, 1);

    if (options.thickness !== false) {
      ctx.fillStyle = meta.dark;
      roundedPath(ctx, -w / 2 + w * 0.055, -h + w * 0.05, w, h, radius);
      ctx.fill();
    }

    const body = ctx.createLinearGradient(0, -h, 0, 0);
    body.addColorStop(0, meta.light);
    body.addColorStop(0.46, meta.mid);
    body.addColorStop(1, meta.dark);
    ctx.fillStyle = body;
    roundedPath(ctx, -w / 2, -h, w, h, radius);
    ctx.fill();
    ctx.strokeStyle = 'rgba(74, 42, 9, 0.82)';
    ctx.lineWidth = Math.max(1.2, w * 0.03);
    ctx.stroke();

    ctx.strokeStyle = 'rgba(255, 255, 255, 0.42)';
    ctx.lineWidth = Math.max(1, w * 0.012);
    roundedPath(ctx, -w / 2 + w * 0.055, -h + w * 0.055, w * 0.89, h * 0.88, radius * 0.8);
    ctx.stroke();

    const medallion = Math.min(w * 0.27, h * 0.2);
    if (!options.simple && medallion > 5) {
      const cy = -h * 0.56;
      ctx.fillStyle = 'rgba(255, 249, 226, 0.94)';
      ctx.strokeStyle = 'rgba(90, 50, 8, 0.3)';
      ctx.lineWidth = Math.max(1, w * 0.02);
      ctx.beginPath();
      ctx.arc(0, cy, medallion, 0, TAU);
      ctx.fill();
      ctx.stroke();
      drawEmblem(typeId, 0, cy, medallion * 0.78);
      drawEdgeStuds(w, h, left, right);
    }

    const shine = options.shine ?? 0.3;
    const sx = -w / 2 + shine * w;
    ctx.fillStyle = 'rgba(255, 255, 255, 0.16)';
    ctx.beginPath();
    ctx.moveTo(sx - w * 0.18, -h);
    ctx.lineTo(sx + w * 0.12, -h);
    ctx.lineTo(sx + w * 0.42, 0);
    ctx.lineTo(sx + w * 0.1, 0);
    ctx.closePath();
    ctx.fill();

    if (options.crack > 0) {
      ctx.strokeStyle = `rgba(62, 22, 4, ${options.crack * 0.9})`;
      ctx.lineWidth = Math.max(1.5, w * 0.035);
      ctx.beginPath();
      ctx.moveTo(-w * 0.12, -h * 0.94);
      ctx.lineTo(w * 0.04, -h * 0.62);
      ctx.lineTo(-w * 0.08, -h * 0.38);
      ctx.lineTo(w * 0.1, -h * 0.12);
      ctx.moveTo(w * 0.04, -h * 0.62);
      ctx.lineTo(w * 0.36, -h * 0.52);
      ctx.stroke();
    }

    if (options.glow) {
      ctx.strokeStyle = meta.glow;
      ctx.lineWidth = Math.max(2, w * 0.045);
      ctx.globalAlpha = clamp(alpha, 0, 1) * 0.9;
      roundedPath(ctx, -w / 2, -h, w, h, radius);
      ctx.stroke();
    }

    if (options.rim) {
      ctx.strokeStyle = options.rim;
      ctx.lineWidth = Math.max(1.5, w * 0.026);
      ctx.globalAlpha = clamp(alpha, 0, 1) * 0.95;
      roundedPath(ctx, -w / 2 + w * 0.025, -h + w * 0.025, w * 0.95, h * 0.95, radius);
      ctx.stroke();
    }

    ctx.restore();
  }

  function worldStone(typeId, left, right, z, tilt, alpha, options = {}) {
    const x = pathX(z);
    const base = project(x, 0, z);
    if (base.d < 0.5) return;
    const top = project(x, STONE_H * Math.cos(tilt), z + STONE_H * Math.sin(tilt));
    const fog = clamp((base.d - 6) / 42, 0, 1);
    const a = alpha * (1 - fog * 0.72);
    if (a < 0.015) return;

    const width = STONE_W * base.s;
    const dx = top.x - base.x;
    const dy = top.y - base.y;
    const length = Math.hypot(dx, dy);
    const rotation = Math.atan2(dy, dx) + Math.PI / 2;

    if (!options.skipShadow) {
      ctx.save();
      ctx.globalAlpha = a * (options.shadowAlpha ?? 0.2) * (1 - fog * 0.5);
      ctx.fillStyle = '#5a3208';
      ctx.beginPath();
      ctx.ellipse(base.x, base.y + 2, width * 0.52, Math.max(2, width * 0.14), 0, 0, TAU);
      ctx.fill();
      ctx.restore();
    }

    if (length < 2.5) {
      ctx.save();
      ctx.globalAlpha = a;
      ctx.fillStyle = STONES[typeId]?.mid ?? '#ffd45c';
      ctx.beginPath();
      ctx.ellipse(base.x, base.y, width * 0.55, Math.max(2, width * 0.13), 0, 0, TAU);
      ctx.fill();
      ctx.restore();
      return;
    }

    ctx.save();
    ctx.translate(base.x, base.y);
    ctx.rotate(rotation);
    drawTile(width, length, typeId, left, right, a, {
      simple: options.simple ?? (width < 40 || length < 42),
      glow: options.glow,
      rim: options.rim,
      shine: options.shine ?? 0.28,
      thickness: width > 22,
    });
    ctx.restore();
  }

  function drawSky(now) {
    const w = view.w;
    const h = view.h;
    const horizon = view.horizon;
    const sky = ctx.createLinearGradient(0, -20, 0, horizon + h * 0.12);
    sky.addColorStop(0, '#4fd7ff');
    sky.addColorStop(0.42, '#22b2f6');
    sky.addColorStop(0.78, '#83ecff');
    sky.addColorStop(1, '#fff0b8');
    ctx.fillStyle = sky;
    ctx.fillRect(-40, -40, w + 80, horizon + h * 0.14 + 40);

    const sunX = w * 0.78 + view.camX * 8;
    const sunY = h * 0.19;
    const sunR = h * 0.24;
    const rays = ctx.createRadialGradient(sunX, sunY, 0, sunX, sunY, sunR);
    rays.addColorStop(0, 'rgba(255, 255, 220, 0.95)');
    rays.addColorStop(0.22, 'rgba(255, 240, 130, 0.6)');
    rays.addColorStop(1, 'rgba(255, 220, 90, 0)');
    ctx.fillStyle = rays;
    ctx.beginPath();
    ctx.arc(sunX, sunY, sunR, 0, TAU);
    ctx.fill();

    ctx.save();
    ctx.translate(sunX, sunY);
    ctx.rotate(now * 0.00002);
    ctx.globalCompositeOperation = 'lighter';
    ctx.fillStyle = 'rgba(255, 246, 170, 0.1)';
    for (let i = 0; i < 12; i++) {
      ctx.rotate(TAU / 12);
      ctx.beginPath();
      ctx.moveTo(0, 0);
      ctx.lineTo(-sunR * 0.11, -sunR * 1.9);
      ctx.lineTo(sunR * 0.11, -sunR * 1.9);
      ctx.closePath();
      ctx.fill();
    }
    ctx.restore();
    ctx.globalCompositeOperation = 'source-over';

    for (let i = 0; i < 5; i++) {
      const drift = ((now * 0.006 + i * 190 + view.camX * 26) % (w + 320)) - 160;
      drawCloud(drift, h * (0.1 + i * 0.045), 0.55 + i * 0.11, 0.72 - i * 0.07);
    }

    const balloonX = w * 0.2 + Math.sin(now * 0.00016) * w * 0.04;
    const balloonY = h * 0.16 + Math.sin(now * 0.00023) * h * 0.012;
    drawBalloon(balloonX, balloonY, h * 0.00013);
  }

  function drawCloud(x, y, scale, alpha) {
    ctx.save();
    ctx.translate(x, y);
    ctx.scale(scale, scale);
    ctx.globalAlpha = alpha;
    ctx.fillStyle = 'rgba(255, 255, 255, 0.92)';
    ctx.beginPath();
    ctx.arc(-30, 7, 19, 0, TAU);
    ctx.arc(0, -5, 27, 0, TAU);
    ctx.arc(31, 5, 21, 0, TAU);
    ctx.arc(59, 9, 14, 0, TAU);
    ctx.fill();
    ctx.fillStyle = 'rgba(201, 242, 255, 0.55)';
    ctx.beginPath();
    ctx.ellipse(8, 16, 54, 9, 0, 0, TAU);
    ctx.fill();
    ctx.restore();
  }

  function drawBalloon(x, y, scale) {
    ctx.save();
    ctx.translate(x, y);
    ctx.scale(scale * 900, scale * 900);
    const colors = ['#ff8fb8', '#ffe36e', '#7ee36b', '#6fd8ff'];
    for (let i = 0; i < 4; i++) {
      ctx.fillStyle = colors[i];
      ctx.beginPath();
      ctx.moveTo(0, -1.1);
      ctx.quadraticCurveTo((i - 1.5) * 0.8, -1.3, (i - 1.5) * 0.55, 0.55);
      ctx.quadraticCurveTo((i - 1.5) * 0.18, 0.9, 0, 0.9);
      ctx.closePath();
      ctx.fill();
    }
    ctx.strokeStyle = 'rgba(90, 50, 8, 0.65)';
    ctx.lineWidth = 0.035;
    ctx.beginPath();
    ctx.moveTo(-0.18, 0.9);
    ctx.lineTo(-0.1, 1.16);
    ctx.moveTo(0.18, 0.9);
    ctx.lineTo(0.1, 1.16);
    ctx.stroke();
    ctx.fillStyle = '#b96508';
    ctx.fillRect(-0.13, 1.13, 0.26, 0.16);
    ctx.restore();
  }

  function drawHills(now) {
    const w = view.w;
    const h = view.h;
    const horizon = view.horizon;
    const shift = Math.sin(view.camX * 0.7) * 14 + view.camZ * 0.6;

    ctx.save();
    ctx.globalAlpha = 0.45;
    const bands = ['#ff8f8f', '#ffc76a', '#ffe873', '#7ee36b', '#6fd8ff', '#a98bff'];
    for (let i = 0; i < bands.length; i++) {
      ctx.strokeStyle = bands[i];
      ctx.lineWidth = Math.max(5, w * 0.02);
      ctx.beginPath();
      ctx.arc(w * 0.16 - shift * 0.12, horizon + 12, w * (0.36 + i * 0.014), Math.PI * 1.02, Math.PI * 1.7);
      ctx.stroke();
    }
    ctx.restore();

    const far = ctx.createLinearGradient(0, horizon - 6, 0, horizon + h * 0.2);
    far.addColorStop(0, '#b7ff86');
    far.addColorStop(1, '#3fbf4e');
    ctx.fillStyle = far;
    ctx.beginPath();
    ctx.ellipse(w * 0.08 - shift * 0.08, horizon + h * 0.1, w * 0.52, h * 0.18, 0, 0, TAU);
    ctx.ellipse(w * 0.9 - shift * 0.05, horizon + h * 0.09, w * 0.62, h * 0.2, 0, 0, TAU);
    ctx.fill();

    const near = ctx.createLinearGradient(0, horizon + h * 0.06, 0, h);
    near.addColorStop(0, '#72df60');
    near.addColorStop(0.45, '#43c44e');
    near.addColorStop(1, '#1b7d35');
    ctx.fillStyle = near;
    ctx.beginPath();
    ctx.moveTo(-40, h + 40);
    ctx.lineTo(-40, horizon + h * 0.12);
    ctx.bezierCurveTo(w * 0.18, horizon + h * 0.04, w * 0.32, horizon + h * 0.2, w * 0.52, horizon + h * 0.13);
    ctx.bezierCurveTo(w * 0.72, horizon + h * 0.05, w * 0.86, horizon + h * 0.17, w + 40, horizon + h * 0.08);
    ctx.lineTo(w + 40, h + 40);
    ctx.closePath();
    ctx.fill();

    ctx.save();
    ctx.globalAlpha = 0.12;
    ctx.fillStyle = '#fff7bf';
    ctx.beginPath();
    ctx.ellipse(w * 0.35, horizon + h * 0.09, w * 0.3, h * 0.02, 0, 0, TAU);
    ctx.fill();
    ctx.restore();

    ctx.fillStyle = 'rgba(28, 124, 48, 0.32)';
    for (let i = 0; i < 18; i++) {
      const x = ((i * 53) % 100) / 100 * w;
      const y = horizon + h * 0.13 + ((i * 37) % 17) / 17 * h * 0.05;
      const size = 2 + (i % 4);
      ctx.beginPath();
      ctx.ellipse(x + Math.sin(now * 0.001 + i) * 2, y, size * 2.4, size, 0, 0, TAU);
      ctx.fill();
    }
  }

  function drawRoad() {
    const w = view.w;
    const h = view.h;
    const near = view.camZ + 0.9;
    const far = view.camZ + 58;
    const steps = 42;
    const left = [];
    const right = [];

    for (let i = 0; i <= steps; i++) {
      const t = i / steps;
      const z = near + Math.pow(t, 1.55) * (far - near);
      const center = pathX(z);
      left.push(project(center - 3.25, 0, z));
      right.push(project(center + 3.25, 0, z));
    }

    const board = ctx.createLinearGradient(0, view.horizon, 0, h);
    board.addColorStop(0, 'rgba(255, 244, 186, 0.98)');
    board.addColorStop(0.28, '#ffd968');
    board.addColorStop(0.68, '#f6b13a');
    board.addColorStop(1, '#df8a22');
    ctx.fillStyle = board;
    ctx.beginPath();
    ctx.moveTo(left[0].x, left[0].y);
    for (let i = 1; i < left.length; i++) ctx.lineTo(left[i].x, left[i].y);
    for (let i = right.length - 1; i >= 0; i--) ctx.lineTo(right[i].x, right[i].y);
    ctx.closePath();
    ctx.fill();

    ctx.strokeStyle = 'rgba(255, 248, 206, 0.8)';
    ctx.lineWidth = Math.max(2, w * 0.008);
    ctx.beginPath();
    ctx.moveTo(left[0].x, left[0].y);
    for (let i = 1; i < left.length; i++) ctx.lineTo(left[i].x, left[i].y);
    ctx.moveTo(right[0].x, right[0].y);
    for (let i = 1; i < right.length; i++) ctx.lineTo(right[i].x, right[i].y);
    ctx.stroke();

    for (let i = 0; i < 27; i++) {
      const t = i / 27;
      const z = view.camZ + 1.2 + Math.pow(t, 1.7) * 48;
      const center = pathX(z);
      const a = project(center - 3.2, 0.005, z);
      const b = project(center + 3.2, 0.005, z);
      const fade = clamp(1 - (a.d - 3) / 42, 0, 1);
      ctx.strokeStyle = `rgba(139, 72, 8, ${0.24 * fade})`;
      ctx.lineWidth = Math.max(1, a.s * 0.018);
      ctx.beginPath();
      ctx.moveTo(a.x, a.y);
      ctx.lineTo(b.x, b.y);
      ctx.stroke();
    }

    for (let i = 0; i < 19; i++) {
      const z = view.camZ + 2.4 + i * 1.18 + (view.camZ * 0.38) % 1.18;
      const p = project(pathX(z), 0.012, z);
      const size = clamp(p.s * 0.055, 1, 8);
      ctx.save();
      ctx.globalAlpha = clamp(0.55 - (p.d - 4) * 0.012, 0.08, 0.55);
      ctx.translate(p.x, p.y);
      ctx.rotate(Math.PI / 4);
      ctx.fillStyle = '#fff5bf';
      ctx.fillRect(-size / 2, -size / 2, size, size);
      ctx.restore();
    }

    const shade = ctx.createLinearGradient(0, h * 0.66, 0, h);
    shade.addColorStop(0, 'rgba(90, 45, 4, 0)');
    shade.addColorStop(1, 'rgba(90, 45, 4, 0.25)');
    ctx.fillStyle = shade;
    ctx.fillRect(0, h * 0.66, w, h * 0.34);
  }

  function drawRails(now) {
    const sides = [-1, 1];
    const zStart = view.camZ + 1.6;
    for (const side of sides) {
      const posts = [];
      for (let i = 0; i < 15; i++) {
        const z = zStart + i * 2.15;
        const p = project(pathX(z) + side * 3.55, 0, z);
        const top = project(pathX(z) + side * 3.55, 0.95, z);
        const fade = clamp(1 - (p.d - 3) / 30, 0, 1);
        if (fade <= 0.02 || p.x < -40 || p.x > view.w + 40) continue;
        posts.push({ z, x: p.x, y: p.y, top: top.y, fade });
        ctx.strokeStyle = `rgba(138, 74, 12, ${0.7 * fade})`;
        ctx.lineWidth = Math.max(1.2, p.s * 0.035);
        ctx.beginPath();
        ctx.moveTo(p.x, p.y);
        ctx.lineTo(top.x, top.y);
        ctx.stroke();
        ctx.fillStyle = `rgba(255, 231, 120, ${0.9 * fade})`;
        ctx.strokeStyle = `rgba(122, 62, 4, ${0.8 * fade})`;
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.arc(top.x, top.y, Math.max(1.5, p.s * 0.045), 0, TAU);
        ctx.fill();
        ctx.stroke();
      }
      if (posts.length > 1) {
        ctx.strokeStyle = 'rgba(255, 246, 176, 0.42)';
        ctx.lineWidth = Math.max(1, view.w * 0.004);
        ctx.beginPath();
        ctx.moveTo(posts[0].x, posts[0].top);
        for (let i = 1; i < posts.length; i++) ctx.lineTo(posts[i].x, posts[i].top);
        ctx.stroke();
      }
    }

    for (let i = 0; i < 11; i++) {
      const z = zStart + i * 4.3;
      const side = i % 2 === 0 ? -1 : 1;
      const x = pathX(z) + side * 3.55;
      const base = project(x, 0.93, z);
      const tip = project(x + Math.sin(now * 0.004 + i) * 0.18, 0.45, z + 0.38);
      const fade = clamp(1 - (base.d - 3) / 28, 0, 1);
      if (fade <= 0.03) continue;
      ctx.save();
      ctx.globalAlpha = 0.85 * fade;
      ctx.fillStyle = CONFETTI[i % CONFETTI.length];
      ctx.beginPath();
      ctx.moveTo(base.x, base.y);
      ctx.lineTo(base.x + (tip.x - base.x) * 0.7, tip.y);
      ctx.lineTo(base.x + (tip.x - base.x) * 0.2 + (side > 0 ? 5 : -5), base.y + 4);
      ctx.closePath();
      ctx.fill();
      ctx.restore();
    }
  }

  function drawAmbient(now) {
    const w = view.w;
    const h = view.h;
    for (let i = 0; i < 22; i++) {
      const x = ((i * 53) % 100) / 100 * w + Math.sin(now * 0.0006 + i * 1.7) * 16;
      const y = ((now * (0.00002 + (i % 5) * 0.000008) * h + (i * 97) % h) % (h + 100)) - 50;
      const size = 2 + (i % 4);
      ctx.save();
      ctx.globalAlpha = 0.32 + (i % 5) * 0.05;
      ctx.translate(x, y);
      ctx.rotate(now * 0.001 + i);
      ctx.fillStyle = CONFETTI[i % CONFETTI.length];
      ctx.fillRect(-size / 2, -size, size, size * 2);
      ctx.restore();
    }
  }

  function drawAheadStones() {
    for (let i = AHEAD_STONES - 1; i >= 0; i--) {
      const z = head.z + 1.6 + i * SPACING;
      const x = pathX(z);
      const p = project(x, 0, z);
      if (p.d < 1) continue;
      const alpha = Math.max(0.28, 0.94 - i * 0.045);
      const tint = CONFETTI[i % CONFETTI.length];
      ctx.save();
      ctx.globalAlpha = clamp(alpha, 0, 1);
      ctx.fillStyle = tint;
      ctx.beginPath();
      ctx.ellipse(p.x, p.y + 2, STONE_W * p.s * 0.55, Math.max(3, STONE_W * p.s * 0.16), 0, 0, TAU);
      ctx.fill();
      ctx.restore();
      worldStone('Unrevealed', 0, 0, z, 0, clamp(alpha, 0, 1), {
        simple: i > 1,
        glow: i === 0,
        rim: tint,
        shine: 0.2,
      });
      if (i < 3) {
        const top = project(x, STONE_H + 0.16, z);
        ctx.save();
        ctx.globalAlpha = clamp(alpha, 0, 1) * 0.58;
        ctx.fillStyle = '#fff5c0';
        starPath(ctx, top.x, top.y, Math.max(2, p.s * 0.045), Math.max(1, p.s * 0.018), 4);
        ctx.fill();
        ctx.restore();
      }
    }
  }

  function drawTrail(now) {
    const ordered = [...lineStones].sort((a, b) => b.z - a.z);
    for (let i = 0; i < ordered.length; i++) {
      const stone = ordered[i];
      worldStone(stone.typeId, stone.left, stone.right, stone.z, stone.tilt, stone.alpha * 0.95, {
        glow: i === ordered.length - 1,
        simple: stone.z - view.camZ > 12,
        shadowAlpha: 0.14,
        shine: 0.25 + Math.sin(now * 0.0008 + i) * 0.05,
      });
    }
  }

  function drawHead(now) {
    const meta = STONES[head.typeId] ?? STONES.Unrevealed;
    const ground = project(pathX(head.z), 0, head.z);
    const pulse = 0.5 + Math.sin(now * 0.0028) * 0.5;
    const hover = head.mode === 'idle' && !reduceMotion ? 0.17 + Math.sin(now * 0.0022) * 0.05 : 0;
    const base = project(pathX(head.z), hover, head.z);
    let flip = 1;
    let tilt = 0;
    let alpha = 1;
    let scale = 1;
    let crack = 0;
    let squash = 0;

    if (head.mode === 'idle') {
      tilt = reduceMotion ? 0 : Math.sin(now * 0.0017) * 0.02;
      scale = 1 + Math.sin(now * 0.0024) * 0.01;
    } else if (head.mode === 'enter') {
      const q = clamp((now - head.started) / 420, 0, 1);
      flip = 1;
      scale = 0.72 + 0.28 * easeOutBack(q);
      alpha = 0.86 + 0.14 * q;
    } else if (head.mode === 'reveal') {
      const q = clamp((now - head.started) / head.duration, 0, 1);
      const flipQ = clamp(q / 0.42, 0, 1);
      flip = easeInOutCubic(flipQ);
      const fallQ = clamp((q - 0.46) / 0.54, 0, 1);
      tilt = head.matched ? Math.min(1.04, easeOutBack(fallQ)) * Math.PI * 0.48 : -easeOutCubic(fallQ) * 0.52;
      scale = 1 + Math.sin(flipQ * Math.PI) * 0.1;
      if (!head.matched) {
        crack = fallQ;
        view.shake = Math.max(view.shake, fallQ * 0.7);
      }
    } else if (head.mode === 'landed') {
      alpha = clamp(1 - (now - head.landedAt) / 160, 0, 1);
      tilt = Math.PI * 0.48;
    } else if (head.mode === 'broken') {
      const q = clamp((now - head.brokenAt) / 900, 0, 1);
      flip = 1;
      tilt = -0.4 - q * 0.45;
      alpha = 1 - q * 0.8;
      crack = 1;
    }
    const pressAge = (now - head.pressAt) / 240;
    if (pressAge < 1) squash = (1 - pressAge) * 0.1;

    const top = project(pathX(head.z), hover + STONE_H * Math.cos(tilt), head.z + STONE_H * Math.sin(tilt));
    const dx = top.x - base.x;
    const dy = top.y - base.y;
    const length = Math.max(2, Math.hypot(dx, dy));
    const width = STONE_W * base.s * scale;
    const face = flip > 0.5;

    if (alpha > 0.01) {
      const aura = ctx.createRadialGradient(base.x, top.y + length * 0.36, 0, base.x, top.y + length * 0.36, width * 1.5);
      aura.addColorStop(0, `${meta.glow}55`);
      aura.addColorStop(0.45, `${meta.glow}22`);
      aura.addColorStop(1, `${meta.glow}00`);
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      ctx.fillStyle = aura;
      ctx.beginPath();
      ctx.arc(base.x, top.y + length * 0.36, width * 1.5, 0, TAU);
      ctx.fill();
      ctx.restore();
    }

    ctx.save();
    ctx.globalAlpha = 0.55 + pulse * 0.2;
    const pedestal = ctx.createRadialGradient(ground.x, ground.y, 0, ground.x, ground.y, width * 1.2);
    pedestal.addColorStop(0, 'rgba(255, 250, 200, 0.55)');
    pedestal.addColorStop(0.55, 'rgba(255, 211, 90, 0.22)');
    pedestal.addColorStop(1, 'rgba(255, 180, 40, 0)');
    ctx.fillStyle = pedestal;
    ctx.beginPath();
    ctx.ellipse(ground.x, ground.y, width * 1.2, width * 0.3, 0, 0, TAU);
    ctx.fill();
    ctx.strokeStyle = 'rgba(255, 246, 180, 0.75)';
    ctx.lineWidth = Math.max(1.5, width * 0.015);
    ctx.beginPath();
    ctx.ellipse(ground.x, ground.y, width * 0.82, width * 0.21, 0, 0, TAU);
    ctx.stroke();
    ctx.strokeStyle = `${meta.glow}aa`;
    ctx.lineWidth = Math.max(2, width * 0.026);
    ctx.setLineDash([width * 0.12, width * 0.09]);
    ctx.lineDashOffset = -now * 0.02;
    ctx.beginPath();
    ctx.ellipse(ground.x, ground.y, width * (0.96 + pulse * 0.04), width * 0.25, 0, 0, TAU);
    ctx.stroke();
    ctx.setLineDash([]);
    ctx.restore();

    if (alpha > 0.01) {
      ctx.save();
      ctx.globalAlpha = 0.3 * alpha;
      ctx.fillStyle = '#4a2a09';
      ctx.beginPath();
      ctx.ellipse(ground.x, ground.y + 3, width * 0.5, width * 0.13, 0, 0, TAU);
      ctx.fill();
      ctx.restore();
    }

    if (alpha > 0.01) {
      const paint = (tiltValue, alphaValue, detail) => {
        const slot = project(
          pathX(head.z),
          hover + STONE_H * Math.cos(tiltValue),
          head.z + STONE_H * Math.sin(tiltValue),
        );
        const slant = Math.atan2(slot.y - base.y, slot.x - base.x) + Math.PI / 2;
        const slotLength = Math.max(2, Math.hypot(slot.x - base.x, slot.y - base.y));
        const flipScale = Math.max(0.035, Math.abs(Math.cos(flip * Math.PI)));
        ctx.save();
        ctx.translate(base.x, base.y);
        ctx.rotate(slant);
        ctx.scale(flipScale * (1 + squash * 0.6), 1 - squash);
        drawTile(width, slotLength, face ? head.typeId : 'Unrevealed', head.left, head.right, alphaValue, {
          shine: 0.25 + Math.sin(now * 0.0015) * 0.12,
          glow: detail && (head.mode === 'reveal' || head.mode === 'idle'),
          crack,
          thickness: detail,
        });
        ctx.restore();
      };
      if (head.mode === 'reveal' && head.matched && tilt > 0.16) {
        paint(tilt - 0.13, alpha * 0.09, false);
        paint(tilt - 0.065, alpha * 0.16, false);
      }
      paint(tilt, alpha, true);
    }
  }

  function drawParticles() {
    for (const p of particles) {
      const fade = clamp(p.life / p.max, 0, 1);
      ctx.save();
      ctx.globalAlpha = fade;
      if (p.kind === 'spark') {
        ctx.globalCompositeOperation = 'lighter';
        ctx.fillStyle = p.color;
        starPath(ctx, p.x, p.y, p.size * fade, p.size * 0.38 * fade, 4);
        ctx.fill();
      } else if (p.kind === 'confetti') {
        ctx.translate(p.x, p.y);
        ctx.rotate(p.rot);
        ctx.fillStyle = p.color;
        ctx.fillRect(-p.size / 2, -p.size * 0.8, p.size, p.size * 1.6);
      } else {
        ctx.globalAlpha = fade * 0.45;
        ctx.fillStyle = p.color;
        ctx.beginPath();
        ctx.arc(p.x, p.y, p.size, 0, TAU);
        ctx.fill();
      }
      ctx.restore();
    }
  }

  function drawRings() {
    for (const r of rings) {
      const q = 1 - r.life / r.max;
      ctx.save();
      ctx.globalAlpha = (1 - q) * 0.75;
      ctx.strokeStyle = r.color;
      ctx.lineWidth = Math.max(1.5, 4 * (1 - q));
      ctx.beginPath();
      ctx.ellipse(r.x, r.y, (14 + q * 130) * r.scale, (5 + q * 40) * r.scale, 0, 0, TAU);
      ctx.stroke();
      ctx.restore();
    }
  }

  function drawPops() {
    for (const p of pops) {
      const q = 1 - p.life / p.max;
      const scale = q < 0.22 ? easeOutBack(q / 0.22) : 1;
      ctx.save();
      ctx.globalAlpha = clamp(p.life / p.max * 1.8, 0, 1);
      ctx.translate(p.x, p.y);
      ctx.scale(scale, scale);
      ctx.font = `900 ${Math.max(18, view.h * 0.034)}px ${DISPLAY_FONT}`;
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.lineWidth = Math.max(3, view.h * 0.006);
      ctx.strokeStyle = 'rgba(74, 42, 9, 0.8)';
      ctx.strokeText(p.text, 0, 0);
      ctx.fillStyle = p.color;
      ctx.fillText(p.text, 0, 0);
      ctx.restore();
    }
  }

  function drawForeground(now) {
    const w = view.w;
    const h = view.h;
    const shade = ctx.createRadialGradient(w * 0.5, h * 0.58, h * 0.28, w * 0.5, h * 0.58, h * 0.92);
    shade.addColorStop(0, 'rgba(12, 62, 88, 0)');
    shade.addColorStop(1, 'rgba(12, 62, 88, 0.24)');
    ctx.fillStyle = shade;
    ctx.fillRect(0, 0, w, h);

    const bottom = ctx.createLinearGradient(0, h * 0.76, 0, h);
    bottom.addColorStop(0, 'rgba(255, 248, 214, 0)');
    bottom.addColorStop(1, 'rgba(255, 248, 214, 0.28)');
    ctx.fillStyle = bottom;
    ctx.fillRect(0, h * 0.76, w, h * 0.24);

    for (let i = 0; i < 12; i++) {
      const x = ((i * 67) % 100) / 100 * w + Math.sin(now * 0.0005 + i) * 14;
      const y = h * (0.55 + ((i * 29) % 45) / 100) - ((now * 0.006 * (i % 3 + 1)) % (h * 0.35));
      const r = 1.5 + (i % 5);
      ctx.save();
      ctx.globalAlpha = 0.2 + (i % 4) * 0.06;
      ctx.fillStyle = i % 2 ? '#fff8d0' : '#bff8ff';
      ctx.beginPath();
      ctx.arc(x, y, r, 0, TAU);
      ctx.fill();
      ctx.restore();
    }
  }

  function drawBreak(now) {
    if (view.breakGlow < 0.01) return;
    const w = view.w;
    const h = view.h;
    const a = view.breakGlow;
    const glow = ctx.createRadialGradient(w / 2, h * 0.52, h * 0.1, w / 2, h * 0.52, h * 0.78);
    glow.addColorStop(0, `rgba(255, 80, 70, 0)`);
    glow.addColorStop(1, `rgba(160, 20, 20, ${0.32 * a})`);
    ctx.fillStyle = glow;
    ctx.fillRect(0, 0, w, h);

    ctx.save();
    ctx.translate(w / 2, h * 0.55);
    ctx.strokeStyle = `rgba(255, 236, 200, ${0.55 * a})`;
    ctx.lineWidth = Math.max(1, w * 0.004);
    for (let i = 0; i < 18; i++) {
      const angle = (i / 18) * TAU + now * 0.0004;
      const inner = h * 0.18;
      const outer = h * (0.5 + (i % 3) * 0.12);
      ctx.beginPath();
      ctx.moveTo(Math.cos(angle) * inner, Math.sin(angle) * inner);
      ctx.lineTo(Math.cos(angle) * outer, Math.sin(angle) * outer);
      ctx.stroke();
    }
    ctx.restore();
  }

  function drawFlash() {
    if (view.flash < 0.01) return;
    ctx.save();
    ctx.globalAlpha = view.flash;
    ctx.fillStyle = view.flashColor;
    ctx.fillRect(0, 0, view.w, view.h);
    ctx.restore();
  }

  function render(now) {
    const w = view.w;
    const h = view.h;
    ctx.setTransform(view.dpr, 0, 0, view.dpr, 0, 0);
    ctx.clearRect(0, 0, w, h);
    const shakeX = reduceMotion ? 0 : Math.sin(now * 0.11) * view.shake * 9 + Math.sin(now * 0.037) * view.shake * 3;
    const shakeY = reduceMotion ? 0 : Math.cos(now * 0.093) * view.shake * 7;
    ctx.save();
    ctx.translate(shakeX, shakeY);
    if (!reduceMotion) {
      ctx.translate(w / 2, h / 2);
      ctx.rotate(Math.sin(now * 0.07) * view.shake * 0.004);
      ctx.translate(-w / 2, -h / 2);
    }
    drawSky(now);
    drawHills(now);
    drawRoad();
    drawRails(now);
    drawAmbient(now);
    drawAheadStones();
    drawTrail(now);
    drawHead(now);
    drawParticles();
    drawRings();
    drawPops();
    drawForeground(now);
    ctx.restore();
    drawBreak(now);
    drawFlash();
  }

  function loop(now) {
    if (disposed) return;
    const dt = Math.min(0.05, Math.max(0.001, (now - last) / 1000));
    last = now;
    update(now, dt);
    render(now);
    raf = requestAnimationFrame(loop);
  }

  function start() {
    if (started || disposed) return;
    started = true;
    last = performance.now();
    raf = requestAnimationFrame(loop);
  }

  function dispose() {
    disposed = true;
    cancelAnimationFrame(raf);
  }

  return {
    start,
    resize,
    reveal,
    finish,
    press,
    celebrate,
    floatText,
    dispose,
    debugState: () => ({ head: head.mode, camZ: view.camZ, line: lineStones.length, particles: particles.length }),
  };
}
