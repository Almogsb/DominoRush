// Full-screen pages of the endless line (Tower, Raid, Settings). They replace the game view instead of floating over it.

export function lineEl(tag, className, content) {
  const node = document.createElement(tag);
  if (className) {
    node.className = className;
  }
  if (content !== undefined && content !== null) {
    if (Array.isArray(content)) {
      node.append(...content.filter(Boolean));
    } else if (content instanceof Node) {
      node.append(content);
    } else {
      node.textContent = String(content);
    }
  }
  return node;
}

export function createLinePage({ root, title, actions, body, back, stage, onHidden }) {
  let closeHandler = null;
  let returnFocus = null;

  function setInert(value) {
    if (!stage) return;
    stage.classList.toggle('page-open', value);
    if ('inert' in stage) {
      stage.inert = value;
    }
  }

  function open({ heading, className = '', onClose = null }) {
    returnFocus = document.activeElement;
    closeHandler = onClose;
    title.textContent = heading;
    actions.replaceChildren();
    body.replaceChildren();
    root.className = `line-page ${className}`.trim();
    root.hidden = false;
    setInert(true);
    back.focus({ preventScroll: true });
  }

  function close() {
    if (root.hidden) return;
    const handler = closeHandler;
    closeHandler = null;
    root.hidden = true;
    actions.replaceChildren();
    body.replaceChildren();
    root.className = 'line-page';
    setInert(false);
    if (handler) handler();
    if (onHidden) onHidden();
    if (returnFocus && returnFocus.isConnected && typeof returnFocus.focus === 'function') {
      returnFocus.focus({ preventScroll: true });
    }
    returnFocus = null;
  }

  const isOpen = () => !root.hidden;

  if (back) {
    back.addEventListener('click', close);
  }
  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape' && !root.hidden) {
      event.preventDefault();
      close();
    }
  });

  return {
    open,
    close,
    isOpen,
    setTitle: (heading) => { title.textContent = heading; },
    getActions: () => actions,
    getBody: () => body,
    getRoot: () => root,
  };
}
