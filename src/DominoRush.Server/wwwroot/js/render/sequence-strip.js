// Drawing for the placed-stones panel (Canvas 2D). Closed tiles show each stone face down, marked
// with its type colour and symbol; open tiles show the full face art and the position. The layout
// helpers are pure; the drawing works on a caller-supplied context. The panel (ui/sequence-panel.js)
// owns the elements, scrolling and input. Only visible tiles are drawn, so a 500-stone sequence
// costs the same as a short one.

import { FONT, drawSymbol, roundedRect } from './symbols.js';
import { faceSprite } from './sprites.js';
import { rgba } from '../shared/color.js';
import { TAU, clamp } from '../shared/math.js';

export const CLOSED_TILE = Object.freeze({ width: 28, height: 40, gap: 6, padX: 10, padY: 8 });
// Open tiles show the face the player sees in first person: 1:2 like the stone (theme stone.depth : height).
export const OPEN_TILE = Object.freeze({ width: 54, height: 108, label: 18, gap: 10, padX: 12, padY: 10 });
const FACE_ART = [64, 128];
const ACTIVE = '#ff9f1c';
const SELECTED = '#2f7bff';

/** Single row of closed tiles, scrolled horizontally. */
export function stripLayout(count, viewportWidth) {
  const step = CLOSED_TILE.width + CLOSED_TILE.gap;
  return Object.freeze({
    kind: 'strip',
    count,
    step,
    contentWidth: Math.max(viewportWidth, CLOSED_TILE.padX * 2 + count * step - CLOSED_TILE.gap),
    contentHeight: CLOSED_TILE.height + CLOSED_TILE.padY * 2,
  });
}

/** Rows of open tiles that wrap to the viewport width, scrolled vertically. */
export function gridLayout(count, viewportWidth) {
  const stepX = OPEN_TILE.width + OPEN_TILE.gap;
  const stepY = OPEN_TILE.height + OPEN_TILE.label + OPEN_TILE.gap;
  const columns = Math.max(1, Math.floor((viewportWidth - OPEN_TILE.padX * 2 + OPEN_TILE.gap) / stepX));
  const rows = Math.ceil(count / columns);
  const used = Math.min(count, columns) * stepX - OPEN_TILE.gap;
  return Object.freeze({
    kind: 'grid',
    count,
    columns,
    rows,
    stepX,
    stepY,
    offsetX: Math.max(OPEN_TILE.padX, (viewportWidth - used) / 2),
    contentWidth: viewportWidth,
    contentHeight: rows === 0 ? 0 : OPEN_TILE.padY * 2 + rows * stepY - OPEN_TILE.gap,
  });
}

/** Rectangle of tile `index` in content coordinates (the label of an open tile is below it). */
export function tileRect(layout, index, out = { x: 0, y: 0, width: 0, height: 0 }) {
  if (layout.kind === 'strip') {
    out.x = CLOSED_TILE.padX + index * layout.step;
    out.y = CLOSED_TILE.padY;
    out.width = CLOSED_TILE.width;
    out.height = CLOSED_TILE.height;
  } else {
    out.x = layout.offsetX + (index % layout.columns) * layout.stepX;
    out.y = OPEN_TILE.padY + Math.floor(index / layout.columns) * layout.stepY;
    out.width = OPEN_TILE.width;
    out.height = OPEN_TILE.height;
  }
  return out;
}

/** [first, last] indices of the tiles that intersect the visible window; [0, -1] when none. */
export function visibleTiles(layout, scrollX, scrollY, width, height) {
  const n = layout.count;
  if (n === 0) {
    return [0, -1];
  }
  if (layout.kind === 'strip') {
    const first = Math.floor((scrollX - CLOSED_TILE.padX) / layout.step);
    const last = Math.floor((scrollX + width - CLOSED_TILE.padX) / layout.step);
    return [clamp(first, 0, n - 1), clamp(last, 0, n - 1)];
  }
  const firstRow = Math.floor((scrollY - OPEN_TILE.padY) / layout.stepY);
  const lastRow = Math.floor((scrollY + height - OPEN_TILE.padY) / layout.stepY);
  return [clamp(firstRow * layout.columns, 0, n - 1), clamp((lastRow + 1) * layout.columns - 1, 0, n - 1)];
}

