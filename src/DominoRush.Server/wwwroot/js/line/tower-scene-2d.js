// The owner's tower drawn as a growing 2.5D fortress. Canvas 2D only: no assets, no network, no storage.
// Every visual layer is driven by the committed TowerView (levels, shields, tribute) and never invents state.

const OUTLINE = '#6b3c10';
const FONT = '"Arial Rounded MT Bold", "Segoe UI Rounded", system-ui, sans-serif';
const CONFETTI = ['#ff8fb8', '#ffe36e', '#7ee36b', '#6fd8ff', '#c79bff', '#ff9a5c'];
const clamp = (v, min, max) => Math.max(min, Math.min(max, v));
const TAU = Math.PI * 2;

function rounded(ctx, x, y, w, h, r) {
  const rr = Math.max(0, Math.min(r, w / 2, h / 2));
  ctx.beginPath();
  ctx.moveTo(x + rr, y);
  ctx.lineTo(x + w - rr, y);
  ctx.quadraticCurveTo(x + w, y, x + w, y + rr);
  ctx.lineTo(x + w, y + h - rr);
  ctx.quadraticCurveTo(x + w, y + h, x + w - rr, y + h);
  ctx.lineTo(x + rr, y + h);
  ctx.quadraticCurveTo(x, y + h, x, y + h - rr);
  ctx.lineTo(x, y + rr);
  ctx.quadraticCurveTo(x, y, x + rr, y);
  ctx.closePath();
}

function star(ctx, cx, cy, outer, inner = outer * 0.45, points = 5, rotation = -Math.PI / 2) {
  ctx.beginPath();
  for (let i = 0; i < points * 2; i++) {
    const radius = i % 2 === 0 ? outer : inner;
    const angle = rotation + (i * Math.PI) / points;
    const x = cx + Math.cos(angle) * radius;
    const y = cy + Math.sin(angle) * radius;
    if (i === 0) ctx.moveTo(x, y);
    else ctx.lineTo(x, y);
  }
  ctx.closePath();
}

function drawCloud(ctx, x, y, scale) {
  ctx.fillStyle = 'rgba(255, 255, 255, 0.86)';
  ctx.beginPath();
  ctx.arc(x, y, 20 * scale, 0, TAU);
  ctx.arc(x + 24 * scale, y - 8 * scale, 26 * scale, 0, TAU);
  ctx.arc(x + 52 * scale, y, 20 * scale, 0, TAU);
  ctx.rect(x, y, 52 * scale, 20 * scale);
  ctx.fill();
}

function drawWindow(ctx, x, y, w, h, lit, t) {
  ctx.fillStyle = lit ? '#ffe27a' : '#4c7fb8';
  ctx.strokeStyle = OUTLINE;
  ctx.lineWidth = 2;
  rounded(ctx, x, y, w, h, w * 0.48);
  ctx.fill();
  ctx.stroke();
  ctx.fillStyle = 'rgba(255, 255, 255, 0.35)';
  ctx.fillRect(x + w * 0.18, y + h * 0.12, w * 0.24, h * 0.35);
  if (lit) {
    const pulse = 0.55 + 0.25 * Math.sin(t * 2.2 + x);
    ctx.fillStyle = `rgba(255, 240, 150, ${pulse * 0.35})`;
    ctx.beginPath();
    ctx.arc(x + w / 2, y + h / 2, w * 0.95, 0, TAU);
    ctx.fill();
  }
}

function drawShield(ctx, cx, cy, size, filled) {
  ctx.save();
  ctx.translate(cx, cy);
  ctx.scale(size / 16, size / 16);
  ctx.beginPath();
  ctx.moveTo(0, -8);
  ctx.lineTo(7, -5);
  ctx.lineTo(7, 1);
  ctx.quadraticCurveTo(6, 6, 0, 9);
  ctx.quadraticCurveTo(-6, 6, -7, 1);
  ctx.lineTo(-7, -5);
  ctx.closePath();
  ctx.fillStyle = filled ? '#7ee8b6' : 'rgba(30, 40, 60, 0.28)';
  ctx.strokeStyle = filled ? '#0b6b49' : 'rgba(30, 40, 60, 0.45)';
  ctx.lineWidth = 2;
  ctx.fill();
  ctx.stroke();
  if (filled) {
    ctx.fillStyle = '#ffffff';
    ctx.beginPath();
    ctx.arc(-2, -3, 1.6, 0, TAU);
    ctx.fill();
  }
  ctx.restore();
}

