// The raid scene: a rival tower, a clear skill timing gauge and a short impact animation. Canvas 2D only.
// The server owns the timing seed, the zone widths and the result; this module only draws the state it is given.

const FONT = '"Arial Rounded MT Bold", "Segoe UI Rounded", system-ui, sans-serif';
const TAU = Math.PI * 2;
const OUTLINE = '#6b3c10';
const ZONE_NAMES = { Base: 'Base', Gallery: 'Gallery', Crown: 'Crown' };
const ZONE_COLORS = { Base: '#ffb45c', Gallery: '#6fd8ff', Crown: '#ff8fb8' };
const clamp = (v, min, max) => Math.max(min, Math.min(max, v));
const smoothstep = (t) => t * t * (3 - 2 * t);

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
  ctx.fillStyle = 'rgba(255, 255, 255, 0.88)';
  ctx.beginPath();
  ctx.arc(x, y, 22 * scale, 0, TAU);
  ctx.arc(x + 26 * scale, y - 9 * scale, 28 * scale, 0, TAU);
  ctx.arc(x + 56 * scale, y, 22 * scale, 0, TAU);
  ctx.rect(x, y, 56 * scale, 22 * scale);
  ctx.fill();
}

export function createRaidScene(canvas) {
  const ctx = canvas?.getContext('2d');
  if (!ctx) return null;

  const reducedMotion = () => window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches ?? false;
  let w = 1;
  let h = 1;
  let dpr = 1;
  let phase = 'lobby';
  let rival = null;
  let zoneId = null;
  let timing = null;
  let impact = null;
  let particles = [];
  let running = false;
  let raf = 0;
  let lastNow = 0;
  let clock = 0;
  let geometry = [];

  function resize() {
    if (!canvas) return;
    dpr = Math.min(2, window.devicePixelRatio || 1);
    w = Math.max(1, canvas.clientWidth || 600);
    h = Math.max(1, canvas.clientHeight || 320);
    canvas.width = Math.round(w * dpr);
    canvas.height = Math.round(h * dpr);
  }

  function towerLayout() {
    const raid = phase !== 'lobby';
    const scale = clamp(Math.min(w / 430, h / (raid ? 390 : 430)), 0.68, 1.22);
    const baseY = raid ? h * 0.56 : h * 0.86;
    const cx = w * 0.5;
    const specs = [
      ['Base', 142 * scale, 78 * scale],
      ['Gallery', 112 * scale, 68 * scale],
      ['Crown', 84 * scale, 62 * scale],
    ];
    let bottom = baseY;
    const zones = [];
    for (const [id, width, height] of specs) {
      const x = cx - width / 2;
      const top = bottom - height;
      zones.push({ zoneId: id, x, y: top, width, height, bottom });
      bottom = top;
    }
    return { cx, baseY, scale, zones };
  }

  function zoneRect(id) {
    return geometry.find((zone) => zone.zoneId === id) || geometry[0];
  }

  function zoneAnchor(id) {
    const rect = zoneRect(id);
    if (!rect) return { x: w * 0.5, y: h * 0.35 };
    return { x: rect.x + rect.width / 2, y: rect.y + rect.height / 2 };
  }

  function drawBackground(t) {
    const sky = ctx.createLinearGradient(0, 0, 0, h);
    sky.addColorStop(0, '#5ad4ff');
    sky.addColorStop(0.52, '#b8efff');
    sky.addColorStop(1, '#ffe6a8');
    ctx.fillStyle = sky;
    ctx.fillRect(0, 0, w, h);

    const sunX = w * 0.2;
    const sunY = h * 0.24;
    const glow = ctx.createRadialGradient(sunX, sunY, 2, sunX, sunY, h * 0.34);
    glow.addColorStop(0, 'rgba(255, 240, 160, 0.95)');
    glow.addColorStop(0.4, 'rgba(255, 200, 110, 0.3)');
    glow.addColorStop(1, 'rgba(255, 200, 110, 0)');
    ctx.fillStyle = glow;
    ctx.fillRect(0, 0, w, h);
    ctx.fillStyle = '#fff0a0';
    ctx.beginPath();
    ctx.arc(sunX, sunY, 24, 0, TAU);
    ctx.fill();

    const drift = reducedMotion() ? 0 : (t * 6) % (w + 240);
    const clouds = [[0.06, 0.14, 0.85], [0.42, 0.08, 0.7], [0.72, 0.2, 0.95]];
    for (const [fx, fy, sc] of clouds) {
      const x = ((fx * (w + 240) + drift) % (w + 240)) - 120;
      drawCloud(ctx, x, h * fy, sc);
    }

    ctx.fillStyle = '#79d96c';
    ctx.beginPath();
    ctx.moveTo(0, h * 0.78);
    ctx.quadraticCurveTo(w * 0.25, h * 0.64, w * 0.5, h * 0.76);
    ctx.quadraticCurveTo(w * 0.76, h * 0.88, w, h * 0.7);
    ctx.lineTo(w, h);
    ctx.lineTo(0, h);
    ctx.closePath();
    ctx.fill();
    ctx.fillStyle = '#48be4d';
    ctx.beginPath();
    ctx.moveTo(0, h * 0.9);
    ctx.quadraticCurveTo(w * 0.32, h * 0.8, w * 0.64, h * 0.9);
    ctx.quadraticCurveTo(w * 0.84, h * 0.96, w, h * 0.86);
    ctx.lineTo(w, h);
    ctx.lineTo(0, h);
    ctx.closePath();
    ctx.fill();
  }

  function drawBlock(rect, id, t, damaged) {
    const { x, y, width: bw, height: bh } = rect;
    const selected = zoneId === id;
    const sideW = bw * 0.13;
    const shake = impact && impact.elapsed < 320 && phase !== 'result' ? Math.sin(impact.elapsed * 0.12) * 5 * (1 - impact.elapsed / 320) : 0;
    ctx.save();
    ctx.translate(shake, 0);
    ctx.lineJoin = 'round';

    ctx.fillStyle = '#d2a765';
    ctx.strokeStyle = OUTLINE;
    ctx.lineWidth = 3;
    ctx.beginPath();
    ctx.moveTo(x + bw, y);
    ctx.lineTo(x + bw + sideW, y + sideW * 0.45);
    ctx.lineTo(x + bw + sideW, y + bh + sideW * 0.45);
    ctx.lineTo(x + bw, y + bh);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();

    const wall = ctx.createLinearGradient(0, y, 0, y + bh);
    wall.addColorStop(0, '#fff4d8');
    wall.addColorStop(1, '#efcf93');
    ctx.fillStyle = wall;
    rounded(ctx, x, y, bw, bh, 6);
    ctx.fill();
    ctx.stroke();

    const crenels = Math.max(3, Math.round(bw / 28));
    const cw = bw / (crenels * 2 - 1);
    for (let c = 0; c < crenels; c++) {
      ctx.fillStyle = '#fff4d8';
      rounded(ctx, x + c * cw * 2, y - 8, cw, 10, 3);
      ctx.fill();
      ctx.stroke();
    }

    if (id === 'Base') {
      const dw = bw * 0.24;
      const dh = bh * 0.52;
      const dx = x + bw / 2 - dw / 2;
      const dy = y + bh - dh;
      ctx.fillStyle = '#7a4318';
      ctx.beginPath();
      ctx.moveTo(dx, y + bh);
      ctx.lineTo(dx, dy + dw * 0.45);
      ctx.quadraticCurveTo(dx, dy, dx + dw / 2, dy);
      ctx.quadraticCurveTo(dx + dw, dy, dx + dw, dy + dw * 0.45);
      ctx.lineTo(dx + dw, y + bh);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
    } else {
      const windows = id === 'Gallery' ? 2 : 3;
      for (let k = 0; k < windows; k++) {
        const ww = Math.min(16, bw / 8);
        const wh = Math.min(22, bh * 0.36);
        const wx = x + bw * ((k + 1) / (windows + 1)) - ww / 2;
        const wy = y + bh * 0.36;
        ctx.fillStyle = selected ? '#ffe07a' : '#4c7fb8';
        ctx.strokeStyle = OUTLINE;
        ctx.lineWidth = 2;
        rounded(ctx, wx, wy, ww, wh, ww * 0.48);
        ctx.fill();
        ctx.stroke();
      }
    }

    if (id === 'Crown') {
      ctx.fillStyle = '#ffd45c';
      ctx.strokeStyle = OUTLINE;
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(x + bw * 0.28, y + 3);
      ctx.lineTo(x + bw * 0.37, y - 11);
      ctx.lineTo(x + bw * 0.5, y - 2);
      ctx.lineTo(x + bw * 0.63, y - 11);
      ctx.lineTo(x + bw * 0.72, y + 3);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
    }

    ctx.fillStyle = selected ? ZONE_COLORS[id] : 'rgba(255, 255, 255, 0.35)';
    ctx.globalAlpha = selected ? 0.28 : 0.18;
    rounded(ctx, x, y, bw, bh, 6);
    ctx.fill();
    ctx.globalAlpha = 1;

    if (selected) {
      const pulse = 0.55 + 0.3 * Math.sin(t * 5);
      ctx.strokeStyle = `rgba(255, 232, 120, ${pulse})`;
      ctx.lineWidth = 5;
      ctx.shadowColor = '#ffe98a';
      ctx.shadowBlur = 14;
      rounded(ctx, x - 4, y - 4, bw + 8, bh + 8, 8);
      ctx.stroke();
      ctx.shadowBlur = 0;
    }

    if (damaged) {
      ctx.strokeStyle = 'rgba(80, 30, 10, 0.8)';
      ctx.lineWidth = 2.5;
      for (let c = 0; c < 3; c++) {
        const cx = x + bw * (0.3 + c * 0.2);
        ctx.beginPath();
        ctx.moveTo(cx, y + bh * 0.18);
        ctx.lineTo(cx + (c % 2 === 0 ? 10 : -8), y + bh * 0.42);
        ctx.lineTo(cx + (c % 2 === 0 ? -2 : 6), y + bh * 0.62);
        ctx.stroke();
      }
    }
    ctx.restore();
  }

  function drawTower(t) {
    const layout = towerLayout();
    geometry = layout.zones;
    const base = layout.zones[0];
    if (base) {
      ctx.fillStyle = 'rgba(30, 50, 30, 0.18)';
      ctx.beginPath();
      ctx.ellipse(layout.cx, base.bottom + 6, base.width * 0.7, 12, 0, 0, TAU);
      ctx.fill();
    }

    if (rival && rival.shields > 0) {
      const top = layout.zones[2] || base;
      const domeX = layout.cx;
      const domeY = (top.y + base.bottom) / 2;
      const rx = base.width * 0.86;
      const ry = (base.bottom - top.y) * 0.72;
      const bubble = ctx.createRadialGradient(domeX, domeY - ry * 0.3, 4, domeX, domeY, rx);
      bubble.addColorStop(0, 'rgba(180, 250, 255, 0.28)');
      bubble.addColorStop(0.7, 'rgba(110, 210, 255, 0.12)');
      bubble.addColorStop(1, 'rgba(110, 210, 255, 0.28)');
      ctx.fillStyle = bubble;
      ctx.strokeStyle = 'rgba(80, 180, 240, 0.75)';
      ctx.lineWidth = 3;
      ctx.beginPath();
      ctx.ellipse(domeX, domeY, rx, ry, 0, 0, TAU);
      ctx.fill();
      ctx.stroke();
    }

    const hitDamage = impact && (phase === 'impact' || phase === 'result');
    for (const rect of layout.zones) {
      drawBlock(rect, rect.zoneId, t, Boolean(hitDamage && rect.zoneId === zoneId));
    }

    if (rival && rival.shields > 0) {
      const top = layout.zones[2] || base;
      const count = Math.min(rival.shields, 6);
      for (let i = 0; i < count; i++) {
        const sx = layout.cx + (i - (count - 1) / 2) * 24;
        const sy = top.y - 24 - Math.sin(t * 2.4 + i) * 3;
        ctx.save();
        ctx.translate(sx, sy);
        ctx.beginPath();
        ctx.moveTo(0, -8);
        ctx.lineTo(7, -5);
        ctx.lineTo(7, 1);
        ctx.quadraticCurveTo(6, 6, 0, 9);
        ctx.quadraticCurveTo(-6, 6, -7, 1);
        ctx.lineTo(-7, -5);
        ctx.closePath();
        ctx.fillStyle = '#8ff0c0';
        ctx.strokeStyle = '#0c6b49';
        ctx.lineWidth = 2;
        ctx.fill();
        ctx.stroke();
        ctx.restore();
      }
    }

    if (zoneId && (phase === 'timing' || phase === 'impact')) {
      const rect = zoneRect(zoneId);
      if (rect) {
        const ax = rect.x + rect.width / 2;
        const ay = rect.y - 12;
        const bounce = Math.sin(t * 5) * 4;
        ctx.fillStyle = '#fff6c2';
        ctx.strokeStyle = '#b96508';
        ctx.lineWidth = 3;
        ctx.beginPath();
        ctx.moveTo(ax, ay + 12 + bounce);
        ctx.lineTo(ax - 12, ay - 4 + bounce);
        ctx.lineTo(ax + 12, ay - 4 + bounce);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();
      }
    }
  }

  function gaugeGeometry() {
    const panelX = w * 0.05;
    const panelY = h * 0.63;
    const panelW = w * 0.9;
    const panelH = Math.max(92, Math.min(h * 0.3, 140));
    const pad = Math.max(18, panelW * 0.06);
    const trackX = panelX + pad;
    const trackW = panelW - pad * 2;
    const trackY = panelY + panelH * 0.46;
    const trackH = Math.max(28, panelH * 0.32);
    return { panelX, panelY, panelW, panelH, trackX, trackW, trackY, trackH };
  }

  function drawGauge(t) {
    if (!timing) return;
    const g = gaugeGeometry();
    const { barMs, targetMs, perfectPercent, greatPercent, goodPercent } = timing;
    const targetFraction = clamp(targetMs / Math.max(1, barMs), 0, 1);
    const targetX = g.trackX + targetFraction * g.trackW;

    ctx.save();
    ctx.fillStyle = 'rgba(11, 44, 74, 0.82)';
    ctx.strokeStyle = '#ffd45c';
    ctx.lineWidth = 4;
    rounded(ctx, g.panelX, g.panelY, g.panelW, g.panelH, 22);
    ctx.fill();
    ctx.stroke();

    ctx.fillStyle = '#fff6c2';
    ctx.font = `900 ${Math.max(12, Math.min(17, g.panelW * 0.034))}px ${FONT}`;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText('TAP WHEN THE COMET HITS THE GOLD RING', g.panelX + g.panelW / 2, g.panelY + g.panelH * 0.22);

    ctx.fillStyle = '#123a5c';
    rounded(ctx, g.trackX, g.trackY, g.trackW, g.trackH, g.trackH / 2);
    ctx.fill();
    ctx.strokeStyle = 'rgba(255, 255, 255, 0.3)';
    ctx.lineWidth = 2;
    ctx.stroke();

    ctx.save();
    rounded(ctx, g.trackX, g.trackY, g.trackW, g.trackH, g.trackH / 2);
    ctx.clip();
    const halfGood = ((perfectPercent + greatPercent + goodPercent) / 200) * g.trackW;
    const halfGreat = ((perfectPercent + greatPercent) / 200) * g.trackW;
    const halfPerfect = (perfectPercent / 200) * g.trackW;
    const bands = [
      [halfGood, 'rgba(91, 184, 255, 0.85)', '#5bb8ff'],
      [halfGreat, 'rgba(99, 214, 112, 0.92)', '#63d670'],
      [halfPerfect, 'rgba(255, 210, 63, 0.98)', '#ffd23f'],
    ];
    for (const [half, fill] of bands) {
      const left = Math.max(g.trackX, targetX - half);
      const right = Math.min(g.trackX + g.trackW, targetX + half);
      if (right <= left) continue;
      ctx.fillStyle = fill;
      ctx.fillRect(left, g.trackY, right - left, g.trackH);
      ctx.fillStyle = 'rgba(255, 255, 255, 0.25)';
      ctx.fillRect(left, g.trackY + 2, right - left, g.trackH * 0.3);
    }
    ctx.restore();

    const pulse = 0.5 + 0.5 * Math.sin(t * 6);
    ctx.strokeStyle = `rgba(255, 246, 200, ${0.55 + pulse * 0.45})`;
    ctx.lineWidth = 4;
    ctx.beginPath();
    ctx.arc(targetX, g.trackY + g.trackH / 2, g.trackH * 0.62 + pulse * 4, 0, TAU);
    ctx.stroke();

    ctx.setLineDash([6, 6]);
    ctx.strokeStyle = 'rgba(255, 246, 200, 0.7)';
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.moveTo(targetX, g.panelY + g.panelH * 0.31);
    ctx.lineTo(targetX, g.panelY + g.panelH - 8);
    ctx.stroke();
    ctx.setLineDash([]);

    ctx.fillStyle = '#ffe98a';
    ctx.beginPath();
    ctx.moveTo(targetX, g.panelY + g.panelH * 0.3);
    ctx.lineTo(targetX - 7, g.panelY + g.panelH * 0.3 - 11);
    ctx.lineTo(targetX + 7, g.panelY + g.panelH * 0.3 - 11);
    ctx.closePath();
    ctx.fill();

    const elapsed = timing.freezeMs !== null ? timing.freezeMs : timing.elapsed;
    const markerFraction = clamp(elapsed / Math.max(1, barMs), 0, 1);
    const markerX = g.trackX + markerFraction * g.trackW;
    const markerY = g.trackY + g.trackH / 2;

    if (!reducedMotion()) {
      for (let i = 1; i <= 5; i++) {
        const back = markerFraction - i * 0.018;
        if (back < 0) break;
        const bx = g.trackX + back * g.trackW;
        ctx.fillStyle = `rgba(255, 240, 160, ${0.3 - i * 0.045})`;
        ctx.beginPath();
        ctx.arc(bx, markerY, g.trackH * (0.34 - i * 0.035), 0, TAU);
        ctx.fill();
      }
    }

    ctx.save();
    ctx.shadowColor = '#fff3a0';
    ctx.shadowBlur = 18;
    ctx.fillStyle = '#fffbe8';
    star(ctx, markerX, markerY, g.trackH * 0.46, g.trackH * 0.19, 5, Math.PI / 2);
    ctx.fill();
    ctx.strokeStyle = '#c66a13';
    ctx.lineWidth = 2.5;
    ctx.stroke();
    ctx.restore();

    ctx.fillStyle = '#ffffff';
    ctx.beginPath();
    ctx.arc(markerX, markerY, g.trackH * 0.12, 0, TAU);
    ctx.fill();
    ctx.restore();
  }

  function spawnImpact(target, result) {
    const count = reducedMotion() ? 0 : 26;
    for (let i = 0; i < count; i++) {
      const angle = Math.random() * TAU;
      const speed = 50 + Math.random() * 220;
      particles.push({
        kind: i % 3 === 0 ? 'coin' : 'spark',
        x: target.x,
        y: target.y,
        vx: Math.cos(angle) * speed,
        vy: Math.sin(angle) * speed - 70,
        gravity: 300,
        life: 0.55 + Math.random() * 0.45,
        maxLife: 1,
        size: 3 + Math.random() * 4,
        color: i % 4 === 0 ? '#ffe36e' : i % 4 === 1 ? '#6fd8ff' : i % 4 === 2 ? '#ff9a5c' : '#ff8fb8',
      });
    }
    if (result && result.towerLoot > 0) {
      impact.floating = `+${result.towerLoot}`;
    }
  }

  function drawImpact(t) {
    if (!impact) return;
    const p = clamp(impact.elapsed / impact.duration, 0, 1);
    const target = zoneAnchor(zoneId);

    if (p < 0.4) {
      const k = smoothstep(p / 0.4);
      const fromX = w * 0.12;
      const fromY = h * 0.9;
      const x = fromX + (target.x - fromX) * k;
      const y = fromY + (target.y - fromY) * k;
      if (!reducedMotion()) {
        for (let i = 1; i <= 4; i++) {
          const backK = Math.max(0, k - i * 0.05);
          const bx = fromX + (target.x - fromX) * backK;
          const by = fromY + (target.y - fromY) * backK;
          ctx.fillStyle = `rgba(255, 220, 100, ${0.35 - i * 0.07})`;
          ctx.beginPath();
          ctx.arc(bx, by, 10 - i * 1.6, 0, TAU);
          ctx.fill();
        }
      }
      ctx.save();
      ctx.shadowColor = '#fff3a0';
      ctx.shadowBlur = 20;
      ctx.fillStyle = '#fff7c2';
      star(ctx, x, y, 14, 6, 5, t * 8);
      ctx.fill();
      ctx.strokeStyle = '#c66a13';
      ctx.lineWidth = 2;
      ctx.stroke();
      ctx.restore();
    } else {
      const burstP = clamp((p - 0.4) / 0.6, 0, 1);
      const radius = 12 + burstP * 70;
      ctx.strokeStyle = `rgba(255, 240, 150, ${1 - burstP})`;
      ctx.lineWidth = 5;
      ctx.beginPath();
      ctx.arc(target.x, target.y, radius, 0, TAU);
      ctx.stroke();
      ctx.fillStyle = `rgba(255, 255, 255, ${(1 - burstP) * 0.35})`;
      ctx.beginPath();
      ctx.arc(target.x, target.y, radius * 0.6, 0, TAU);
      ctx.fill();
      if (impact.floating) {
        ctx.fillStyle = '#fff3a0';
        ctx.strokeStyle = '#6b3c10';
        ctx.lineWidth = 5;
        ctx.font = `900 ${Math.max(18, w * 0.045)}px ${FONT}`;
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        const fy = target.y - 38 - burstP * 34;
        ctx.strokeText(impact.floating, target.x, fy);
        ctx.fillText(impact.floating, target.x, fy);
      }
    }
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
      } else {
        ctx.fillStyle = p.color;
        ctx.fillRect(p.x - p.size / 2, p.y - p.size / 2, p.size, p.size);
      }
    }
    ctx.globalAlpha = 1;
  }

  function updateParticles(dt) {
    if (particles.length === 0) return;
    for (const p of particles) {
      p.life -= dt;
      p.x += p.vx * dt;
      p.y += p.vy * dt;
      p.vy += p.gravity * dt;
    }
    particles = particles.filter((p) => p.life > 0);
  }

  function draw(now, t) {
    if (!ctx) return;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, w, h);
    drawBackground(t);
    drawTower(t);
    if (timing && (phase === 'timing' || phase === 'impact')) {
      drawGauge(t);
    }
    if (impact) {
      impact.elapsed = Math.max(0, now - impact.startedAt);
    }
    drawImpact(t);
    drawParticles();
  }

  function frame(now) {
    if (!running) return;
    const dt = Math.min(0.05, Math.max(0, (now - lastNow) / 1000));
    lastNow = now;
    clock += dt;
    if (timing && timing.freezeMs === null) {
      timing.elapsed = Math.max(0, now - timing.startedAt);
    }
    updateParticles(dt);
    draw(now, clock);
    if (impact && impact.elapsed >= impact.duration) {
      const done = impact.resolve;
      impact.resolve = null;
      if (done) {
        if (phase === 'impact') phase = 'result';
        done();
      }
    }
    raf = requestAnimationFrame(frame);
  }

  function start() {
    if (running) return;
    resize();
    running = true;
    lastNow = performance.now();
    raf = requestAnimationFrame(frame);
  }

  function stop() {
    running = false;
    cancelAnimationFrame(raf);
  }

  window.addEventListener('resize', resize);

  return {
    start,
    stop,
    resize,
    setLobby() {
      phase = 'lobby';
      zoneId = null;
      timing = null;
      impact = null;
      particles = [];
    },
    setRival(nextRival) {
      rival = nextRival;
      phase = 'lobby';
      zoneId = null;
      timing = null;
      impact = null;
      particles = [];
    },
    setZone(id) {
      zoneId = ZONE_NAMES[id] ? id : null;
    },
    startTiming(config) {
      phase = 'timing';
      timing = {
        barMs: Math.max(1, config.barMs),
        targetMs: config.targetMs ?? 0,
        perfectPercent: config.perfectPercent ?? 8,
        greatPercent: config.greatPercent ?? 17,
        goodPercent: config.goodPercent ?? 25,
        startedAt: config.startedAt ?? performance.now(),
        elapsed: 0,
        freezeMs: null,
      };
      impact = null;
      particles = [];
    },
    freezeTiming(ms) {
      if (!timing) return;
      timing.freezeMs = Math.max(0, ms);
      timing.elapsed = timing.freezeMs;
    },
    playImpact(result) {
      const target = zoneAnchor(zoneId);
      phase = 'impact';
      impact = {
        startedAt: performance.now(),
        duration: reducedMotion() ? 140 : 900,
        elapsed: 0,
        resolve: null,
        floating: null,
      };
      spawnImpact(target, result);
      if (timing) timing.freezeMs = timing.elapsed;
      return new Promise((resolve) => {
        impact.resolve = resolve;
      });
    },
    getTowerGeometry: () => geometry,
    dispose() {
      stop();
      window.removeEventListener('resize', resize);
    },
  };
}
