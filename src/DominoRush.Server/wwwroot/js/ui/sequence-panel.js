// Placed-stones panel below the track view. Every stone placed so far is a closed tile marked with
// its type; hovering (after a short intent delay), clicking, tapping or the toggle button opens all
// stones with their full face art, and the arrow keys inspect them one at a time. During a TOPPLE
// it shows the run being presented and highlights the falling stone. It only displays what it is
// given; it never changes game state and has no access to the game API.

import { formatAmount } from '../presentation/director.js';
import { presetFor } from '../presentation/theme.js';
import { clamp, ease } from '../shared/math.js';
import {
  CLOSED_TILE, drawClosedTile, drawEmptyStrip, drawOpenTile, drawTypeIcon, gridLayout, hitTest, stripLayout, tileRect,
  visibleTiles,
} from '../render/sequence-strip.js';

const OPEN_DELAY_MS = 220;
const CLOSE_DELAY_MS = 350;
const APPEAR_MS = 340;
// The empty strip shows ghost slots instead of a sentence; the strip's aria-label says it in words.
const EMPTY_TEXT = '';

function pixelRatio() {
  return Math.min(3, window.devicePixelRatio || 1);
}

function sizeCanvas(canvas, width, height) {
  const ratio = pixelRatio();
  canvas.style.width = `${width}px`;
  canvas.style.height = `${height}px`;
  const w = Math.max(1, Math.round(width * ratio));
  const h = Math.max(1, Math.round(height * ratio));
  if (canvas.width !== w) {
    canvas.width = w;
  }
  if (canvas.height !== h) {
    canvas.height = h;
  }
}

function signature(stones) {
  return stones.map((s) => s.instanceId).join('|');
}

export class SequencePanel {
  /**
   * @param root element containing the panel markup (see index.html)
   * @param theme normalized visual theme (stone colours, symbols and face art)
   * @param reducedMotion () => boolean
   */
  constructor({ root, theme, reducedMotion = () => false }) {
    const find = (id) => {
      const element = root.querySelector(`#${id}`);
      if (!element) {
        throw new Error(`Sequence panel element #${id} is missing.`);
      }
      return element;
    };
    this.root = root;
    this.theme = theme;
    this.reducedMotion = reducedMotion;
    this.toggle = find('sequence-toggle');
    this.countLabel = find('sequence-count');
    this.types = find('sequence-types');
    this.strip = find('sequence-strip');
    this.stripTrack = find('sequence-strip-track');
    this.stripCanvas = find('sequence-canvas');
    this.pop = find('sequence-pop');
    this.detail = find('sequence-detail');
    this.grid = find('sequence-grid');
    this.gridTrack = find('sequence-grid-track');
    this.gridCanvas = find('sequence-grid-canvas');
    this.stones = [];
    this.shown = [];
    this.shownKey = '';
    this.presenting = null;
    this.catalog = new Map();
    this.active = -1;
    this.hovered = -1;
    this.selected = -1;
    this.filter = null;
    this.open = false;
    this.pinned = false;
    this.appear = new Map();
    this.frame = 0;
    this.openTimer = 0;
    this.closeTimer = 0;
    this.stripLayout = stripLayout(0, 1);
    this.gridLayout = gridLayout(0, 1);
    this.rect = { x: 0, y: 0, width: 0, height: 0 };
    this.bind();
    this.renderSummary();
    this.layout();
    this.requestDraw();
  }

  // ---- Data ----------------------------------------------------------------------------------

  /** Authoritative building sequence (and the stone catalog for display names). */
  update(stones, catalog = null) {
    if (catalog) {
      this.catalog = new Map(catalog.map((entry) => [entry.id, entry]));
    }
    this.stones = stones.slice();
    if (!this.presenting) {
      this.show(this.stones);
    }
  }

  /** A TOPPLE or replay is being presented: show its stones until endPresentation(). */
  present(stones) {
    this.presenting = stones.slice();
    this.active = -1;
    this.show(this.presenting);
  }

  /** Highlights the stone the presentation is toppling (and keeps it in view). */
  setActive(position) {
    if (!this.presenting || position === this.active) {
      return;
    }
    this.active = position;
    if (position >= 0) {
      this.scrollStripTo(position, 'center', false);
      if (this.open) {
        this.scrollGridTo(position);
      }
    }
    this.requestDraw();
  }

  endPresentation() {
    if (!this.presenting) {
      return;
    }
    this.presenting = null;
    this.active = -1;
    this.show(this.stones);
  }

