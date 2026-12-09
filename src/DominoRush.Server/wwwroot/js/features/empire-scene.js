// Procedural 2.5D cartoon drawing of the Domino Empire (continuation spec 8.2, 9). Canvas 2D only: no assets, no network,
// no storage, no unseeded randomness. A building grows with its level through the visual layers the server reports
// (base -> towers -> statues -> effects); the world's theme and palette variant colour the scene. `t` (seconds) only
// animates glows and sparkles and never changes what is drawn for a level.

const THEMES = {
  meadow: { skyTop: '#2f9bff', skyLow: '#c9efff', hill: '#7fd14a', ground: '#5cc626', groundDark: '#349111', wall: '#fff1d6', wallSide: '#e7c99a', roof: '#ef3b3b', roofSide: '#a81414', trim: '#ffcc33', water: '#56b7ff', leaf: '#3fa320' },
  'golden-temple': { skyTop: '#ffb347', skyLow: '#fff3a8', hill: '#e9c46a', ground: '#d4a64a', groundDark: '#9c6b1f', wall: '#fff3c4', wallSide: '#e9c77a', roof: '#f39a00', roofSide: '#a65f00', trim: '#ffffff', water: '#2ec4b6', leaf: '#6fae3c' },
  'frozen-kingdom': { skyTop: '#5aa9e6', skyLow: '#e6f7ff', hill: '#d7eefc', ground: '#bfe3f7', groundDark: '#7fb6d6', wall: '#f4fbff', wallSide: '#c3dceb', roof: '#2f9bff', roofSide: '#1663d6', trim: '#9be2ff', water: '#9be2ff', leaf: '#5f9ea0' },
  'space-invasion': { skyTop: '#0c1446', skyLow: '#5b1db8', hill: '#3a2a6b', ground: '#4b3d8f', groundDark: '#2c0b66', wall: '#d9d4ff', wallSide: '#9c92e0', roof: '#2ee6ff', roofSide: '#0a9fc4', trim: '#ff4fa3', water: '#2ee6ff', leaf: '#8a3cf0' },
  'dragon-awakening': { skyTop: '#6e1a00', skyLow: '#ff9f5a', hill: '#8f3b1b', ground: '#a4532a', groundDark: '#5a2410', wall: '#ffe2c2', wallSide: '#d9a37a', roof: '#d93a0d', roofSide: '#6e1a00', trim: '#ffc04d', water: '#ff6b1f', leaf: '#5d7a2a' },
};

const VARIANTS = {
  day: { tint: null, stars: false, lights: false, bunting: false },
  dusk: { tint: 'rgba(255, 120, 60, 0.22)', stars: false, lights: true, bunting: false },
  night: { tint: 'rgba(12, 36, 99, 0.45)', stars: true, lights: true, bunting: false },
  festival: { tint: 'rgba(255, 79, 163, 0.08)', stars: false, lights: false, bunting: true },
};

const OUTLINE = 'rgba(40, 22, 8, 0.85)';

/** A stable pseudo-random value in [0, 1) for integer inputs: decoration positions only, identical on every draw. */
function hash01(a, b = 0) {
  let x = (Math.imul(a | 0, 374761393) + Math.imul(b | 0, 668265263)) | 0;
  x = Math.imul(x ^ (x >>> 13), 1274126177);
  return ((x ^ (x >>> 16)) >>> 0) / 4294967296;
}

export function themeColors(themeId) {
  return THEMES[themeId] || THEMES.meadow;
}

function shade(hex, amount) {
  const n = parseInt(hex.slice(1), 16);
  const f = (c) => Math.max(0, Math.min(255, Math.round(c + amount * 255)));
  return `rgb(${f(n >> 16)}, ${f((n >> 8) & 255)}, ${f(n & 255)})`;
}

/** Front face, right side face and top of a box standing on (x, y); depth `d` goes up and right. */
function box(ctx, x, y, w, h, d, front, side, top) {
  ctx.lineJoin = 'round';
  ctx.lineWidth = 2;
  ctx.strokeStyle = OUTLINE;
  ctx.fillStyle = side;
  ctx.beginPath();
  ctx.moveTo(x + w, y);
  ctx.lineTo(x + w + d, y - d * 0.6);
  ctx.lineTo(x + w + d, y - h - d * 0.6);
  ctx.lineTo(x + w, y - h);
  ctx.closePath();
  ctx.fill();
  ctx.stroke();
  ctx.fillStyle = top;
  ctx.beginPath();
  ctx.moveTo(x, y - h);
  ctx.lineTo(x + w, y - h);
  ctx.lineTo(x + w + d, y - h - d * 0.6);
  ctx.lineTo(x + d, y - h - d * 0.6);
  ctx.closePath();
  ctx.fill();
  ctx.stroke();
  ctx.fillStyle = front;
  ctx.fillRect(x, y - h, w, h);
  ctx.strokeRect(x, y - h, w, h);
}

