// Offline page: retry goes back to the board; a navigation that still fails simply returns here.
import { applyTranslations, setLocale, t } from './i18n.js';

setLocale(new URLSearchParams(location.search).get('lang') || document.documentElement.lang);
applyTranslations(document);
const button = document.getElementById('offline-retry');
const status = document.getElementById('offline-status');

button.addEventListener('click', () => {
  button.disabled = true;
  status.textContent = t('offline.reconnecting');
  location.assign('/?source=offline-retry');
});

window.addEventListener('online', () => {
  status.textContent = t('offline.online');
});