  show(stones) {
    const key = signature(stones);
    if (key === this.shownKey) {
      return;
    }
    const before = this.shown;
    const atEnd = this.strip.scrollLeft + this.strip.clientWidth >= this.strip.scrollWidth - 4;
    const grew = stones.length > before.length && before.every((s, i) => stones[i].instanceId === s.instanceId);
    this.shown = stones;
    this.shownKey = key;
    this.appear.clear();
    if (grew && before.length > 0 && !this.reducedMotion()) {
      for (let i = before.length; i < stones.length; i += 1) {
        this.appear.set(i, null);
      }
    }
    if (this.selected >= stones.length) {
      this.selected = -1;
    }
    this.hovered = -1;
    if (stones.length === 0 && this.open) {
      this.setOpen(false, false);
    }
    this.renderSummary();
    this.layout();
    if (grew && atEnd) {
      this.scrollStripTo(stones.length - 1, 'end', true);
    } else if (!grew) {
      this.strip.scrollLeft = 0;
    }
    this.updateDetail();
    this.requestDraw();
  }

  presetOf(view) {
    return presetFor(this.theme, view.visualToken, view.isMystery === true);
  }

  nameOf(view) {
    const entry = this.catalog.get(view.definitionId);
    return entry && entry.displayName ? entry.displayName : this.presetOf(view).label || view.definitionId;
  }

  renderSummary() {
    const n = this.shown.length;
    this.countLabel.textContent = String(n);
    const groups = new Map();
    for (const view of this.shown) {
      const group = groups.get(view.definitionId) || { view, count: 0 };
      group.count += 1;
      groups.set(view.definitionId, group);
    }
    const chips = [];
    const ratio = pixelRatio();
    for (const [id, group] of groups) {
      const chip = document.createElement('li');
      chip.className = 'type-chip';
      chip.dataset.type = id;
      const icon = document.createElement('canvas');
      icon.className = 'type-icon';
      icon.width = Math.round(14 * ratio);
      icon.height = Math.round(22 * ratio);
      icon.setAttribute('aria-hidden', 'true');
      const ctx = icon.getContext('2d');
      if (ctx) {
        ctx.scale(ratio, ratio);
        drawTypeIcon(ctx, this.presetOf(group.view), 14, 22);
      }
      const name = document.createElement('span');
      name.textContent = this.nameOf(group.view);
      const count = document.createElement('b');
      count.textContent = `x${group.count}`;
      chip.append(icon, name, count);
      chips.push(chip);
    }
    this.types.replaceChildren(...chips);
    const parts = Array.from(groups.values(), (g) => `${g.count} ${this.nameOf(g.view)}`).join(', ');
    this.strip.setAttribute('aria-label', n === 0 ? 'No stones placed yet' : `${n} stone${n === 1 ? '' : 's'} placed: ${parts}`);
    this.toggle.disabled = n === 0;
  }

  updateDetail() {
    const n = this.shown.length;
    const index = this.hovered >= 0 ? this.hovered : this.selected;
    const view = this.shown[index];
    if (!view) {
      this.detail.textContent = n === 0 ? '' : `${n} stone${n === 1 ? '' : 's'}. Hover, tap or use the arrow keys to inspect one.`;
      return;
    }
    const parts = [`#${view.position + 1} ${this.nameOf(view)}`];
    if (view.rarity) {
      parts.push(view.rarity);
    }
    const rewards = (view.guaranteedRewards || []).map((r) => `+${formatAmount(r.amount)} ${r.rewardType}`).join(', ');
    if (rewards) {
      parts.push(`guaranteed ${rewards}`);
    }
    if (view.isMystery) {
      parts.push('Mystery: a positive surprise revealed at TOPPLE');
    }
    this.detail.textContent = parts.join(' | ');
  }

  // ---- Open / close and input ----------------------------------------------------------------

  bind() {
    this.toggle.addEventListener('click', () => this.setOpen(!this.open, true));
    this.root.addEventListener('pointerenter', (event) => {
      if (event.pointerType === 'mouse') {
        this.hoverIntent(true);
      }
    });
    this.root.addEventListener('pointerleave', (event) => {
      if (event.pointerType === 'mouse') {
        this.hoverIntent(false);
        this.setHovered(-1);
        this.setFilter(null);
      }
    });
    this.strip.addEventListener('click', (event) => {
      const index = this.hit(this.strip, this.stripLayout, event);
      this.setOpen(true, true);
      if (index >= 0) {
        this.select(index);
      }
    });
    this.strip.addEventListener('pointermove', (event) => this.setHovered(this.hit(this.strip, this.stripLayout, event)));
    this.grid.addEventListener('pointermove', (event) => this.setHovered(this.hit(this.grid, this.gridLayout, event)));
    this.grid.addEventListener('click', (event) => {
      const index = this.hit(this.grid, this.gridLayout, event);
      if (index >= 0) {
        this.select(index);
      }
    });
    this.strip.addEventListener('scroll', () => this.requestDraw(), { passive: true });
    this.grid.addEventListener('scroll', () => this.requestDraw(), { passive: true });
    this.grid.addEventListener('keydown', (event) => this.onKey(event));
    this.root.addEventListener('keydown', (event) => {
      if (event.key === 'Escape' && this.open) {
        event.preventDefault();
        this.setOpen(false, false);
        this.toggle.focus();
      }
    });
    document.addEventListener('pointerdown', (event) => {
      if (this.open && !this.root.contains(event.target)) {
        this.setOpen(false, false);
      }
    });
    this.types.addEventListener('pointerover', (event) => {
      const chip = event.target instanceof Element ? event.target.closest('[data-type]') : null;
      this.setFilter(chip ? chip.dataset.type : null);
    });
    if (typeof ResizeObserver === 'function') {
      new ResizeObserver(() => {
        this.layout();
        this.requestDraw();
      }).observe(this.strip);
    }
  }