function cone(ctx, cx, baseY, r, h, color, dark) {
  ctx.fillStyle = color;
  ctx.strokeStyle = OUTLINE;
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.moveTo(cx - r, baseY);
  ctx.lineTo(cx, baseY - h);
  ctx.lineTo(cx + r, baseY);
  ctx.closePath();
  ctx.fill();
  ctx.stroke();
  ctx.fillStyle = dark;
  ctx.beginPath();
  ctx.moveTo(cx, baseY - h);
  ctx.lineTo(cx + r, baseY);
  ctx.lineTo(cx + r * 0.35, baseY);
  ctx.closePath();
  ctx.fill();
}

function dome(ctx, cx, baseY, r, color, dark) {
  ctx.fillStyle = color;
  ctx.strokeStyle = OUTLINE;
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.arc(cx, baseY, r, Math.PI, 0);
  ctx.closePath();
  ctx.fill();
  ctx.stroke();
  ctx.fillStyle = dark;
  ctx.beginPath();
  ctx.arc(cx, baseY, r, -Math.PI / 2, 0);
  ctx.lineTo(cx, baseY);
  ctx.closePath();
  ctx.globalAlpha = 0.35;
  ctx.fill();
  ctx.globalAlpha = 1;
}

function tower(ctx, cx, y, w, h, c) {
  box(ctx, cx - w / 2, y, w, h, w * 0.35, c.wall, c.wallSide, shade(c.wall.startsWith('#') ? c.wall : '#ffffff', -0.05));
  cone(ctx, cx + w * 0.17, y - h - w * 0.2, w * 0.7, w * 1.3, c.roof, c.roofSide);
}

function statue(ctx, cx, y, s, c) {
  ctx.strokeStyle = OUTLINE;
  ctx.lineWidth = 2;
  ctx.fillStyle = c.wallSide;
  ctx.fillRect(cx - s * 0.5, y - s * 0.5, s, s * 0.5);
  ctx.strokeRect(cx - s * 0.5, y - s * 0.5, s, s * 0.5);
  ctx.fillStyle = c.trim;
  ctx.beginPath();
  ctx.ellipse(cx, y - s * 1.05, s * 0.28, s * 0.55, 0, 0, Math.PI * 2);
  ctx.fill();
  ctx.stroke();
  ctx.beginPath();
  ctx.arc(cx, y - s * 1.75, s * 0.22, 0, Math.PI * 2);
  ctx.fill();
  ctx.stroke();
}

function tree(ctx, cx, y, s, c) {
  ctx.fillStyle = '#74411a';
  ctx.fillRect(cx - s * 0.08, y - s * 0.5, s * 0.16, s * 0.5);
  ctx.fillStyle = c.leaf;
  ctx.strokeStyle = OUTLINE;
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.arc(cx, y - s * 0.8, s * 0.42, 0, Math.PI * 2);
  ctx.fill();
  ctx.stroke();
  ctx.fillStyle = 'rgba(255, 255, 255, 0.25)';
  ctx.beginPath();
  ctx.arc(cx - s * 0.14, y - s * 0.95, s * 0.13, 0, Math.PI * 2);
  ctx.fill();
}

function flag(ctx, x, y, h, color, t) {
  ctx.strokeStyle = OUTLINE;
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.moveTo(x, y);
  ctx.lineTo(x, y - h);
  ctx.stroke();
  const wave = Math.sin(t * 3 + x) * h * 0.05;
  ctx.fillStyle = color;
  ctx.beginPath();
  ctx.moveTo(x, y - h);
  ctx.quadraticCurveTo(x + h * 0.25, y - h + wave, x + h * 0.45, y - h * 0.88);
  ctx.lineTo(x, y - h * 0.72);
  ctx.closePath();
  ctx.fill();
  ctx.stroke();
}

