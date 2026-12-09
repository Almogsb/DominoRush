// Procedural symbols and icons for the Canvas 2D adapter. Original shapes only; no images, fonts or
// icon packs. Every function draws centred on the origin of the current transform.

import { shade } from '../shared/color.js';
import { TAU } from '../shared/math.js';

// Heavy display faces that ship with Windows first (docs/UI_STYLE_GUIDE.md section 4); no font files.
const FONT = '"Segoe UI Black", "Arial Black", "Segoe UI", system-ui, -apple-system, Roboto, "Helvetica Neue", Arial, sans-serif';

function star(ctx, points, outer, inner, rotation = -Math.PI / 2) {
  ctx.beginPath();
  for (let i = 0; i < points * 2; i += 1) {
    const r = i % 2 === 0 ? outer : inner;
    const a = rotation + (i * Math.PI) / points;
    const x = Math.cos(a) * r;
    const y = Math.sin(a) * r;
    if (i === 0) {
      ctx.moveTo(x, y);
    } else {
      ctx.lineTo(x, y);
    }
  }
  ctx.closePath();
}

export function roundedRect(ctx, x, y, w, h, r) {
  const radius = Math.max(0, Math.min(r, w / 2, h / 2));
  ctx.beginPath();
  ctx.moveTo(x + radius, y);
  ctx.arcTo(x + w, y, x + w, y + h, radius);
  ctx.arcTo(x + w, y + h, x, y + h, radius);
  ctx.arcTo(x, y + h, x, y, radius);
  ctx.arcTo(x, y, x + w, y, radius);
  ctx.closePath();
}

function gemPath(ctx, s) {
  ctx.beginPath();
  ctx.moveTo(-s * 0.5, -s * 0.12);
  ctx.lineTo(-s * 0.28, -s * 0.42);
  ctx.lineTo(s * 0.28, -s * 0.42);
  ctx.lineTo(s * 0.5, -s * 0.12);
  ctx.lineTo(0, s * 0.5);
  ctx.closePath();
}

function boltPath(ctx, s) {
  ctx.beginPath();
  ctx.moveTo(s * 0.12, -s * 0.5);
  ctx.lineTo(-s * 0.3, s * 0.06);
  ctx.lineTo(-s * 0.02, s * 0.06);
  ctx.lineTo(-s * 0.14, s * 0.5);
  ctx.lineTo(s * 0.32, -s * 0.08);
  ctx.lineTo(s * 0.04, -s * 0.08);
  ctx.closePath();
}

function flamePath(ctx, s) {
  ctx.beginPath();
  ctx.moveTo(0, -s * 0.5);
  ctx.bezierCurveTo(s * 0.18, -s * 0.22, s * 0.42, -s * 0.06, s * 0.36, s * 0.18);
  ctx.bezierCurveTo(s * 0.3, s * 0.42, s * 0.12, s * 0.5, 0, s * 0.5);
  ctx.bezierCurveTo(-s * 0.12, s * 0.5, -s * 0.34, s * 0.42, -s * 0.36, s * 0.16);
  ctx.bezierCurveTo(-s * 0.38, -s * 0.04, -s * 0.18, -s * 0.12, -s * 0.12, -s * 0.3);
  ctx.bezierCurveTo(-s * 0.04, -s * 0.18, s * 0.02, -s * 0.3, 0, -s * 0.5);
  ctx.closePath();
}

/** Heater shield outline: flat top, straight upper sides, curved down to a point. */
function shieldPath(ctx, s, inset = 0) {
  const w = s * 0.4 - inset;
  const top = -s * 0.44 + inset;
  const bottom = s * 0.5 - inset * 1.6;
  ctx.beginPath();
  ctx.moveTo(-w, top + s * 0.04);
  ctx.quadraticCurveTo(0, top - s * 0.05, w, top + s * 0.04);
  ctx.lineTo(w, -s * 0.02);
  ctx.bezierCurveTo(w, s * 0.24, s * 0.16, s * 0.4, 0, bottom);
  ctx.bezierCurveTo(-s * 0.16, s * 0.4, -w, s * 0.24, -w, -s * 0.02);
  ctx.closePath();
}

/** One sword along the local y axis, tip up; `part` selects the blade or the hilt. */
function swordPath(ctx, s, part) {
  ctx.beginPath();
  if (part === 'blade') {
    ctx.moveTo(0, -s * 0.5);
    ctx.lineTo(s * 0.065, -s * 0.38);
    ctx.lineTo(s * 0.065, s * 0.13);
    ctx.lineTo(-s * 0.065, s * 0.13);
    ctx.lineTo(-s * 0.065, -s * 0.38);
    ctx.closePath();
  } else {
    roundedRect(ctx, -s * 0.2, s * 0.12, s * 0.4, s * 0.075, s * 0.035);
    ctx.rect(-s * 0.035, s * 0.19, s * 0.07, s * 0.17);
    ctx.moveTo(s * 0.06, s * 0.41);
    ctx.arc(0, s * 0.41, s * 0.06, 0, TAU);
  }
}

