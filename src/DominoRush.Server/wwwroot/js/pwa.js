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

/** The install prompt is offered once per tab; the browser decides whether it may be shown at all. */
export function offerInstall() {
  if (standalone || new URLSearchParams(location.search).get('source') === 'screenshot') {
    return;
  }

  let deferred = null;
  window.addEventListener('beforeinstallprompt', (event) => {
    event.preventDefault();
    deferred = event;
    toast('Install Domino Rush for one-tap play.', 'Install', async () => {
      if (!deferred) {
        return;
      }
      deferred.prompt();
      await deferred.userChoice;
      deferred = null;
    });
  });
}



