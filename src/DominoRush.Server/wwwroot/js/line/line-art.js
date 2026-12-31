// Domino Rush 2.0 - shared stone art.
//
// One source for the toy-bright stone look: the palette, the ability emblems and the edge pips.
// The Canvas 2D fallback paints these directly, and the WebGL2 scene bakes the same functions into
// a face atlas texture, so a stone looks identical in both renderers. No image, font or network
// asset is involved.

export const STONES = {
  Gold: { light: '#ffe873', mid: '#ffc22e', dark: '#a95a00', glow: '#ffe98a', accent: '#ff9f1c', emblem: 'coin' },
  Gem: { light: '#9df4ff', mid: '#37c6f4', dark: '#0b5f9e', glow: '#9df4ff', accent: '#6ae6ff', emblem: 'gem' },
  Mystery: { light: '#e3c2ff', mid: '#9b5cf0', dark: '#5a259f', glow: '#d9a7ff', accent: '#c99bff', emblem: 'mystery' },
  Wild: { light: '#ffc2e0', mid: '#f056a1', dark: '#a01d61', glow: '#ff9ecf', accent: '#ff7fc0', emblem: 'wild' },
  Fire: { light: '#ffc07a', mid: '#f35a2b', dark: '#a92412', glow: '#ffb15c', accent: '#ff7b3a', emblem: 'fire' },
  Chain: { light: '#fff0a1', mid: '#e0a322', dark: '#8b5a06', glow: '#ffe27a', accent: '#ffd45c', emblem: 'chain' },
  Attack: { light: '#ff9a92', mid: '#e2333f', dark: '#8d1220', glow: '#ff7b74', accent: '#ff5a5f', emblem: 'attack' },
  Shield: { light: '#b6ffe0', mid: '#2cc98c', dark: '#0c6b49', glow: '#8ef0bd', accent: '#5cf0b0', emblem: 'shield' },
  Key: { light: '#fff3b0', mid: '#e9c13a', dark: '#8f6a08', glow: '#ffe9a3', accent: '#ffd84d', emblem: 'key' },
  Unrevealed: { light: '#fff8e7', mid: '#ffd45c', dark: '#b96508', glow: '#ffe9b8', accent: '#ffe08a', emblem: 'back' },
};

/** Face atlas order; index 0 is the sealed back so the common case is cheap to find. */
export const FACE_TYPES = ['Unrevealed', 'Gold', 'Gem', 'Mystery', 'Wild', 'Fire', 'Chain', 'Attack', 'Shield', 'Key'];

export const DISPLAY_FONT = '"Arial Rounded MT Bold", "Segoe UI Rounded", system-ui, sans-serif';
const TAU = Math.PI * 2;