function shapePath(ctx, shape, s) {
  switch (shape) {
    case 'coin':
      ctx.beginPath();
      ctx.arc(0, 0, s * 0.45, 0, TAU);
      return true;
    case 'gem':
      gemPath(ctx, s);
      return true;
    case 'bolt':
      boltPath(ctx, s);
      return true;
    case 'flame':
      flamePath(ctx, s);
      return true;
    case 'star':
      star(ctx, 5, s * 0.5, s * 0.21);
      return true;
    case 'dot':
      ctx.beginPath();
      ctx.arc(0, 0, s * 0.2, 0, TAU);
      return true;
    default:
      return false;
  }
}

/** Raised (embossed) symbol on a stone face. */
export function drawSymbol(ctx, shape, size, color, accent) {
  const s = size;
  ctx.save();
  ctx.lineJoin = 'round';
  ctx.lineCap = 'round';
  for (const pass of [0, 1]) {
    ctx.save();
    if (pass === 0) {
      ctx.translate(s * 0.035, s * 0.05);
    }
    const fill = pass === 0 ? 'rgba(0,0,0,0.28)' : color;
    ctx.fillStyle = fill;
    ctx.strokeStyle = fill;
    switch (shape) {
      case 'coin':
        ctx.lineWidth = s * 0.09;
        ctx.beginPath();
        ctx.arc(0, 0, s * 0.4, 0, TAU);
        ctx.stroke();
        star(ctx, 4, s * 0.24, s * 0.08, 0);
        ctx.fill();
        break;
      case 'snowflake':
        ctx.lineWidth = s * 0.075;
        for (let i = 0; i < 6; i += 1) {
          ctx.save();
          ctx.rotate((i * TAU) / 6);
          ctx.beginPath();
          ctx.moveTo(0, 0);
          ctx.lineTo(0, -s * 0.46);
          ctx.moveTo(0, -s * 0.28);
          ctx.lineTo(-s * 0.12, -s * 0.38);
          ctx.moveTo(0, -s * 0.28);
          ctx.lineTo(s * 0.12, -s * 0.38);
          ctx.stroke();
          ctx.restore();
        }
        break;
      case 'magnet':
        ctx.lineWidth = s * 0.2;
        ctx.lineCap = 'butt';
        ctx.beginPath();
        ctx.arc(0, -s * 0.02, s * 0.28, Math.PI, 0, true);
        ctx.moveTo(-s * 0.28, -s * 0.02);
        ctx.lineTo(-s * 0.28, -s * 0.34);
        ctx.moveTo(s * 0.28, -s * 0.02);
        ctx.lineTo(s * 0.28, -s * 0.34);
        ctx.stroke();
        if (pass === 1) {
          ctx.strokeStyle = accent;
          ctx.beginPath();
          ctx.moveTo(-s * 0.28, -s * 0.3);
          ctx.lineTo(-s * 0.28, -s * 0.46);
          ctx.moveTo(s * 0.28, -s * 0.3);
          ctx.lineTo(s * 0.28, -s * 0.46);
          ctx.stroke();
        }
        break;
      case 'question':
        ctx.font = `900 ${Math.round(s * 0.95)}px ${FONT}`;
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        ctx.fillText('?', 0, s * 0.04);
        break;
      case 'chain':
        ctx.lineWidth = s * 0.1;
        for (const offset of [-1, 1]) {
          ctx.save();
          ctx.translate(offset * s * 0.12, offset * s * 0.12);
          ctx.rotate(-Math.PI / 4);
          roundedRect(ctx, -s * 0.24, -s * 0.13, s * 0.48, s * 0.26, s * 0.13);
          ctx.stroke();
          ctx.restore();
        }
        break;
      case 'swords':
        // Two crossed swords: blades in the symbol colour, hilts in the accent.
        for (const angle of [-Math.PI / 4, Math.PI / 4]) {
          ctx.save();
          ctx.rotate(angle);
          ctx.translate(0, -s * 0.02);
          swordPath(ctx, s * 0.98, 'blade');
          ctx.fill();
          if (pass === 1) {
            ctx.fillStyle = accent;
          }
          swordPath(ctx, s * 0.98, 'hilt');
          ctx.fill();
          ctx.fillStyle = fill;
          ctx.restore();
        }
        break;
      case 'shield':
        shieldPath(ctx, s);
        ctx.fill();
        if (pass === 1) {
          ctx.lineWidth = s * 0.06;
          ctx.strokeStyle = accent;
          shieldPath(ctx, s, s * 0.08);
          ctx.stroke();
          ctx.fillStyle = accent;
          ctx.beginPath();
          ctx.arc(0, -s * 0.02, s * 0.1, 0, TAU);
          ctx.fill();
        }
        break;
      default:
        if (shapePath(ctx, shape, s)) {
          ctx.fill();
        }
    }
    ctx.restore();
  }
  // Highlight for the faceted and fiery shapes.
  if (shape === 'gem') {
    ctx.strokeStyle = accent;
    ctx.lineWidth = s * 0.04;
    ctx.beginPath();
    ctx.moveTo(-s * 0.5, -s * 0.12);
    ctx.lineTo(s * 0.5, -s * 0.12);
    ctx.moveTo(-s * 0.12, -s * 0.42);
    ctx.lineTo(0, s * 0.5);
    ctx.moveTo(s * 0.12, -s * 0.42);
    ctx.lineTo(0, s * 0.5);
    ctx.stroke();
  } else if (shape === 'flame') {
    ctx.fillStyle = accent;
    ctx.globalAlpha = 0.55;
    ctx.scale(0.5, 0.55);
    ctx.translate(0, s * 0.3);
    flamePath(ctx, s);
    ctx.fill();
  } else if (shape === 'swords') {
    ctx.strokeStyle = 'rgba(255,255,255,0.75)';
    ctx.lineWidth = Math.max(0.6, s * 0.022);
    for (const angle of [-Math.PI / 4, Math.PI / 4]) {
      ctx.save();
      ctx.rotate(angle);
      ctx.beginPath();
      ctx.moveTo(0, -s * 0.44);
      ctx.lineTo(0, s * 0.1);
      ctx.stroke();
      ctx.restore();
    }
  } else if (shape === 'shield') {
    ctx.strokeStyle = 'rgba(255,255,255,0.6)';
    ctx.lineWidth = Math.max(0.6, s * 0.035);
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(-s * 0.26, -s * 0.3);
    ctx.quadraticCurveTo(-s * 0.27, s * 0.08, -s * 0.12, s * 0.26);
    ctx.stroke();
  }
  ctx.restore();
}