  hoverIntent(inside) {
    clearTimeout(this.openTimer);
    clearTimeout(this.closeTimer);
    this.openTimer = 0;
    this.closeTimer = 0;
    if (inside && !this.open) {
      this.openTimer = setTimeout(() => this.setOpen(true, false), OPEN_DELAY_MS);
    } else if (!inside && this.open && !this.pinned) {
      this.closeTimer = setTimeout(() => this.setOpen(false, false), CLOSE_DELAY_MS);
    }
  }

  /** pinned: opened by click, tap or keyboard, so it stays open when the pointer leaves. */
  setOpen(open, pinned) {
    clearTimeout(this.openTimer);
    clearTimeout(this.closeTimer);
    this.openTimer = 0;
    this.closeTimer = 0;
    const next = open && this.shown.length > 0;
    this.pinned = next && pinned;
    if (next === this.open) {
      return;
    }
    this.open = next;
    this.pop.hidden = !next;
    this.root.classList.toggle('open', next);
    this.toggle.setAttribute('aria-expanded', String(next));
    if (!next) {
      this.selected = -1;
    }
    this.layout();
    const focus = this.hovered >= 0 ? this.hovered : this.active;
    if (next && focus >= 0) {
      this.scrollGridTo(focus);
    }
    this.updateDetail();
    this.requestDraw();
  }

  setHovered(index) {
    if (index === this.hovered) {
      return;
    }
    this.hovered = index;
    if (index >= 0 && this.open) {
      this.scrollGridTo(index);
    }
    this.updateDetail();
    this.requestDraw();
  }

  setFilter(type) {
    if (type !== this.filter) {
      this.filter = type;
      this.requestDraw();
    }
  }

  select(index) {
    this.selected = clamp(index, 0, this.shown.length - 1);
    this.scrollGridTo(this.selected);
    this.scrollStripTo(this.selected, 'visible', true);
    this.updateDetail();
    this.requestDraw();
  }

  onKey(event) {
    const n = this.shown.length;
    if (n === 0) {
      return;
    }
    const columns = this.gridLayout.columns;
    const current = this.selected;
    let next;
    switch (event.key) {
      case 'ArrowRight':
        next = current + 1;
        break;
      case 'ArrowLeft':
        next = current - 1;
        break;
      case 'ArrowDown':
        next = current + columns;
        break;
      case 'ArrowUp':
        next = current - columns;
        break;
      case 'Home':
        next = 0;
        break;
      case 'End':
        next = n - 1;
        break;
      default:
        return;
    }
    event.preventDefault();
    this.hovered = -1;
    this.select(current < 0 ? 0 : next);
  }

  /** Tile under the pointer, in the content coordinates of a scrolled container. */
  hit(scroller, layout, event) {
    const rect = scroller.getBoundingClientRect();
    const x = event.clientX - rect.left - scroller.clientLeft + scroller.scrollLeft;
    const y = event.clientY - rect.top - scroller.clientTop + scroller.scrollTop;
    return hitTest(layout, x, y);
  }

  // ---- Layout, scrolling and drawing ---------------------------------------------------------

  layout() {
    const n = this.shown.length;
    // clientWidth rounds; a fractional container would overflow by a sub-pixel and show a scrollbar.
    const width = Math.max(1, Math.min(this.strip.clientWidth, Math.floor(this.strip.getBoundingClientRect().width)));
    this.stripLayout = stripLayout(n, width);
    this.stripTrack.style.width = `${this.stripLayout.contentWidth}px`;
    this.stripTrack.style.height = `${this.stripLayout.contentHeight}px`;
    sizeCanvas(this.stripCanvas, width, this.stripLayout.contentHeight);
    if (this.open) {
      const gridWidth = Math.max(1, this.grid.clientWidth);
      this.gridLayout = gridLayout(n, gridWidth);
      this.gridTrack.style.height = `${this.gridLayout.contentHeight}px`;
      sizeCanvas(this.gridCanvas, gridWidth, Math.max(1, Math.min(this.grid.clientHeight, this.gridLayout.contentHeight)));
    }
  }

