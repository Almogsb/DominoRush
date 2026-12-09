// Tooltips for icon-only controls: the meaning of an icon without words on screen. Any element with `data-tip`
// gets one. A mouse shows it after resting on the element for `hoverMs`; touch shows it on a long press
// (`pressMs`) and hides it when the finger lifts, and the click that would follow that long press is swallowed,
// so asking "what is this?" never also opens the thing. One tooltip at a time, and after one hides another hover
// tooltip waits `cooldownMs`, so moving across a row of icons does not pop a tooltip on every icon.
// Presentation only: no network, storage or game state.

const DEFAULTS = { hoverMs: 650, pressMs: 480, cooldownMs: 900, touchLingerMs: 1200, moveTolerancePx: 10 };

export class Tooltips {
  /**
   * @param {object} [options]
   * @param {HTMLElement} [options.root] where `data-tip` elements live (the document body by default)
   * @param {(element: Element) => boolean} [options.skip] elements whose long press means something else (PLACE)
   */
  constructor({ root = document.body, skip = () => false, ...timing } = {}) {
    this.root = root;
    this.skip = skip;
    this.timing = { ...DEFAULTS, ...timing };
    this.bubble = document.createElement('div');
    this.bubble.className = 'tip-bubble';
    this.bubble.setAttribute('role', 'tooltip');
    this.bubble.id = 'tip-bubble';
    this.bubble.hidden = true;
    document.body.append(this.bubble);
    this.target = null;
    this.timer = 0;
    this.hideTimer = 0;
    this.cooling = false;
    this.coolTimer = 0;
    this.press = null;
    this.swallowClick = false;
    this.attach();
  }

  tipOf(event) {
    const element = event.target instanceof Element ? event.target.closest('[data-tip]') : null;
    return element && this.root.contains(element) && !this.skip(element) ? element : null;
  }

  attach() {
    const root = this.root;
    root.addEventListener('pointerover', (event) => {
      if (event.pointerType !== 'mouse') {
        return;
      }
      const element = this.tipOf(event);
      if (!element || element === this.target) {
        return;
      }
      this.cancel();
      const wait = this.cooling ? this.timing.cooldownMs : this.timing.hoverMs;
      this.timer = setTimeout(() => this.show(element), wait);
    });
    root.addEventListener('pointerout', (event) => {
      if (event.pointerType === 'mouse' && this.tipOf(event) && !event.relatedTarget?.closest?.('[data-tip]')) {
        this.hide();
      }
    });
    root.addEventListener('pointerdown', (event) => {
      this.swallowClick = false;
      if (event.pointerType === 'mouse') {
        this.hide();
        return;
      }
      const element = this.tipOf(event);
      if (!element) {
        this.hide();
        return;
      }
      this.cancel();
      this.press = { x: event.clientX, y: event.clientY, id: event.pointerId };
      this.timer = setTimeout(() => {
        this.swallowClick = true;
        this.show(element);
      }, this.timing.pressMs);
    }, true);
    root.addEventListener('pointermove', (event) => {
      if (this.press && event.pointerId === this.press.id
        && Math.hypot(event.clientX - this.press.x, event.clientY - this.press.y) > this.timing.moveTolerancePx) {
        this.press = null;
        this.cancel();
      }
    });
    for (const type of ['pointerup', 'pointercancel']) {
      root.addEventListener(type, (event) => {
        if (!this.press || event.pointerId !== this.press.id) {
          return;
        }
        this.press = null;
        if (this.target) {
          this.hideTimer = setTimeout(() => this.hide(), this.timing.touchLingerMs);
        } else {
          this.cancel();
        }
      });
    }
    // The click after a long press only asked for the tooltip.
    root.addEventListener('click', (event) => {
      if (this.swallowClick) {
        this.swallowClick = false;
        event.preventDefault();
        event.stopPropagation();
      }
    }, true);
    // A long press must not open the touch context menu over a tip.
    root.addEventListener('contextmenu', (event) => {
      if (this.tipOf(event)) {
        event.preventDefault();
      }
    });
    document.addEventListener('keydown', (event) => {
      if (event.key === 'Escape') {
        this.hide();
      }
    });
    window.addEventListener('scroll', () => this.hide(), true);
  }

  cancel() {
    clearTimeout(this.timer);
    clearTimeout(this.hideTimer);
    this.timer = 0;
    this.hideTimer = 0;
  }

  show(element) {
    this.cancel();
    this.target = element;
    this.bubble.textContent = element.dataset.tip;
    this.bubble.hidden = false;
    const box = element.getBoundingClientRect();
    const bubble = this.bubble.getBoundingClientRect();
    const margin = 8;
    let x = box.left + box.width / 2 - bubble.width / 2;
    x = Math.max(margin, Math.min(window.innerWidth - bubble.width - margin, x));
    // Above the element when there is room (a finger covers what is below it), otherwise below.
    let y = box.top - bubble.height - margin;
    const above = y >= margin;
    if (!above) {
      y = box.bottom + margin;
    }
    this.bubble.style.left = `${Math.round(x)}px`;
    this.bubble.style.top = `${Math.round(y)}px`;
    this.bubble.classList.toggle('below', !above);
  }

  hide() {
    this.cancel();
    if (this.target) {
      // A timer, not a clock: UI components never read the time (VIS-02).
      this.cooling = true;
      clearTimeout(this.coolTimer);
      this.coolTimer = setTimeout(() => { this.cooling = false; }, this.timing.cooldownMs);
    }
    this.target = null;
    this.bubble.hidden = true;
  }
}