/** Full-colour reward icon (coins and gems flying to the HUD, popups, banners). */
export function drawIcon(ctx, icon, size, color) {
  const s = size;
  ctx.save();
  ctx.lineJoin = 'round';
  if (icon === 'coin') {
    const g = ctx.createRadialGradient(-s * 0.15, -s * 0.18, s * 0.05, 0, 0, s * 0.5);
    g.addColorStop(0, '#fff8d6');
    g.addColorStop(0.45, color);
    g.addColorStop(1, shade(color, -0.45));
    ctx.fillStyle = g;
    ctx.beginPath();
    ctx.arc(0, 0, s * 0.48, 0, TAU);
    ctx.fill();
    ctx.lineWidth = s * 0.07;
    ctx.strokeStyle = shade(color, -0.55);
    ctx.stroke();
    ctx.lineWidth = s * 0.05;
    ctx.strokeStyle = shade(color, 0.5);
    ctx.beginPath();
    ctx.arc(0, 0, s * 0.33, 0, TAU);
    ctx.stroke();
    ctx.fillStyle = shade(color, -0.4);
    star(ctx, 4, s * 0.2, s * 0.07, 0);
    ctx.fill();
  } else if (icon === 'gem') {
    const g = ctx.createLinearGradient(-s * 0.5, -s * 0.5, s * 0.5, s * 0.5);
    g.addColorStop(0, shade(color, 0.6));
    g.addColorStop(0.5, color);
    g.addColorStop(1, shade(color, -0.45));
    ctx.fillStyle = g;
    gemPath(ctx, s);
    ctx.fill();
    ctx.lineWidth = s * 0.05;
    ctx.strokeStyle = shade(color, -0.6);
    ctx.stroke();
    ctx.strokeStyle = 'rgba(255,255,255,0.75)';
    ctx.lineWidth = s * 0.035;
    ctx.beginPath();
    ctx.moveTo(-s * 0.5, -s * 0.12);
    ctx.lineTo(s * 0.5, -s * 0.12);
    ctx.moveTo(-s * 0.12, -s * 0.42);
    ctx.lineTo(0, s * 0.5);
    ctx.moveTo(s * 0.12, -s * 0.42);
    ctx.lineTo(0, s * 0.5);
    ctx.stroke();
  } else {
    ctx.fillStyle = shade(color, -0.25);
    ctx.beginPath();
    ctx.arc(0, 0, s * 0.48, 0, TAU);
    ctx.fill();
    drawSymbol(ctx, icon, s * 0.8, color, shade(color, 0.5));
  }
  ctx.restore();
}

export { FONT, star };