export function roundedPath(ctx, x, y, w, h, radius) {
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

export function starPath(ctx, cx, cy, outer, inner, points = 5) {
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

/** Draws the ability emblem for one stone at (cx, cy) with radius r. */
export function drawEmblem(ctx, typeId, cx, cy, r) {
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

/**
 * Draws the two edge studs on a tile face. Coordinates are the face-local space used by the
 * Canvas 2D fallback: the origin is the bottom centre and the face extends up to y = -h.
 */
export function drawEdgeStuds(ctx, w, h, left, right) {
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

function faceStuds(ctx, w, h, left, right, meta) {
  const radius = w * 0.032;
  const yFor = (offset) => h * 0.5 + offset * h;
  const spots = (count) => (count <= 0 ? [] : count === 1 ? [0] : [-0.17, 0.17]);
  for (const side of [-1, 1]) {
    const pips = side === -1 ? left : right;
    const x = w * 0.5 + side * (w * 0.5 - w * 0.075);
    for (const offset of spots(pips)) {
      const y = yFor(offset);
      ctx.fillStyle = 'rgba(76, 42, 8, 0.35)';
      ctx.beginPath();
      ctx.arc(x + w * 0.008, y + w * 0.012, radius * 1.05, 0, TAU);
      ctx.fill();
      const jewel = ctx.createRadialGradient(x - radius * 0.3, y - radius * 0.35, 0, x, y, radius);
      jewel.addColorStop(0, '#ffffff');
      jewel.addColorStop(0.55, '#fff6d8');
      jewel.addColorStop(1, meta.accent);
      ctx.fillStyle = jewel;
      ctx.strokeStyle = 'rgba(84, 46, 8, 0.85)';
      ctx.lineWidth = Math.max(1, w * 0.006);
      ctx.beginPath();
      ctx.arc(x, y, radius, 0, TAU);
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = 'rgba(255, 255, 255, 0.85)';
      ctx.beginPath();
      ctx.arc(x - radius * 0.32, y - radius * 0.36, radius * 0.26, 0, TAU);
      ctx.fill();
    }
  }
}

/**
 * Paints a complete stone face into a rectangle starting at (0, 0), for the WebGL2 face atlas.
 * The art is deliberately crisp at 384x640 so mipmaps keep the medallion readable in the distance.
 */
export function drawStoneFace(ctx, typeId, w, h, left = 0, right = 0) {
  const meta = STONES[typeId] ?? STONES.Unrevealed;
  const margin = Math.min(w, h) * 0.045;
  const radius = Math.min(w, h) * 0.13;
  ctx.save();
  ctx.clearRect(0, 0, w, h);

  const body = ctx.createLinearGradient(0, margin, 0, h - margin);
  body.addColorStop(0, meta.light);
  body.addColorStop(0.46, meta.mid);
  body.addColorStop(1, meta.dark);
  roundedPath(ctx, margin, margin, w - margin * 2, h - margin * 2, radius);
  ctx.fillStyle = body;
  ctx.fill();
  ctx.strokeStyle = 'rgba(64, 33, 5, 0.9)';
  ctx.lineWidth = Math.max(2, w * 0.014);
  ctx.stroke();

  const inset = margin + Math.min(w, h) * 0.045;
  const frame = ctx.createLinearGradient(0, inset, 0, h - inset);
  frame.addColorStop(0, 'rgba(255, 253, 235, 0.9)');
  frame.addColorStop(1, 'rgba(255, 233, 165, 0.55)');
  roundedPath(ctx, inset, inset, w - inset * 2, h - inset * 2, radius * 0.82);
  ctx.strokeStyle = frame;
  ctx.lineWidth = Math.max(1.5, w * 0.012);
  ctx.stroke();
  roundedPath(ctx, inset + w * 0.018, inset + w * 0.018, w - inset * 2 - w * 0.036, h - inset * 2 - w * 0.036, radius * 0.74);
  ctx.strokeStyle = 'rgba(88, 47, 8, 0.28)';
  ctx.lineWidth = Math.max(1, w * 0.005);
  ctx.stroke();

  // Warm bounce light at the top and a deeper shaded foot make the face feel convex.
  const topGlow = ctx.createRadialGradient(w * 0.3, h * 0.12, 0, w * 0.3, h * 0.12, w * 0.75);
  topGlow.addColorStop(0, 'rgba(255, 255, 245, 0.35)');
  topGlow.addColorStop(0.6, 'rgba(255, 255, 255, 0.05)');
  topGlow.addColorStop(1, 'rgba(255, 255, 255, 0)');
  roundedPath(ctx, margin, margin, w - margin * 2, h - margin * 2, radius);
  ctx.fillStyle = topGlow;
  ctx.fill();

  const foot = ctx.createLinearGradient(0, h * 0.72, 0, h - margin);
  foot.addColorStop(0, 'rgba(90, 45, 4, 0)');
  foot.addColorStop(1, 'rgba(90, 45, 4, 0.24)');
  roundedPath(ctx, margin, margin, w - margin * 2, h - margin * 2, radius);
  ctx.fillStyle = foot;
  ctx.fill();

  // Medallion: a cream disc with a gold double ring and the ability emblem.
  const cx = w * 0.5;
  const cy = h * 0.42;
  const medallion = w * 0.255;
  const halo = ctx.createRadialGradient(cx, cy, medallion * 0.6, cx, cy, medallion * 2.1);
  halo.addColorStop(0, `${meta.glow}66`);
  halo.addColorStop(0.55, `${meta.glow}22`);
  halo.addColorStop(1, `${meta.glow}00`);
  ctx.fillStyle = halo;
  ctx.beginPath();
  ctx.arc(cx, cy, medallion * 2.1, 0, TAU);
  ctx.fill();

  const disc = ctx.createRadialGradient(cx - medallion * 0.35, cy - medallion * 0.4, 0, cx, cy, medallion * 1.15);
  disc.addColorStop(0, '#ffffff');
  disc.addColorStop(0.5, '#fff8e2');
  disc.addColorStop(1, '#f1d79a');
  ctx.fillStyle = disc;
  ctx.strokeStyle = 'rgba(92, 52, 9, 0.85)';
  ctx.lineWidth = Math.max(2, w * 0.012);
  ctx.beginPath();
  ctx.arc(cx, cy, medallion, 0, TAU);
  ctx.fill();
  ctx.stroke();
  ctx.strokeStyle = 'rgba(255, 255, 255, 0.7)';
  ctx.lineWidth = Math.max(1, w * 0.006);
  ctx.beginPath();
  ctx.arc(cx, cy, medallion * 0.9, 0, TAU);
  ctx.stroke();
  drawEmblem(ctx, typeId, cx, cy, medallion * 0.76);

  faceStuds(ctx, w, h, left, right, meta);

  // Diagonal varnish sweep and a few baked sparkles.
  ctx.save();
  roundedPath(ctx, margin, margin, w - margin * 2, h - margin * 2, radius);
  ctx.clip();
  const sweep = ctx.createLinearGradient(w * 0.1, h * 0.05, w * 0.55, h * 0.5);
  sweep.addColorStop(0, 'rgba(255, 255, 255, 0.24)');
  sweep.addColorStop(0.5, 'rgba(255, 255, 255, 0.07)');
  sweep.addColorStop(1, 'rgba(255, 255, 255, 0)');
  ctx.fillStyle = sweep;
  ctx.beginPath();
  ctx.moveTo(w * 0.06, h * 0.02);
  ctx.lineTo(w * 0.44, h * 0.02);
  ctx.lineTo(w * 0.2, h * 0.92);
  ctx.lineTo(w * 0.02, h * 0.92);
  ctx.closePath();
  ctx.fill();
  ctx.fillStyle = 'rgba(255, 255, 255, 0.7)';
  starPath(ctx, w * 0.17, h * 0.16, w * 0.035, w * 0.012, 4);
  ctx.fill();
  starPath(ctx, w * 0.83, h * 0.23, w * 0.022, w * 0.008, 4);
  ctx.fill();
  starPath(ctx, w * 0.72, h * 0.85, w * 0.028, w * 0.01, 4);
  ctx.fill();
  ctx.restore();

  if (meta.emblem === 'back') {
    // The sealed stone gets a sprinkle of candy dots so the queue still reads as colourful.
    const dots = ['#ff8fb8', '#7ee36b', '#6fd8ff', '#c79bff', '#ff9a5c'];
    for (let i = 0; i < 7; i++) {
      const angle = (i / 7) * TAU + 0.4;
      const x = cx + Math.cos(angle) * medallion * 1.55;
      const y = cy + Math.sin(angle) * medallion * 1.55;
      ctx.fillStyle = dots[i % dots.length];
      ctx.globalAlpha = 0.9;
      ctx.beginPath();
      ctx.arc(x, y, w * (i % 3 === 0 ? 0.016 : 0.011), 0, TAU);
      ctx.fill();
    }
    ctx.globalAlpha = 1;
  }

  ctx.restore();
}
