// Local OFL fonts (Lilita One for display, Sniglet for body) registered through the FontFace API.
// CSS @font-face is intentionally not used: the URL scan forbids remote font sources and the CSP
// keeps font-src 'self'. Loading is best-effort: a timeout or a blocked file falls back silently to
// the system stack that the --dr-font-* tokens already list, so text is readable from the first frame.

export const FONT_FILES = [
  { family: 'Lilita One', file: 'LilitaOne-Regular.ttf', weight: '400' },
  { family: 'Sniglet', file: 'Sniglet-Regular.ttf', weight: '400' },
  { family: 'Sniglet', file: 'Sniglet-ExtraBold.ttf', weight: '800' },
];

const FONT_BASE = '/visual/fonts/';
const LOAD_TIMEOUT_MS = 1200;

let pending = null;

function describe(entry) {
  return `url("${FONT_BASE}${entry.file}") format("truetype")`;
}

/** Loads every local face once; resolves true when all were added, false on timeout or failure. */
export function loadFonts(timeoutMs = LOAD_TIMEOUT_MS) {
  if (typeof document === 'undefined' || typeof FontFace === 'undefined' || !document.fonts) {
    return Promise.resolve(false);
  }
  if (pending) {
    return pending;
  }
  const faces = FONT_FILES.map((entry) => new FontFace(entry.family, describe(entry), {
    weight: entry.weight,
    style: 'normal',
    display: 'swap',
  }));
  const loading = Promise.all(faces.map((face) => face.load())).then((loaded) => {
    for (const face of loaded) {
      document.fonts.add(face);
    }
    return true;
  }).catch(() => false);
  const timeout = new Promise((resolve) => {
    setTimeout(() => resolve(false), timeoutMs);
  });
  pending = Promise.race([loading, timeout]);
  return pending;
}
