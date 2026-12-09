// Sheets of the left rail (portrait layout): each rail button with data-panel="<section id>" opens that panel in one
// shared sheet over the game, the way the feature screens open. Only the sheet's content scrolls; the game screen
// itself never does. Escape, the close button and a tap outside the sheet close it, and focus returns to the rail.

export class PanelSheets {
  /**
   * @param {object} options
   * @param {HTMLElement} options.layer the overlay that holds the sheet
   * @param {HTMLElement} options.title the sheet's title element
   * @param {HTMLButtonElement} options.closeButton
   * @param {HTMLElement} options.rail the container of the rail buttons
   * @param {(id: string) => void} [options.onOpen] runs before a panel shows
   */
  constructor({ layer, title, closeButton, rail, onOpen = () => {} }) {
    this.layer = layer;
    this.title = title;
    this.closeButton = closeButton;
    this.rail = rail;
    this.onOpen = onOpen;
    this.openId = null;
    this.returnFocus = null;
    rail.addEventListener('click', (event) => {
      const button = event.target.closest('button[data-panel]');
      if (button && !button.disabled && !button.hidden) {
        this.open(button.dataset.panel, button);
      }
    });
    closeButton.addEventListener('click', () => this.close());
    layer.addEventListener('click', (event) => {
      if (event.target === layer) {
        this.close();
      }
    });
    document.addEventListener('keydown', (event) => {
      if (event.key === 'Escape' && this.openId) {
        event.preventDefault();
        this.close();
      }
    });
  }

  get isOpen() {
    return this.openId !== null;
  }

  panels() {
    return Array.from(this.layer.querySelectorAll('.panel-screen'));
  }

  open(id, opener = document.activeElement) {
    const panel = this.panels().find((p) => p.id === id);
    if (!panel) {
      return;
    }
    this.onOpen(id);
    if (!this.openId) {
      this.returnFocus = opener;
    }
    this.openId = id;
    for (const other of this.panels()) {
      other.hidden = other !== panel;
    }
    for (const button of this.rail.querySelectorAll('button[data-panel]')) {
      button.classList.toggle('active', button.dataset.panel === id);
    }
    this.title.textContent = panel.dataset.title || '';
    this.layer.hidden = false;
    this.closeButton.focus();
  }

  close() {
    if (!this.openId) {
      return;
    }
    this.openId = null;
    this.layer.hidden = true;
    for (const button of this.rail.querySelectorAll('button[data-panel]')) {
      button.classList.remove('active');
    }
    const target = this.returnFocus;
    this.returnFocus = null;
    if (target && typeof target.focus === 'function' && !target.hidden && !target.disabled) {
      target.focus();
    }
  }
}