/** Index of the tile under a content point, or -1 (gaps and empty cells hit nothing). */
export function hitTest(layout, x, y) {
  if (layout.count === 0) {
    return -1;
  }
  let index;
  let localX;
  let localY;
  let height;
  if (layout.kind === 'strip') {
    index = Math.floor((x - CLOSED_TILE.padX) / layout.step);
    localX = x - CLOSED_TILE.padX - index * layout.step;
    localY = y - CLOSED_TILE.padY;
    height = CLOSED_TILE.height;
  } else {
    const column = Math.floor((x - layout.offsetX) / layout.stepX);
    const row = Math.floor((y - OPEN_TILE.padY) / layout.stepY);
    if (column < 0 || column >= layout.columns || row < 0) {
      return -1;
    }
    index = row * layout.columns + column;
    localX = x - layout.offsetX - column * layout.stepX;
    localY = y - OPEN_TILE.padY - row * layout.stepY;
    height = OPEN_TILE.height + OPEN_TILE.label;
  }
  const width = layout.kind === 'strip' ? CLOSED_TILE.width : OPEN_TILE.width;
  if (index < 0 || index >= layout.count || localX < 0 || localX > width || localY < 0 || localY > height) {
    return -1;
  }
  return index;
}

function ring(ctx, x, y, w, h, radius, color, width) {
  roundedRect(ctx, x, y, w, h, radius);
  ctx.lineWidth = width;
  ctx.strokeStyle = color;
  ctx.stroke();
}

/**
 * Closed tile: the stone lies face down; its type shows as the material colour and a symbol seal.
 * state: { scale, alpha, active, hover, dim }
 */
export function drawClosedTile(ctx, x, y, preset, state = {}) {
  const w = CLOSED_TILE.width;
  const h = CLOSED_TILE.height;
  const m = preset.material;
  const scale = state.scale ?? 1;
  ctx.save();
  ctx.translate(x + w / 2, y + h / 2);
  ctx.scale(scale, scale);
  ctx.globalAlpha = (state.alpha ?? 1) * (state.dim ? 0.3 : 1);
  if (state.active) {
    ctx.fillStyle = rgba(ACTIVE, 0.35);
    roundedRect(ctx, -w / 2 - 5, -h / 2 - 5, w + 10, h + 10, 10);
    ctx.fill();
  }
  ctx.fillStyle = 'rgba(16,40,90,0.2)';
  roundedRect(ctx, -w / 2 + 1, -h / 2 + 3, w, h, 6);
  ctx.fill();
  const body = ctx.createLinearGradient(-w / 2, -h / 2, w / 2, h / 2);
  body.addColorStop(0, m.light);
  body.addColorStop(0.45, m.base);
  body.addColorStop(1, m.dark);
  roundedRect(ctx, -w / 2, -h / 2, w, h, 6);
  ctx.fillStyle = body;
  ctx.fill();
  ctx.lineWidth = 2.2;
  ctx.strokeStyle = m.edge;
  ctx.stroke();
  ring(ctx, -w / 2 + 2.5, -h / 2 + 2.5, w - 5, h - 5, 4.5, rgba(m.rim, 0.55), 1);
  // Gloss streak (docs/UI_STYLE_GUIDE.md section 2).
  ctx.save();
  ctx.translate(-w / 2 + 7, -h / 2 + 6);
  ctx.rotate(-0.35);
  ctx.fillStyle = 'rgba(255,255,255,0.75)';
  roundedRect(ctx, -2, -1.5, 7, 3, 1.5);
  ctx.fill();
  ctx.restore();
  const r = w * 0.36;
  ctx.beginPath();
  ctx.arc(0, 0, r, 0, TAU);
  ctx.fillStyle = m.light;
  ctx.fill();
  ctx.lineWidth = 1.2;
  ctx.strokeStyle = rgba(m.edge, 0.8);
  ctx.stroke();
  drawSymbol(ctx, preset.symbol.shape, r * 1.5, preset.symbol.color, preset.symbol.accent);
  if (state.active || state.hover) {
    ring(ctx, -w / 2 - 2.5, -h / 2 - 2.5, w + 5, h + 5, 8, state.active ? ACTIVE : SELECTED, 2.5);
  }
  ctx.restore();
}