  scrollStripTo(index, align, smooth) {
    if (index < 0 || index >= this.shown.length) {
      return;
    }
    tileRect(this.stripLayout, index, this.rect);
    const width = this.strip.clientWidth;
    const left = this.strip.scrollLeft;
    let target;
    if (align === 'center') {
      target = this.rect.x + this.rect.width / 2 - width / 2;
    } else if (align === 'end') {
      target = this.rect.x + this.rect.width + CLOSED_TILE.padX - width;
    } else if (this.rect.x < left) {
      target = this.rect.x - CLOSED_TILE.padX;
    } else if (this.rect.x + this.rect.width > left + width) {
      target = this.rect.x + this.rect.width + CLOSED_TILE.padX - width;
    } else {
      return;
    }
    this.strip.scrollTo({ left: Math.max(0, target), behavior: smooth && !this.reducedMotion() ? 'smooth' : 'auto' });
  }

  scrollGridTo(index) {
    if (!this.open || index < 0 || index >= this.shown.length) {
      return;
    }
    tileRect(this.gridLayout, index, this.rect);
    const top = this.grid.scrollTop;
    const height = this.grid.clientHeight;
    const bottom = this.rect.y + this.rect.height + 24;
    if (this.rect.y < top) {
      this.grid.scrollTop = this.rect.y - 8;
    } else if (bottom > top + height) {
      this.grid.scrollTop = bottom - height;
    }
  }

  requestDraw() {
    if (!this.frame) {
      this.frame = requestAnimationFrame((now) => this.draw(now));
    }
  }

  /** Scale of a tile popping in after a PLACE; 1 when settled. */
  appearScale(index, now) {
    if (!this.appear.has(index)) {
      return 1;
    }
    let start = this.appear.get(index);
    if (start === null) {
      start = now;
      this.appear.set(index, now);
    }
    const t = (now - start) / APPEAR_MS;
    if (t >= 1) {
      this.appear.delete(index);
      return 1;
    }
    return 0.35 + 0.65 * ease.outBack(Math.max(0, t));
  }

  draw(now) {
    this.frame = 0;
    const ratio = pixelRatio();
    const n = this.shown.length;
    const focus = this.hovered >= 0 ? this.hovered : this.selected;

    const strip = this.stripCanvas.getContext('2d');
    if (strip) {
      const width = this.stripCanvas.width / ratio;
      const height = this.stripCanvas.height / ratio;
      strip.setTransform(ratio, 0, 0, ratio, 0, 0);
      strip.clearRect(0, 0, width, height);
      if (n === 0) {
        drawEmptyStrip(strip, width, height, EMPTY_TEXT);
      } else {
        const scrollX = this.strip.scrollLeft;
        const [first, last] = visibleTiles(this.stripLayout, scrollX, 0, width, height);
        for (let i = first; i <= last; i += 1) {
          const view = this.shown[i];
          tileRect(this.stripLayout, i, this.rect);
          drawClosedTile(strip, this.rect.x - scrollX, this.rect.y, this.presetOf(view), {
            scale: this.appearScale(i, now),
            active: i === this.active,
            hover: i === focus,
            alpha: this.active >= 0 && i < this.active ? 0.6 : 1,
            dim: this.filter !== null && view.definitionId !== this.filter,
          });
        }
      }
    }

    if (this.open) {
      const grid = this.gridCanvas.getContext('2d');
      if (grid) {
        const width = this.gridCanvas.width / ratio;
        const height = this.gridCanvas.height / ratio;
        grid.setTransform(ratio, 0, 0, ratio, 0, 0);
        grid.clearRect(0, 0, width, height);
        const scrollY = this.grid.scrollTop;
        const [first, last] = visibleTiles(this.gridLayout, 0, scrollY, width, height);
        for (let i = first; i <= last; i += 1) {
          const view = this.shown[i];
          tileRect(this.gridLayout, i, this.rect);
          drawOpenTile(grid, this.rect.x, this.rect.y - scrollY, this.presetOf(view), view.position + 1, {
            scale: this.appearScale(i, now),
            active: i === this.active,
            hover: i === this.hovered,
            selected: i === this.selected,
            alpha: this.active >= 0 && i < this.active ? 0.6 : 1,
            dim: this.filter !== null && view.definitionId !== this.filter,
          });
        }
      }
    }
    if (this.appear.size > 0) {
      this.requestDraw();
    }
  }
}