function glow(ctx, cx, cy, r, color, strength) {
  const g = ctx.createRadialGradient(cx, cy, 0, cx, cy, r);
  g.addColorStop(0, color);
  g.addColorStop(1, 'rgba(255, 255, 255, 0)');
  ctx.globalAlpha = strength;
  ctx.fillStyle = g;
  ctx.beginPath();
  ctx.arc(cx, cy, r, 0, Math.PI * 2);
  ctx.fill();
  ctx.globalAlpha = 1;
}

function sparkle(ctx, x, y, s, color) {
  ctx.fillStyle = color;
  ctx.beginPath();
  ctx.moveTo(x, y - s);
  ctx.lineTo(x + s * 0.25, y - s * 0.25);
  ctx.lineTo(x + s, y);
  ctx.lineTo(x + s * 0.25, y + s * 0.25);
  ctx.lineTo(x, y + s);
  ctx.lineTo(x - s * 0.25, y + s * 0.25);
  ctx.lineTo(x - s, y);
  ctx.lineTo(x - s * 0.25, y - s * 0.25);
  ctx.closePath();
  ctx.fill();
}

/** Decorations of a building variant: prepared looks recombined by the generator. */
function decorate(ctx, variant, x, y, w, h, c, t, lights) {
  if (variant === 'crystal') {
    for (let i = 0; i < 3; i++) {
      const cx = x + w * (0.2 + i * 0.3);
      ctx.fillStyle = 'rgba(155, 226, 255, 0.9)';
      ctx.strokeStyle = OUTLINE;
      ctx.lineWidth = 1.5;
      ctx.beginPath();
      ctx.moveTo(cx, y - h - w * 0.22);
      ctx.lineTo(cx + w * 0.06, y - h);
      ctx.lineTo(cx - w * 0.06, y - h);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
    }
  } else if (variant === 'banner') {
    ctx.fillStyle = c.roof;
    ctx.strokeStyle = OUTLINE;
    ctx.lineWidth = 1.5;
    for (const fx of [0.18, 0.62]) {
      ctx.fillRect(x + w * fx, y - h * 0.85, w * 0.18, h * 0.45);
      ctx.strokeRect(x + w * fx, y - h * 0.85, w * 0.18, h * 0.45);
    }
  } else if (variant === 'lantern' || lights) {
    for (let i = 0; i < 3; i++) {
      const lx = x + w * (0.22 + i * 0.28);
      glow(ctx, lx, y - h * 0.45, w * 0.14, 'rgba(255, 220, 120, 1)', 0.55 + 0.25 * Math.sin(t * 2 + i));
      ctx.fillStyle = '#ffcc33';
      ctx.fillRect(lx - 3, y - h * 0.5, 6, 8);
    }
  } else if (variant === 'mossy') {
    ctx.fillStyle = 'rgba(92, 198, 38, 0.85)';
    for (let i = 0; i < 6; i++) {
      ctx.beginPath();
      ctx.arc(x + w * hash01(i, 7), y - h * (0.05 + 0.25 * hash01(i, 3)), w * 0.07, 0, Math.PI * 2);
      ctx.fill();
    }
  } else if (variant === 'royal') {
    ctx.fillStyle = '#ffcc33';
    ctx.fillRect(x, y - h, w, Math.max(3, h * 0.08));
    ctx.strokeStyle = OUTLINE;
    ctx.lineWidth = 1.5;
    ctx.strokeRect(x, y - h, w, Math.max(3, h * 0.08));
  }
}

function windows(ctx, x, y, w, h, lit) {
  ctx.fillStyle = lit ? '#ffe17a' : 'rgba(22, 63, 158, 0.75)';
  ctx.strokeStyle = OUTLINE;
  ctx.lineWidth = 1.5;
  const cols = Math.max(1, Math.floor(w / 22));
  for (let i = 0; i < cols; i++) {
    const wx = x + (w / cols) * (i + 0.5) - 4;
    ctx.beginPath();
    ctx.roundRect(wx, y - h * 0.7, 8, 11, [4, 4, 0, 0]);
    ctx.fill();
    ctx.stroke();
  }
}