/** Open tile: the stone's face art (as on the track) with its position number. */
export function drawOpenTile(ctx, x, y, preset, number, state = {}) {
  const w = OPEN_TILE.width;
  const h = OPEN_TILE.height;
  const scale = state.scale ?? 1;
  ctx.save();
  ctx.translate(x + w / 2, y + h / 2);
  ctx.scale(scale, scale);
  ctx.translate(-w / 2, -h / 2);
  ctx.globalAlpha = (state.alpha ?? 1) * (state.dim ? 0.3 : 1);
  if (state.active) {
    ctx.fillStyle = rgba(ACTIVE, 0.35);
    roundedRect(ctx, -6, -6, w + 12, h + 12, w * 0.3);
    ctx.fill();
  }
  ctx.fillStyle = 'rgba(16,40,90,0.2)';
  roundedRect(ctx, 2, 4, w, h, w * 0.2);
  ctx.fill();
  ctx.drawImage(faceSprite(preset, FACE_ART[0], FACE_ART[1]), 0, 0, w, h);
  if (state.active || state.hover || state.selected) {
    ring(ctx, -3, -3, w + 6, h + 6, w * 0.26, state.active ? ACTIVE : SELECTED, 3);
  }
  ctx.font = `900 13px ${FONT}`;
  ctx.textAlign = 'center';
  ctx.textBaseline = 'top';
  ctx.lineJoin = 'round';
  ctx.lineWidth = 4;
  ctx.strokeStyle = '#3e1f08';
  ctx.strokeText(`#${number}`, w / 2, h + 4);
  ctx.fillStyle = '#ffffff';
  ctx.fillText(`#${number}`, w / 2, h + 4);
  ctx.restore();
}

/** Small closed tile for a type chip, fitted into width x height pixels. */
export function drawTypeIcon(ctx, preset, width, height) {
  const scale = Math.min(width / (CLOSED_TILE.width + 2), height / (CLOSED_TILE.height + 4));
  ctx.save();
  ctx.translate(width / 2, height / 2);
  ctx.scale(scale, scale);
  drawClosedTile(ctx, -CLOSED_TILE.width / 2, -CLOSED_TILE.height / 2, preset);
  ctx.restore();
}

/** Strip placeholder before the first PLACE: a dashed tile outline and a hint. */
export function drawEmptyStrip(ctx, width, height, text = '') {
  const w = CLOSED_TILE.width;
  const h = CLOSED_TILE.height;
  const y = (height - h) / 2;
  ctx.save();
  ctx.setLineDash([4, 4]);
  // Without a caption the empty strip shows a row of ghost slots, fading out, where the stones will go.
  const slots = text ? 1 : Math.max(1, Math.min(5, Math.floor((width - CLOSED_TILE.padX) / (w + CLOSED_TILE.padX))));
  for (let i = 0; i < slots; i += 1) {
    ctx.globalAlpha = 1 - i * 0.16;
    ring(ctx, CLOSED_TILE.padX + i * (w + CLOSED_TILE.padX), y, w, h, 6, 'rgba(116,65,26,0.6)', 2);
  }
  ctx.globalAlpha = 1;
  ctx.setLineDash([]);
  if (!text) {
    ctx.restore();
    return;
  }
  ctx.font = `900 13px ${FONT}`;
  ctx.textAlign = 'left';
  ctx.textBaseline = 'middle';
  ctx.fillStyle = '#7a5636';
  ctx.fillText(text, CLOSED_TILE.padX + w + 12, height / 2, Math.max(40, width - w - CLOSED_TILE.padX * 2 - 12));
  ctx.restore();
}
