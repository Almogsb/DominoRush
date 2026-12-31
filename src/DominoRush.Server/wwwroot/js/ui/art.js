// Shared art helpers of the Golden Boardwalk UI: one icon family, decorative illustrations and the
// loading / empty / error state components. Everything returned here is plain DOM built with
// createElement/textContent (no innerHTML), and all illustrations are decorative (aria-hidden).

const ICON_SPRITE = '/images/ui/icons.svg';
const ILLUSTRATION_SPRITE = '/visual/ui/art.svg';
const MERGE_SPRITE = '/visual/ui/merge-items.svg';

const SVG_NS = 'http://www.w3.org/2000/svg';

/** Builds an inline `<svg><use href="..."></svg>` from one of the local sprites. */
export function sprite(spriteUrl, id, className, decorative = true) {
  const svg = document.createElementNS(SVG_NS, 'svg');
  svg.setAttribute('class', className || 'dr-icon');
  if (decorative) {
    svg.setAttribute('aria-hidden', 'true');
    svg.setAttribute('focusable', 'false');
  }
  const use = document.createElementNS(SVG_NS, 'use');
  use.setAttribute('href', `${spriteUrl}#${id}`);
  svg.append(use);
  return svg;
}

/** Semantic icon from the 48 px family. */
export function icon(id, className = 'dr-icon') {
  return sprite(ICON_SPRITE, id, className);
}

/** Decorative illustration (states and ornaments only; it carries no information). */
export function illustration(id, className = 'dr-art') {
  return sprite(ILLUSTRATION_SPRITE, id, className);
}

/** Merge Island item sprite (tiers 1-13). */
export function mergeIcon(id, className = 'merge-sprite') {
  return sprite(MERGE_SPRITE, id, className);
}

function textNode(tag, className, text) {
  const node = document.createElement(tag);
  if (className) {
    node.className = className;
  }
  node.textContent = text || '';
  return node;
}

/** Framed loading state: an illustrated medallion plus a short line, announced as a status. */
export function loadingState(text = 'Loading...', art = 'loading-medallion') {
  const box = document.createElement('div');
  box.className = 'state-box state-loading';
  box.setAttribute('role', 'status');
  box.setAttribute('aria-live', 'polite');
  box.append(illustration(art, 'dr-art state-art is-spinning'), textNode('p', 'state-text', text));
  return box;
}

/** Friendly empty state with a decorative illustration, a title and one explanatory line. */
export function emptyState({ art = 'empty-chest', title = '', text = '' } = {}) {
  const box = document.createElement('div');
  box.className = 'state-box state-empty';
  box.append(illustration(art, 'dr-art state-art'));
  if (title) {
    box.append(textNode('strong', 'state-title', title));
  }
  if (text) {
    box.append(textNode('p', 'state-text', text));
  }
  return box;
}

/** Error state with Rocco, the message and an optional retry button. */
export function errorState(message, { retryLabel = 'Try again', onRetry = null, title = 'Something went wrong' } = {}) {
  const box = document.createElement('div');
  box.className = 'state-box state-error';
  box.setAttribute('role', 'alert');
  box.append(illustration('rocco-error', 'dr-art state-art'));
  if (title) {
    box.append(textNode('strong', 'state-title', title));
  }
  box.append(textNode('p', 'state-text', message || 'Please try again.'));
  if (typeof onRetry === 'function') {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'dr-btn dr-btn-green state-action';
    button.textContent = retryLabel;
    button.addEventListener('click', onRetry);
    box.append(button);
  }
  return box;
}

/** Marks a region busy while an intent is in flight; purely presentational. */
export function setBusy(node, busy) {
  if (!node) {
    return;
  }
  node.classList.toggle('is-busy', Boolean(busy));
  node.setAttribute('aria-busy', String(Boolean(busy)));
}
