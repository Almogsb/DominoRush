// PWA-05: the offline shell gate. Loads the real game in Edge, waits for the service worker to cache the
// shell, then takes the browser offline and reloads inside the same session. The worker must serve the
// cached board with no server request; the process is closed before the throwaway server is stopped.
//
//   node tools\web\offline-drill.mjs http://127.0.0.1:PORT/ <profile-dir>
import { chromium } from 'playwright-core';

const [url, profile] = process.argv.slice(2);
if (!url || !profile) {
  console.error('usage: offline-drill.mjs <url> <profile>');
  process.exit(2);
}

const context = await chromium.launchPersistentContext(profile, {
  channel: 'msedge',
  headless: true,
  args: ['--no-proxy-server', '--disable-background-networking'],
});

try {
  const page = await context.newPage();
  await page.goto(url, { waitUntil: 'load', timeout: 30000 });
  await page.waitForSelector('#place-button', { timeout: 20000 });

  const ready = await page.evaluate(async () => {
    const registration = await navigator.serviceWorker.ready;
    return Boolean(registration.active || registration.waiting || registration.installing);
  });
  if (!ready) {
    throw new Error('the service worker did not become ready');
  }

  const cached = await page.evaluate(async () => {
    for (const name of await caches.keys()) {
      const cache = await caches.open(name);
      if (await cache.match('/index.html')) {
        return true;
      }
    }
    return false;
  });
  if (!cached) {
    throw new Error('the shell was not cached before going offline');
  }

  await context.setOffline(true);
  await page.reload({ waitUntil: 'domcontentloaded', timeout: 30000 });
  await page.waitForSelector('#place-button', { timeout: 20000 });
  const title = await page.title();
  if (title !== 'Domino Rush') {
    throw new Error(`the offline page title was '${title}'`);
  }

  console.log('PASS  the board reloaded from the service-worker cache with the browser offline.');
} catch (error) {
  console.error(`FAIL  offline shell: ${error.message}`);
  process.exitCode = 1;
} finally {
  await context.close();
}