function drawBanner(ctx, x, y, w, h, color, t) {
  ctx.save();
  ctx.translate(x, y);
  ctx.rotate(Math.sin(t * 2.4 + x) * 0.04);
  ctx.fillStyle = color;
  ctx.strokeStyle = OUTLINE;
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.moveTo(-w / 2, 0);
  ctx.lineTo(w / 2, 0);
  ctx.lineTo(w / 2, h * 0.8);
  ctx.lineTo(0, h);
  ctx.lineTo(-w / 2, h * 0.8);
  ctx.closePath();
  ctx.fill();
  ctx.stroke();
  ctx.fillStyle = '#ffd45c';
  ctx.fillRect(-w / 2 + 2, 3, w - 4, 4);
  ctx.restore();
}

function drawFlag(ctx, x, y, h, color, t) {
  ctx.strokeStyle = OUTLINE;
  ctx.lineWidth = 3;
  ctx.beginPath();
  ctx.moveTo(x, y);
  ctx.lineTo(x, y - h);
  ctx.stroke();
  const wave = Math.sin(t * 3.2 + x * 0.05) * h * 0.07;
  ctx.fillStyle = color;
  ctx.beginPath();
  ctx.moveTo(x, y - h);
  ctx.quadraticCurveTo(x + h * 0.3, y - h + wave, x + h * 0.62, y - h * 0.9);
  ctx.lineTo(x, y - h * 0.62);
  ctx.closePath();
  ctx.fill();
  ctx.stroke();
}

function drawCoins(ctx, x, y, count) {
  for (let i = 0; i < count; i++) {
    const cx = x + (i % 3) * 11 - Math.floor(i / 3) * 4;
    const cy = y - Math.floor(i / 3) * 5;
    ctx.fillStyle = '#ffd23f';
    ctx.strokeStyle = '#9a4b00';
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.ellipse(cx, cy, 6, 4, 0, 0, TAU);
    ctx.fill();
    ctx.stroke();
  }
}

