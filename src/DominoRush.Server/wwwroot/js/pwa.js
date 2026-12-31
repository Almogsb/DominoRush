// PWA glue: standalone detection, service-worker registration, the update toast and the install prompt.
// Everything here is presentation only: it never touches game state or sends intents.

const standalone =
  window.matchMedia('(display-mode: standalone)').matches || window.matchMedia('(display-mode: minimal-ui)').matches;
document.documentElement.dataset.displayMode = standalone ? 'standalone' : 'browser';

function toastStack() {
  return document.getElementById('toast-stack');
}

function toast(message, actionLabel, action) {
  const stack = toastStack();
  if (!stack) {
    return null;
  }

  const item = document.createElement('div');
  item.className = 'toast toast-info pwa-toast';
  const text = document.createElement('span');
  text.textContent = message;
  item.append(text);
  if (actionLabel && action) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'toast-action';
    button.textContent = actionLabel;
    button.addEventListener('click', () => {
      item.remove();
      action();
    });
    item.append(button);
  }
  stack.append(item);
  return item;
}

function offerUpdate(registration) {
  if (!registration.waiting) {
    return;
  }

  toast('A new version of Domino Rush is ready.', 'Reload', () => {
    let reloading = false;
    navigator.serviceWorker.addEventListener('controllerchange', () => {
      if (!reloading) {
        reloading = true;
        location.reload();
      }
    });
    registration.waiting.postMessage({ type: 'SKIP_WAITING' });
    // A worker that is already gone (another tab took the update) still reloads this one.
    setTimeout(() => {
      if (!reloading) {
        reloading = true;
        location.reload();
      }
    }, 4000);
  });
}

function watchInstalling(registration) {
  const worker = registration.installing;
  if (!worker) {
    return;
  }

  worker.addEventListener('statechange', () => {
    if (worker.state === 'installed' && navigator.serviceWorker.controller) {
      offerUpdate(registration);
    }
  });
}

/** Registers the shell worker; a browser without support simply plays online. */
export function registerPwa() {
  if (!('serviceWorker' in navigator) || location.protocol === 'file:') {
    return;
  }

  window.addEventListener('load', async () => {
    try {
      const registration = await navigator.serviceWorker.register('/sw.js', {
        scope: '/',
        updateViaCache: 'none',
      });
      if (registration.waiting) {
        offerUpdate(registration);
      }
      registration.addEventListener('updatefound', () => watchInstalling(registration));
    } catch (error) {
      // The game works without the shell; never surface an install failure as a game error.
      console.warn('Offline shell unavailable.', error);
    }
  });
}

// A dismissed install offer stays dismissed, so it does not nag on every visit. The browser's own
// install entry point still works for a player who changes their mind later.
const INSTALL_DISMISSED_KEY = 'dominoRush.pwa.installDismissed.v1';

function installDismissed() {
  try {
    return localStorage.getItem(INSTALL_DISMISSED_KEY) === '1';
  } catch {
    return false;
  }
}

function rememberInstallDismissed() {
  try {
    localStorage.setItem(INSTALL_DISMISSED_KEY, '1');
  } catch {
    // Private modes may refuse storage; the offer is still closed for this page.
  }
}

function addDismiss(item, onDismiss) {
  const button = document.createElement('button');
  button.type = 'button';
  button.className = 'toast-dismiss';
  button.textContent = '\u00d7';
  button.setAttribute('aria-label', 'Dismiss');
  button.title = 'Dismiss';
  button.addEventListener('click', () => {
    item.remove();
    onDismiss();
  });
  item.append(button);
}

/** The install prompt is offered once per tab; the browser decides whether it may be shown at all. */
export function offerInstall() {
  if (standalone || installDismissed() || new URLSearchParams(location.search).get('source') === 'screenshot') {
    return;
  }

  let deferred = null;
  window.addEventListener('beforeinstallprompt', (event) => {
    if (installDismissed()) {
      return;
    }
    event.preventDefault();
    deferred = event;
    const item = toast('Install Domino Rush for one-tap play.', 'Install', async () => {
      if (!deferred) {
        return;
      }
      deferred.prompt();
      await deferred.userChoice;
      deferred = null;
    });
    if (item) {
      addDismiss(item, () => {
        deferred = null;
        rememberInstallDismissed();
      });
    }
  });
}



