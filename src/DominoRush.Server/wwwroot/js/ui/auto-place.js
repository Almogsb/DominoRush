// HOLD FOR AUTO on the PLACE button. Holding the button (pointer, or Space/Enter) for `holdMs` latches AUTO mode:
// it keeps sending ordinary PLACE intents, one at a time, until the player presses the button again, presses anywhere
// else on the page, presses Escape, or the app says to stop (no turns, full sequence, a failed PLACE, a TOPPLE, ...).
// Every stone is still one server PLACE with its own idempotency key; this component only decides when to ask for the
// next one. It never overlaps requests: the next PLACE waits for both the previous answer and the pace timer.

export class AutoPlace {
  /**
   * @param {object} options
   * @param {HTMLButtonElement} options.button
   * @param {number} options.holdMs press length that latches AUTO
   * @param {number} options.intervalMs pace between the starts of consecutive PLACEs
   * @param {() => (string|null)} options.stopReason null while AUTO may place the next stone
   * @param {() => Promise<unknown>} options.place sends one PLACE; resolves when its answer is applied
   * @param {(active: boolean, reason: (string|null)) => void} [options.onChange]
   * @param {(fn: () => void, ms: number) => unknown} [options.schedule]
   * @param {(handle: unknown) => void} [options.cancel]
   * @param {EventTarget} [options.root] where a press outside the button stops AUTO (the document by default)
   */
  constructor({ button, holdMs, intervalMs, stopReason, place, onChange = () => {}, schedule, cancel, root }) {
    this.button = button;
    this.root = root || (typeof document !== 'undefined' ? document : null);
    this.holdMs = Math.max(0, holdMs);
    this.intervalMs = Math.max(0, intervalMs);
    this.stopReason = stopReason;
    this.place = place;
    this.onChange = onChange;
    this.schedule = schedule || ((fn, ms) => setTimeout(fn, ms));
    this.cancel = cancel || ((handle) => clearTimeout(handle));
    this.active = false;
    this.holdTimer = null;
    this.paceTimer = null;
    this.suppressClick = false;
    // Each AUTO run has its own generation, so a PLACE answer from a stopped run never starts another stone.
    this.generation = 0;
    this.button.style.setProperty('--hold-ms', `${this.holdMs}ms`);
    this.attach();
  }

  get holding() {
    return this.holdTimer !== null;
  }

  /** True once for the click that a hold or a STOP press already handled; the app's click handler then does nothing. */
  consumeClick() {
    const consumed = this.suppressClick;
    this.suppressClick = false;
    return consumed;
  }

  attach() {
    const b = this.button;
    b.addEventListener('pointerdown', (event) => {
      if (event.button !== 0 || b.disabled) {
        return;
      }
      // Every click follows its own pointerdown or keydown, so a flag left by an earlier press never eats it.
      this.suppressClick = false;
      if (this.active) {
        this.suppressClick = true;
        this.stop('stopped');
        return;
      }
      if (b.setPointerCapture && event.pointerId !== undefined) {
        try {
          b.setPointerCapture(event.pointerId);
        } catch {
          // Synthetic events have no capturable pointer; the hold still works.
        }
      }
      this.beginHold(true);
    });
    for (const type of ['pointerup', 'pointercancel', 'lostpointercapture']) {
      b.addEventListener(type, () => this.endHold());
    }
    // A long press must not open the touch context menu or a text selection.
    b.addEventListener('contextmenu', (event) => event.preventDefault());
    b.addEventListener('keydown', (event) => {
      if (event.key !== ' ' && event.key !== 'Enter') {
        return;
      }
      if (this.active) {
        event.preventDefault();
        if (!event.repeat) {
          // Space would still click on keyup.
          this.suppressClick = true;
          this.stop('stopped');
        }
        return;
      }
      if (event.repeat) {
        // Key repeat would fire a click per repeat; the hold timer decides instead.
        event.preventDefault();
        return;
      }
      this.suppressClick = false;
      // Enter clicks on keydown (that click places one stone); Space clicks on keyup, after a latch.
      this.beginHold(event.key === ' ');
    });
    b.addEventListener('keyup', (event) => {
      if (event.key === ' ' || event.key === 'Enter') {
        this.endHold();
      }
    });
    if (this.root) {
      // Capture phase: the press stops AUTO before whatever it touched reacts, so nothing is placed after it.
      this.root.addEventListener('pointerdown', (event) => {
        if (this.active && !b.contains(event.target)) {
          this.stop('tap');
        }
      }, true);
      this.root.addEventListener('keydown', (event) => {
        if (this.active && event.key === 'Escape') {
          this.stop('stopped');
        }
      }, true);
    }
  }

  /** @param {boolean} releaseClicks the release of this press fires a click that must not place an extra stone */
  beginHold(releaseClicks = true) {
    this.endHold();
    this.button.classList.add('hold-charging');
    this.holdTimer = this.schedule(() => {
      this.holdTimer = null;
      this.button.classList.remove('hold-charging');
      this.suppressClick = releaseClicks;
      this.start();
    }, this.holdMs);
  }

  endHold() {
    if (this.holdTimer !== null) {
      this.cancel(this.holdTimer);
      this.holdTimer = null;
    }
    this.button.classList.remove('hold-charging');
  }

  start() {
    if (this.active) {
      return;
    }
    const reason = this.stopReason();
    if (reason) {
      this.suppressClick = false;
      this.onChange(false, reason);
      return;
    }
    this.active = true;
    this.generation += 1;
    this.button.classList.add('auto-on');
    this.onChange(true, null);
    this.step(this.generation);
  }

  /** Ends AUTO mode; `reason` is reported to the app (for example 'stopped', 'topple', 'no-turns'). */
  stop(reason = 'stopped') {
    this.endHold();
    if (!this.active) {
      return;
    }
    this.active = false;
    this.generation += 1;
    if (this.paceTimer !== null) {
      this.cancel(this.paceTimer);
      this.paceTimer = null;
    }
    this.button.classList.remove('auto-on');
    this.onChange(false, reason);
  }

  step(generation) {
    if (!this.active || generation !== this.generation) {
      return;
    }
    const reason = this.stopReason();
    if (reason) {
      this.stop(reason);
      return;
    }
    let paced = false;
    let answered = false;
    const next = () => {
      if (paced && answered) {
        this.step(generation);
      }
    };
    this.paceTimer = this.schedule(() => {
      this.paceTimer = null;
      paced = true;
      next();
    }, this.intervalMs);
    const answer = () => {
      answered = true;
      next();
    };
    let pending = null;
    try {
      pending = this.place();
    } catch {
      // The app reports the failure; stopReason() sees it on the next step.
    }
    if (pending && typeof pending.then === 'function') {
      pending.then(answer, answer);
    } else {
      answer();
    }
  }
}