export function createTowerScene2D(canvas, { onSelectZone } = {}) {
  const ctx = canvas?.getContext('2d');
  if (!ctx) return null;

  const reducedMotion = () => window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches ?? false;
  let view = null;
  let selected = null;
  let tiers = [];
  let particles = [];
  let pulses = new Map();
  let running = false;
  let raf = 0;
  let last = 0;
  let time = 0;
  let w = 1;
  let h = 1;
  let dpr = 1;

  function resize() {
    if (!canvas) return;
    dpr = Math.min(2, window.devicePixelRatio || 1);
    w = Math.max(1, canvas.clientWidth || 600);
    h = Math.max(1, canvas.clientHeight || 320);
    canvas.width = Math.round(w * dpr);
    canvas.height = Math.round(h * dpr);
    if (!running || reducedMotion()) draw(time);
  }

  function zoneWeight(zone) {
    const ratio = (zone.maxLevel || 10) > 0 ? (zone.level || 1) / zone.maxLevel : 0.1;
    return 0.86 + ratio * 0.74;
  }

  function layout() {
    if (!view || !view.zones || view.zones.length === 0) return { x: w / 2 };
    const zones = view.zones;
    const maxTotal = zones.reduce((sum, z) => sum + (z.maxLevel || 10), 0) || 1;
    const totalLevels = zones.reduce((sum, z) => sum + (z.level || 0), 0);
    const prestige = clamp(totalLevels / maxTotal, 0, 1);
    const groundY = h * 0.9;
    const towerH = h * (0.42 + prestige * 0.32);
    const baseW = Math.min(w * 0.5, 270) * (0.82 + prestige * 0.28);
    const weights = zones.map(zoneWeight);
    const weightSum = weights.reduce((a, b) => a + b, 0) || 1;
    let bottom = groundY;
    const result = [];
    for (let i = 0; i < zones.length; i++) {
      const zone = zones[i];
      const tierH = (towerH * weights[i]) / weightSum;
      const width = baseW * (1 - i * 0.1) * (0.94 + clamp((zone.level || 1) / (zone.maxLevel || 10), 0, 1) * 0.1);
      const x = w * 0.5 - width / 2;
      const top = bottom - tierH;
      result.push({ zone, i, x, top, width, height: tierH, bottom });
      bottom = top;
    }
    return { x: w * 0.5, groundY, tiers: result };
  }

  function drawBackground(t) {
    const sky = ctx.createLinearGradient(0, 0, 0, h);
    sky.addColorStop(0, '#7ee9ff');
    sky.addColorStop(0.55, '#38b6f5');
    sky.addColorStop(1, '#c8f4ff');
    ctx.fillStyle = sky;
    ctx.fillRect(0, 0, w, h);

    const sunX = w * 0.84;
    const sunY = h * 0.2;
    const glow = ctx.createRadialGradient(sunX, sunY, 4, sunX, sunY, h * 0.38);
    glow.addColorStop(0, 'rgba(255, 244, 170, 0.95)');
    glow.addColorStop(0.35, 'rgba(255, 223, 110, 0.35)');
    glow.addColorStop(1, 'rgba(255, 223, 110, 0)');
    ctx.fillStyle = glow;
    ctx.fillRect(0, 0, w, h);
    ctx.fillStyle = '#fff3a8';
    ctx.beginPath();
    ctx.arc(sunX, sunY, 26, 0, TAU);
    ctx.fill();

    const drift = reducedMotion() ? 0 : (t * 7) % (w + 220);
    const cloudSeeds = [[0.12, 0.16, 1], [0.48, 0.1, 0.75], [0.76, 0.24, 0.9]];
    for (const [fx, fy, sc] of cloudSeeds) {
      const x = ((fx * (w + 220) + drift) % (w + 220)) - 110;
      drawCloud(ctx, x, h * fy, sc);
    }

    ctx.fillStyle = '#7bdc6f';
    ctx.beginPath();
    ctx.moveTo(0, h * 0.78);
    ctx.quadraticCurveTo(w * 0.22, h * 0.66, w * 0.46, h * 0.78);
    ctx.quadraticCurveTo(w * 0.72, h * 0.89, w, h * 0.74);
    ctx.lineTo(w, h);
    ctx.lineTo(0, h);
    ctx.closePath();
    ctx.fill();
    ctx.fillStyle = '#4ec850';
    ctx.beginPath();
    ctx.moveTo(0, h * 0.87);
    ctx.quadraticCurveTo(w * 0.3, h * 0.78, w * 0.62, h * 0.89);
    ctx.quadraticCurveTo(w * 0.82, h * 0.94, w, h * 0.85);
    ctx.lineTo(w, h);
    ctx.lineTo(0, h);
    ctx.closePath();
    ctx.fill();
  }

  function drawFloor(entry, t) {
    const { zone, i, x, top, width, height } = entry;
    const level = zone.level || 1;
    const maxLevel = zone.maxLevel || 10;
    const pulse = pulses.get(zone.zoneId);
    let bounce = 0;
    if (pulse !== undefined && !reducedMotion()) {
      const age = clamp((performance.now() - pulse) / 620, 0, 1);
      bounce = Math.sin(age * Math.PI) * Math.min(12, height * 0.12);
      if (age >= 1) pulses.delete(zone.zoneId);
    }
    const y = top - bounce;
    const sideW = width * 0.14;
    const frontX = x;

    ctx.save();
    ctx.lineJoin = 'round';

    ctx.fillStyle = 'rgba(30, 50, 30, 0.18)';
    ctx.beginPath();
    ctx.ellipse(w * 0.5, h * 0.905, entry.width * 0.58, 12, 0, 0, TAU);
    ctx.fill();

    ctx.fillStyle = '#d9ae6b';
    ctx.strokeStyle = OUTLINE;
    ctx.lineWidth = 3;
    ctx.beginPath();
    ctx.moveTo(frontX + width, y);
    ctx.lineTo(frontX + width + sideW, y + sideW * 0.45);
    ctx.lineTo(frontX + width + sideW, y + height + sideW * 0.45);
    ctx.lineTo(frontX + width, y + height);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();

    const wall = ctx.createLinearGradient(0, y, 0, y + height);
    wall.addColorStop(0, '#fff5dd');
    wall.addColorStop(1, i % 2 === 0 ? '#f2d39a' : '#f7deb0');
    ctx.fillStyle = wall;
    rounded(ctx, frontX, y, width, height, 6);
    ctx.fill();
    ctx.stroke();

    const crenels = Math.max(3, Math.round(width / 34));
    const cw = width / (crenels * 2 - 1);
    for (let c = 0; c < crenels; c++) {
      const cx = frontX + c * cw * 2;
      ctx.fillStyle = '#fff5dd';
      rounded(ctx, cx, y - 9, cw, 11, 3);
      ctx.fill();
      ctx.stroke();
    }

    if (level >= 3) {
      ctx.fillStyle = '#ffd45c';
      ctx.fillRect(frontX + 3, y + 5, width - 6, 4);
      ctx.fillRect(frontX + 3, y + height - 8, width - 6, 4);
    }

    if (level >= 2) {
      const count = level >= 7 ? 2 : 1;
      for (let b = 0; b < count; b++) {
        const bx = frontX + width * (count === 1 ? 0.5 : (b === 0 ? 0.28 : 0.72));
        drawBanner(ctx, bx, y + 12, Math.min(26, width * 0.14), Math.max(22, Math.min(44, height * 0.45)), b === 0 ? '#f0443a' : '#8c54e8', t + b);
      }
    }

    if (i === 0) {
      const doorW = Math.min(34, width * 0.22);
      const doorH = Math.min(height * 0.5, 46);
      const dx = w * 0.5 - doorW / 2;
      const dy = y + height - doorH;
      ctx.fillStyle = '#7a4318';
      ctx.strokeStyle = OUTLINE;
      ctx.lineWidth = 3;
      ctx.beginPath();
      ctx.moveTo(dx, y + height);
      ctx.lineTo(dx, dy + doorW * 0.45);
      ctx.quadraticCurveTo(dx, dy, dx + doorW / 2, dy);
      ctx.quadraticCurveTo(dx + doorW, dy, dx + doorW, dy + doorW * 0.45);
      ctx.lineTo(dx + doorW, y + height);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = '#ffd45c';
      ctx.beginPath();
      ctx.arc(dx + doorW * 0.78, dy + doorH * 0.58, 2.6, 0, TAU);
      ctx.fill();
    } else {
      const windows = level >= 5 ? 3 : 2;
      const winW = Math.min(18, width / 11);
      const winH = Math.min(24, height * 0.34);
      for (let k = 0; k < windows; k++) {
        const wx = frontX + width * ((k + 1) / (windows + 1)) - winW / 2;
        drawWindow(ctx, wx, y + height * 0.42, winW, winH, level >= 5, t);
      }
    }

    if (level >= 4) {
      for (const side of [-1, 1]) {
        const tw = Math.max(10, width * 0.1);
        const tx = side < 0 ? frontX - tw * 0.55 : frontX + width - tw * 0.45;
        const ty = y - tw * 0.3;
        ctx.fillStyle = '#fff5dd';
        ctx.strokeStyle = OUTLINE;
        ctx.lineWidth = 2.5;
        rounded(ctx, tx, ty, tw, Math.min(height * 0.42, 34), 3);
        ctx.fill();
        ctx.stroke();
        ctx.fillStyle = level >= 8 ? '#f4a51c' : '#e5483e';
        ctx.beginPath();
        ctx.moveTo(tx - 3, ty);
        ctx.lineTo(tx + tw / 2, ty - tw * 1.05);
        ctx.lineTo(tx + tw + 3, ty);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();
      }
    }

    if (level >= 6 && i > 0) {
      const gy = y + height * 0.28;
      ctx.fillStyle = level >= 9 ? '#ff7fc4' : '#6fe6ff';
      ctx.strokeStyle = OUTLINE;
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(w * 0.5, gy - 11);
      ctx.lineTo(w * 0.5 + 8, gy);
      ctx.lineTo(w * 0.5, gy + 11);
      ctx.lineTo(w * 0.5 - 8, gy);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
    }

    const shieldCount = Math.min(zone.maxShields || 0, 10);
    if (shieldCount > 0) {
      const size = clamp(width / 19, 9, 14);
      const gap = size + 3;
      const totalW = shieldCount * gap;
      const startX = w * 0.5 - totalW / 2 + gap / 2;
      for (let s = 0; s < shieldCount; s++) {
        drawShield(ctx, startX + s * gap, y + height - 13, size, s < (zone.shields || 0));
      }
    }

    if ((zone.tribute || 0) > 0) {
      const ratio = clamp((zone.tribute || 0) / Math.max(1, zone.tributeCap || 1), 0.12, 1);
      drawCoins(ctx, frontX + width * 0.12, y + height - 10, Math.max(1, Math.ceil(ratio * 5)));
    }

    if (i === view.zones.length - 1) {
      const roofLevel = level / maxLevel;
      const poleH = 16 + roofLevel * 26;
      drawFlag(ctx, w * 0.5, y - 9, poleH, level >= 8 ? '#ffd45c' : '#f0443a', t);
      if (level >= 8) {
        const glowRing = 0.45 + 0.25 * Math.sin(t * 2.4);
        ctx.strokeStyle = `rgba(255, 224, 110, ${glowRing})`;
        ctx.lineWidth = 4;
        ctx.beginPath();
        ctx.ellipse(w * 0.5, y - 14, width * 0.32, 10, 0, 0, TAU);
        ctx.stroke();
        star(ctx, w * 0.5, y - 18, 9, 4, 5, -Math.PI / 2 + Math.sin(t * 1.8) * 0.18);
        ctx.fillStyle = '#ffd45c';
        ctx.strokeStyle = OUTLINE;
        ctx.lineWidth = 1.5;
        ctx.fill();
        ctx.stroke();
      }
    }

    if (selected === zone.zoneId) {
      const alpha = 0.5 + 0.3 * Math.sin(t * 4.2);
      ctx.strokeStyle = `rgba(255, 228, 120, ${alpha})`;
      ctx.lineWidth = 6;
      ctx.shadowColor = '#ffe98a';
      ctx.shadowBlur = 16;
      rounded(ctx, frontX - 5, y - 5, width + 10, height + 10, 9);
      ctx.stroke();
      ctx.shadowBlur = 0;
      ctx.fillStyle = 'rgba(255, 246, 200, 0.16)';
      rounded(ctx, frontX, y, width, height, 6);
      ctx.fill();
    }
    ctx.restore();
  }

  function drawParticles() {
    for (const p of particles) {
      ctx.globalAlpha = clamp(p.life / p.maxLife, 0, 1);
      if (p.kind === 'coin') {
        ctx.fillStyle = '#ffd23f';
        ctx.strokeStyle = '#9a4b00';
        ctx.lineWidth = 1.5;
        ctx.beginPath();
        ctx.arc(p.x, p.y, p.size, 0, TAU);
        ctx.fill();
        ctx.stroke();
      } else if (p.kind === 'star') {
        ctx.fillStyle = p.color;
        star(ctx, p.x, p.y, p.size, p.size * 0.45, 4, p.rot);
        ctx.fill();
      } else {
        ctx.fillStyle = p.color;
        ctx.fillRect(p.x - p.size / 2, p.y - p.size / 2, p.size, p.size);
      }
    }
    ctx.globalAlpha = 1;
  }

  function draw(t) {
    if (!ctx) return;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, w, h);
    drawBackground(t);
    const layoutResult = layout();
    tiers = layoutResult.tiers || [];
    if (view && view.zones && view.zones.length > 0) {
      for (const entry of tiers) {
        drawFloor(entry, t);
      }
      const top = tiers[tiers.length - 1];
      if (top && (top.zone.level || 0) >= 5) {
        const sparkle = 0.4 + 0.3 * Math.sin(t * 3);
        ctx.fillStyle = `rgba(255, 255, 255, ${sparkle})`;
        star(ctx, top.x + top.width + 12, top.top + 8, 5, 2, 4, t);
        ctx.fill();
      }
    } else {
      ctx.fillStyle = 'rgba(74, 42, 9, 0.65)';
      ctx.font = `700 18px ${FONT}`;
      ctx.textAlign = 'center';
      ctx.fillText('Your tower is being prepared…', w / 2, h * 0.6);
    }
    drawParticles();
  }

  function updateParticles(dt) {
    if (particles.length === 0) return;
    for (const p of particles) {
      p.life -= dt;
      p.x += p.vx * dt;
      p.y += p.vy * dt;
      p.vy += p.gravity * dt;
      p.rot += p.spin * dt;
    }
    particles = particles.filter((p) => p.life > 0);
  }

  function frame(now) {
    if (!running) return;
    const dt = Math.min(0.05, Math.max(0, (now - last) / 1000));
    last = now;
    time += dt;
    updateParticles(dt);
    draw(time);
    raf = requestAnimationFrame(frame);
  }

  function start() {
    if (running) return;
    running = true;
    resize();
    if (reducedMotion()) {
      draw(0);
      return;
    }
    last = performance.now();
    raf = requestAnimationFrame(frame);
  }

  function stop() {
    running = false;
    cancelAnimationFrame(raf);
  }

  function burstFor(zoneId, kind) {
    const entry = tiers.find((tier) => tier.zone.zoneId === zoneId) || tiers[tiers.length - 1] || tiers[0];
    if (!entry) return;
    const cx = entry.x + entry.width / 2;
    const cy = entry.top + entry.height / 2;
    const count = kind === 'collect' ? 26 : 34;
    for (let i = 0; i < count; i++) {
      const angle = Math.random() * TAU;
      const speed = 40 + Math.random() * 190;
      particles.push({
        kind: kind === 'collect' ? 'coin' : i % 3 === 0 ? 'star' : 'confetti',
        x: cx + (Math.random() - 0.5) * entry.width * 0.5,
        y: cy + (Math.random() - 0.5) * entry.height * 0.4,
        vx: Math.cos(angle) * speed,
        vy: Math.sin(angle) * speed - 90,
        gravity: 260,
        life: 0.75 + Math.random() * 0.4,
        maxLife: 1.15,
        size: 3 + Math.random() * 4,
        color: CONFETTI[i % CONFETTI.length],
        rot: Math.random() * TAU,
        spin: (Math.random() - 0.5) * 8,
      });
    }
    pulses.set(zoneId, performance.now());
  }

  if (canvas) {
    canvas.addEventListener('click', (event) => {
      if (!onSelectZone || tiers.length === 0) return;
      const rect = canvas.getBoundingClientRect();
      const x = event.clientX - rect.left;
      const y = event.clientY - rect.top;
      const hit = [...tiers].reverse().find((tier) => tier.zone && x >= tier.x - 14 && x <= tier.x + tier.width + 18 && y >= tier.top - 14 && y <= tier.top + tier.height + 6);
      if (hit) onSelectZone(hit.zone.zoneId);
    });
  }
  window.addEventListener('resize', resize);

  return {
    setView(nextView) {
      view = nextView;
      if (!running || reducedMotion()) draw(time);
    },
    select(zoneId) {
      selected = zoneId;
      if (!running || reducedMotion()) draw(time);
    },
    celebrate(zoneId, kind = 'upgrade') {
      burstFor(zoneId, kind);
      if (reducedMotion() || !running) draw(time);
    },
    start,
    stop,
    resize,
    dispose() {
      stop();
      window.removeEventListener('resize', resize);
    },
  };
}