// Each family draws its own silhouette; `has(layer)` says which layers the building's level has reached.
const FAMILIES = {
  Palace(ctx, x, y, s, c, has, t, v) {
    const w = s * 1.5;
    const h = s * 0.75;
    if (has('towers')) {
      tower(ctx, x - s * 0.05, y, s * 0.3, s * 1.1, c);
      tower(ctx, x + w + s * 0.05, y, s * 0.3, s * 1.1, c);
    }
    box(ctx, x, y, w, h, s * 0.35, c.wall, c.wallSide, c.wall);
    windows(ctx, x, y, w, h, v.lights);
    dome(ctx, x + w / 2 + s * 0.17, y - h - s * 0.2, s * 0.4, c.roof, c.roofSide);
    decorate(ctx, v.variant, x, y, w, h, c, t, false);
    ctx.fillStyle = c.roofSide;
    ctx.beginPath();
    ctx.roundRect(x + w / 2 - s * 0.12, y - s * 0.38, s * 0.24, s * 0.38, [s * 0.12, s * 0.12, 0, 0]);
    ctx.fill();
    if (has('statues')) {
      statue(ctx, x - s * 0.35, y + s * 0.12, s * 0.22, c);
      statue(ctx, x + w + s * 0.35, y + s * 0.12, s * 0.22, c);
    }
    if (has('effects')) {
      flag(ctx, x + w / 2 + s * 0.17, y - h - s * 0.6, s * 0.5, c.trim, t);
    }
  },
  Gardens(ctx, x, y, s, c, has, t, v) {
    const w = s * 1.4;
    box(ctx, x, y, w, s * 0.18, s * 0.45, c.leaf, shade('#3fa320', -0.1), shade('#5cc626', 0.08));
    for (let i = 0; i < 3; i++) {
      tree(ctx, x + w * (0.2 + i * 0.3) + s * 0.15, y - s * 0.18 - s * 0.05, s * 0.5, c);
    }
    decorate(ctx, v.variant, x, y, w, s * 0.18, c, t, false);
    if (has('towers')) {
      box(ctx, x + w * 0.6, y - s * 0.1, s * 0.32, s * 0.45, s * 0.15, c.wall, c.wallSide, c.wall);
      dome(ctx, x + w * 0.6 + s * 0.23, y - s * 0.55 - s * 0.05, s * 0.22, c.roof, c.roofSide);
    }
    if (has('statues')) {
      ctx.fillStyle = c.water;
      ctx.strokeStyle = OUTLINE;
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.ellipse(x + w * 0.25, y + s * 0.05, s * 0.28, s * 0.1, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
      statue(ctx, x + w * 0.25, y + s * 0.02, s * 0.16, c);
    }
    if (has('effects')) {
      for (let i = 0; i < 4; i++) {
        sparkle(ctx, x + w * hash01(i, 11), y - s * (0.6 + 0.5 * hash01(i, 5)) + Math.sin(t * 2 + i) * 4, s * 0.06, '#ffffff');
      }
    }
  },
  Bridges(ctx, x, y, s, c, has, t, v) {
    const w = s * 1.6;
    ctx.fillStyle = c.water;
    ctx.beginPath();
    ctx.ellipse(x + w / 2, y + s * 0.05, w * 0.55, s * 0.14, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.fillStyle = c.wallSide;
    ctx.strokeStyle = OUTLINE;
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.moveTo(x, y);
    ctx.quadraticCurveTo(x + w / 2, y - s * 0.75, x + w, y);
    ctx.lineTo(x + w, y - s * 0.12);
    ctx.quadraticCurveTo(x + w / 2, y - s * 0.9, x, y - s * 0.12);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
    decorate(ctx, v.variant, x + w * 0.25, y - s * 0.3, w * 0.5, s * 0.3, c, t, false);
    if (has('towers')) {
      tower(ctx, x, y, s * 0.26, s * 0.75, c);
      tower(ctx, x + w, y, s * 0.26, s * 0.75, c);
    }
    if (has('statues')) {
      for (const fx of [0.3, 0.7]) {
        ctx.fillStyle = OUTLINE;
        ctx.fillRect(x + w * fx - 1.5, y - s * 1.0, 3, s * 0.35);
        glow(ctx, x + w * fx, y - s * 1.02, s * 0.14, 'rgba(255, 230, 140, 1)', 0.8);
      }
    }
    if (has('effects')) {
      glow(ctx, x + w / 2, y - s * 0.6, s * 0.7, 'rgba(155, 226, 255, 1)', 0.25 + 0.1 * Math.sin(t * 2));
    }
  },
  LightningTower(ctx, x, y, s, c, has, t, v) {
    const w = s * 0.5;
    const h = s * 1.5;
    box(ctx, x, y, w, h, s * 0.2, c.wall, c.wallSide, c.wall);
    windows(ctx, x, y - h * 0.3, w, h * 0.5, v.lights);
    decorate(ctx, v.variant, x, y, w, h, c, t, false);
    ctx.fillStyle = '#2ee6ff';
    ctx.strokeStyle = OUTLINE;
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.arc(x + w / 2 + s * 0.1, y - h - s * 0.2, s * 0.16, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    if (has('towers')) {
      for (let i = 0; i < 2; i++) {
        ctx.strokeStyle = c.trim;
        ctx.lineWidth = 3;
        ctx.beginPath();
        ctx.ellipse(x + w / 2 + s * 0.1, y - h * (0.45 + i * 0.3), w * 0.75, s * 0.08, 0, 0, Math.PI * 2);
        ctx.stroke();
      }
    }
    if (has('statues')) {
      for (const fx of [-0.35, 1.35]) {
        ctx.fillStyle = OUTLINE;
        ctx.fillRect(x + w * fx - 1.5, y - s * 0.7, 3, s * 0.7);
        sparkle(ctx, x + w * fx, y - s * 0.72, s * 0.08, '#2ee6ff');
      }
    }
    if (has('effects')) {
      const flicker = 0.55 + 0.45 * Math.abs(Math.sin(t * 5));
      glow(ctx, x + w / 2 + s * 0.1, y - h - s * 0.2, s * 0.6, 'rgba(46, 230, 255, 1)', 0.5 * flicker);
      ctx.strokeStyle = `rgba(255, 243, 168, ${flicker})`;
      ctx.lineWidth = 3;
      ctx.beginPath();
      const bx = x + w / 2 + s * 0.1;
      const by = y - h - s * 0.35;
      ctx.moveTo(bx, by);
      ctx.lineTo(bx + s * 0.15, by - s * 0.2);
      ctx.lineTo(bx + s * 0.05, by - s * 0.22);
      ctx.lineTo(bx + s * 0.2, by - s * 0.45);
      ctx.stroke();
    }
  },
  LegacyTemple(ctx, x, y, s, c, has, t, v) {
    const w = s * 1.3;
    const h = s * 0.7;
    box(ctx, x - s * 0.05, y, w + s * 0.1, s * 0.12, s * 0.3, c.wallSide, shade('#9c6b1f', 0), c.wall);
    ctx.fillStyle = c.wall;
    ctx.strokeStyle = OUTLINE;
    ctx.lineWidth = 2;
    for (let i = 0; i < 4; i++) {
      const cx = x + w * (0.1 + i * 0.27);
      ctx.fillRect(cx, y - s * 0.12 - h, s * 0.12, h);
      ctx.strokeRect(cx, y - s * 0.12 - h, s * 0.12, h);
    }
    ctx.fillStyle = c.roof;
    ctx.beginPath();
    ctx.moveTo(x - s * 0.1, y - s * 0.12 - h);
    ctx.lineTo(x + w / 2, y - s * 0.12 - h - s * 0.4);
    ctx.lineTo(x + w + s * 0.1, y - s * 0.12 - h);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
    decorate(ctx, v.variant, x, y - s * 0.12, w, h, c, t, false);
    if (has('towers')) {
      for (const fx of [-0.25, 1.1]) {
        ctx.fillStyle = c.wallSide;
        ctx.beginPath();
        ctx.moveTo(x + w * fx, y);
        ctx.lineTo(x + w * fx + s * 0.08, y - s * 1.0);
        ctx.lineTo(x + w * fx + s * 0.16, y);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();
      }
    }
    if (has('statues')) {
      statue(ctx, x + w * 0.5, y + s * 0.16, s * 0.2, c);
    }
    if (has('effects')) {
      glow(ctx, x + w / 2, y - h * 0.6, s * 0.9, 'rgba(201, 149, 255, 1)', 0.3 + 0.15 * Math.sin(t * 1.5));
    }
  },
  ChainReactor(ctx, x, y, s, c, has, t, v) {
    const w = s * 0.9;
    const h = s * 0.9;
    if (has('towers')) {
      box(ctx, x + w * 0.85, y - s * 0.05, s * 0.2, s * 1.2, s * 0.1, c.wallSide, shade('#74411a', 0.1), c.wall);
      box(ctx, x - s * 0.15, y - s * 0.05, s * 0.18, s * 0.95, s * 0.1, c.wallSide, shade('#74411a', 0.1), c.wall);
    }
    ctx.fillStyle = c.wall;
    ctx.strokeStyle = OUTLINE;
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.ellipse(x + w / 2, y, w / 2, s * 0.15, 0, 0, Math.PI);
    ctx.lineTo(x, y - h);
    ctx.ellipse(x + w / 2, y - h, w / 2, s * 0.15, 0, Math.PI, 0, true);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
    ctx.fillStyle = c.roof;
    ctx.beginPath();
    ctx.ellipse(x + w / 2, y - h, w / 2, s * 0.15, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    decorate(ctx, v.variant, x, y, w, h, c, t, false);
    for (let i = 0; i < 2; i++) {
      ctx.strokeStyle = c.trim;
      ctx.lineWidth = 3;
      ctx.beginPath();
      ctx.ellipse(x + w / 2, y - h * (0.3 + i * 0.35), w * 0.52, s * 0.15, 0, 0, Math.PI);
      ctx.stroke();
    }
    if (has('statues')) {
      for (const [fx, r] of [[-0.25, 0.14], [1.2, 0.11]]) {
        ctx.fillStyle = c.trim;
        ctx.strokeStyle = OUTLINE;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.arc(x + w * fx, y - s * 0.15, s * r, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();
      }
    }
    if (has('effects')) {
      ctx.save();
      ctx.translate(x + w / 2, y - h - s * 0.35);
      ctx.rotate(t * 1.2);
      ctx.strokeStyle = 'rgba(255, 79, 163, 0.85)';
      ctx.lineWidth = 3;
      ctx.beginPath();
      ctx.ellipse(0, 0, s * 0.35, s * 0.12, 0, 0, Math.PI * 2);
      ctx.stroke();
      ctx.restore();
      glow(ctx, x + w / 2, y - h - s * 0.35, s * 0.4, 'rgba(255, 159, 208, 1)', 0.45);
    }
  },
  Statues(ctx, x, y, s, c, has, t, v) {
    const w = s * 1.1;
    box(ctx, x, y, w, s * 0.15, s * 0.3, c.wallSide, shade('#74411a', 0.15), c.wall);
    statue(ctx, x + w * 0.5, y - s * 0.15, s * 0.42, c);
    decorate(ctx, v.variant, x, y, w, s * 0.15, c, t, false);
    if (has('towers')) {
      statue(ctx, x + w * 0.12, y - s * 0.15, s * 0.28, c);
    }
    if (has('statues')) {
      statue(ctx, x + w * 0.88, y - s * 0.15, s * 0.28, c);
    }
    if (has('effects')) {
      ctx.strokeStyle = `rgba(255, 243, 168, ${0.7 + 0.3 * Math.sin(t * 2)})`;
      ctx.lineWidth = 3;
      ctx.beginPath();
      ctx.ellipse(x + w * 0.5, y - s * 1.05, s * 0.2, s * 0.06, 0, 0, Math.PI * 2);
      ctx.stroke();
    }
  },
};

function drawPlot(ctx, x, y, s) {
  ctx.setLineDash([6, 5]);
  ctx.strokeStyle = 'rgba(255, 255, 255, 0.85)';
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.ellipse(x + s * 0.6, y, s * 0.7, s * 0.2, 0, 0, Math.PI * 2);
  ctx.stroke();
  ctx.setLineDash([]);
}

function drawBackground(ctx, width, height, c, v, horizon, t) {
  const sky = ctx.createLinearGradient(0, 0, 0, horizon);
  sky.addColorStop(0, c.skyTop);
  sky.addColorStop(1, c.skyLow);
  ctx.fillStyle = sky;
  ctx.fillRect(0, 0, width, horizon + 2);
  if (v.stars) {
    for (let i = 0; i < 40; i++) {
      const a = 0.5 + 0.5 * Math.sin(t * 1.5 + i);
      ctx.fillStyle = `rgba(255, 255, 255, ${0.4 + 0.5 * a})`;
      ctx.fillRect(width * hash01(i, 1), horizon * 0.8 * hash01(i, 2), 2, 2);
    }
  } else {
    ctx.fillStyle = 'rgba(255, 255, 255, 0.85)';
    for (let i = 0; i < 4; i++) {
      const cx = ((width * hash01(i, 9) + t * 6 * (i + 1)) % (width + 120)) - 60;
      const cy = horizon * (0.18 + 0.35 * hash01(i, 4));
      ctx.beginPath();
      ctx.arc(cx, cy, 16, 0, Math.PI * 2);
      ctx.arc(cx + 18, cy - 8, 20, 0, Math.PI * 2);
      ctx.arc(cx + 38, cy, 15, 0, Math.PI * 2);
      ctx.fill();
    }
  }
  ctx.fillStyle = c.hill;
  ctx.beginPath();
  ctx.moveTo(0, horizon);
  for (let x = 0; x <= width; x += width / 6) {
    ctx.quadraticCurveTo(x + width / 12, horizon - 40 - 30 * hash01(Math.round(x), 3), x + width / 6, horizon);
  }
  ctx.lineTo(width, height);
  ctx.lineTo(0, height);
  ctx.closePath();
  ctx.fill();
  const ground = ctx.createLinearGradient(0, horizon, 0, height);
  ground.addColorStop(0, c.ground);
  ground.addColorStop(1, c.groundDark);
  ctx.fillStyle = ground;
  ctx.fillRect(0, horizon, width, height - horizon);
}

function drawBunting(ctx, width, y, t) {
  const colors = ['#ff4fa3', '#ffcc33', '#2f9bff', '#5cc626'];
  ctx.strokeStyle = OUTLINE;
  ctx.lineWidth = 1.5;
  ctx.beginPath();
  ctx.moveTo(0, y);
  ctx.quadraticCurveTo(width / 2, y + 26, width, y);
  ctx.stroke();
  for (let i = 1; i < 18; i++) {
    const x = (width / 18) * i;
    const k = x / width;
    const yy = y + 26 * 2 * k * (1 - k) + Math.sin(t * 2 + i) * 1.5;
    ctx.fillStyle = colors[i % colors.length];
    ctx.beginPath();
    ctx.moveTo(x - 7, yy);
    ctx.lineTo(x + 7, yy);
    ctx.lineTo(x, yy + 14);
    ctx.closePath();
    ctx.fill();
  }
}

/**
 * Draws the whole Empire of `view` (the server's EmpireView) on a canvas of `width` x `height` CSS pixels.
 * Buildings outside the current tier show as dashed construction plots.
 */
export function drawEmpire(ctx, width, height, view, t = 0) {
  const c = themeColors(view.world.themeId);
  const v = VARIANTS[view.world.paletteVariant] || VARIANTS.day;
  const horizon = height * 0.42;
  ctx.clearRect(0, 0, width, height);
  drawBackground(ctx, width, height, c, v, horizon, t);

  const buildings = view.buildings;
  const n = Math.max(1, buildings.length);
  // A zigzag of two depth rows: even buildings stand further back, odd ones in front, so neighbours never hide each other.
  const placed = buildings.map((b, i) => {
    const back = i % 2 === 0;
    const y = horizon + (height - horizon) * (back ? 0.42 : 0.84);
    const s = Math.min((width / n) * 0.62, height * 0.22) * (back ? 0.82 : 1) * (1 + Math.min(b.level, 12) * 0.03);
    return { b, back, y, s, x: (width * (i + 0.5)) / n - s * 0.75 };
  });
  for (const { b, y, s, x } of [...placed.filter((p) => p.back), ...placed.filter((p) => !p.back)]) {
    ctx.fillStyle = 'rgba(0, 0, 0, 0.18)';
    ctx.beginPath();
    ctx.ellipse(x + s * 0.75, y + s * 0.06, s * 0.95, s * 0.16, 0, 0, Math.PI * 2);
    ctx.fill();
    if (!b.inTier || b.level === 0) {
      drawPlot(ctx, x, y, s);
      continue;
    }
    const layers = new Set(b.layers);
    const family = FAMILIES[b.id] || FAMILIES.Palace;
    family(ctx, x, y, s, c, (layer) => layers.has(layer), t, { variant: b.variantId, lights: v.lights });
  }

  if (v.tint) {
    ctx.fillStyle = v.tint;
    ctx.fillRect(0, 0, width, height);
  }
  if (v.bunting) {
    drawBunting(ctx, width, height * 0.06, t);
  }
}
