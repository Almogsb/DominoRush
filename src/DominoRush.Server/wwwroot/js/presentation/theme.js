// Visual theme: validates and normalizes the presentation configuration (wwwroot/visual/*.json).
// Every value is clamped to a safe range and unknown names are dropped with an issue, so a bad
// theme degrades the look but never breaks the game. The theme only affects pixels and sound.

import { hslHex, isHexColor } from '../shared/color.js';
import { hashString } from '../shared/math.js';
import {
  DECORATION_KINDS, EDGE_DECORATIONS, MATERIAL_FINISHES, MATERIAL_PATTERNS, PARTICLE_SHAPES, QUALITY_TIERS,
  SYMBOL_LAYOUTS, SYMBOL_SHAPES,
} from '../shared/vocabulary.js';

const EFFECT_LISTS = ['idle', 'place', 'power', 'suspense'];
// attackCharge and shieldGain are reserved for the ATTACK and SHIELD cues of a later game config.
const EVENT_LISTS = ['land', 'push', 'comboBonus', 'chainReaction', 'finale', 'reset', 'attackCharge', 'shieldGain'];
const ENVIRONMENT_ID = /^[a-z0-9-]{1,32}$/;
export const DEFAULT_ENVIRONMENT = 'meadow';
// Every section a theme file may carry. A misspelt or removed section is reported, never ignored silently.
const THEME_KEYS = new Set([
  'themeId', 'themeVersion', 'description', 'text', 'environment', 'environments', 'stone', 'camera', 'timing',
  'quality', 'rewardTypes', 'presets', 'events',
]);

// [min, max, default] for every numeric effect parameter a component may read.
const EFFECT_NUMBERS = {
  count: [0, 200, 8],
  lifeMs: [16, 5000, 600],
  size: [0.01, 2, 0.08],
  radius: [0, 5, 0.6],
  speed: [0, 20, 2],
  gravity: [-20, 20, 0],
  drag: [0, 10, 1.2],
  intensity: [0, 3, 1],
  alpha: [0, 1, 0.25],
  zoom: [0.5, 1, 0.85],
  scale: [0.2, 1, 0.5],
  reach: [0, 8, 2],
  length: [0, 6, 1],
  width: [0.005, 1, 0.06],
  rise: [0, 5, 1],
  periodMs: [200, 20000, 1500],
  spread: [0, 360, 360],
  angle: [-180, 360, 90],
};

const DEFAULT_SETTINGS = {
  stone: { width: [0.2, 1, 0.42], height: [0.5, 2, 1], depth: [0.05, 1, 0.3], spacing: [0.3, 2, 0.62] },
  camera: {
    fovDeg: [15, 60, 30], elevationDeg: [0, 35, 8], focusHeight: [0, 2, 0.82], stonePixelSpacing: [24, 160, 64],
    minVisibleStones: [2, 40, 5], maxVisibleStones: [5, 120, 48], minVisibleHeight: [1, 8, 2.6], followAnchor: [0.3, 0.9, 0.66],
    stiffness: [0.5, 30, 5.5], zoomStiffness: [0.5, 30, 4], maxShake: [0, 0.5, 0.12],
  },
  // Building view: the eye stands just behind the newest stone and looks straight along the row,
  // so that stone hides every stone placed before it.
  firstPerson: {
    yawDeg: [0, 90, 90], elevationDeg: [0, 45, 6.2], fovDeg: [25, 75, 40], distance: [0.6, 8, 2.3],
    focusHeight: [0, 2, 0.5], lead: [-2, 4, 0], viewDistance: [6, 80, 26], fogStart: [0.1, 0.95, 0.42],
    handReach: [0, 0.9, 0.45], handSide: [-3, 3, 1], handLift: [0, 2, 0.08],
  },
  timing: {
    placeEntryMs: [0, 2000, 480], revealMs: [0, 3000, 650], pushMs: [0, 1500, 240], finaleMs: [0, 5000, 800],
    resetMs: [0, 3000, 520], rewardIconFlightMs: [100, 3000, 620], suspenseMs: [0, 2000, 360],
    suspenseBudgetMs: [0, 5000, 600], suspenseTimeScale: [0.2, 1, 0.45], focusCooldownMs: [0, 10000, 900],
    // HOLD FOR AUTO on PLACE: the press that latches AUTO and the pace of its PLACEs (UI pacing only).
    autoPlaceHoldMs: [300, 5000, 1000], autoPlaceIntervalMs: [0, 2000, 250],
  },
  quality: {
    maxParticles: [0, 5000, 650], maxOverlayParticles: [0, 2000, 140], maxDevicePixelRatio: [0.5, 3, 1.5],
    effectScale: [0, 1, 0.75], bokeh: [0, 64, 12], faceDetail: [0, 2, 1], maxFlyingIcons: [0, 200, 24], maxPopups: [1, 100, 18],
    // Scenery density: 0 off (Low), 1 reduced, 2 full.
    decorations: [0, 2, 1],
  },
  environment: {
    stars: [0, 200, 0], clouds: [0, 16, 7], vignetteStrength: [0, 1, 0.22], sunAzimuthDeg: [-180, 180, 28],
    sunElevationDeg: [0, 70, 16], ambient: [0.2, 1, 0.5],
    decorDensity: [0, 2, 1], mountainHeight: [0, 3, 1], cloudSpeed: [0, 10, 1],
  },
};

const QUALITY_DEFAULT_FLAGS = { shadows: true };

const FALLBACK_MATERIAL = Object.freeze({
  base: '#c9d6df', light: '#f4f8fb', dark: '#7d8f9c', edge: '#2f3b44', rim: '#ffffff', finish: 'matte', pattern: 'none',
});

const FALLBACK_ENVIRONMENT = Object.freeze({
  skyTop: '#1e90ff', skyMiddle: '#5cc8ff', skyBottom: '#c6f1ff', horizonGlow: '#fff2a8', sun: '#fff7c2',
  cloud: '#ffffff', cloudShade: '#cfe6ff', hillsFar: '#7fd6a8', hillsNear: '#4cc27a', ridge: '#3fae62', ridgeEdge: '#8ee68a',
  floorFar: '#a9ec7a', floorNear: '#55c94e', trackTop: '#f7cf8e', trackTopFar: '#e9b06a', trackSide: '#a8632a',
  trackLine: '#c98a45', trackGlow: '#fff3d6', fog: '#d4f3ff', vignette: '#0f3d7a', shadow: '#1d4f2c', marker: '#2fd8ff',
  starColor: '#fff6d6',
  // Scenery (render/scenery.js): far mountains, a castle silhouette, trees, bushes, rocks and track-side lights.
  mountains: '#8fb6d9', mountainSnow: '#ffffff', silhouette: '#7f9fc4', silhouetteLight: '#ffe08a',
  leaf: '#3fae4a', leafLight: '#9be36b', trunk: '#7a4a24', pine: '#2c8a4c', bush: '#4cbf52', rock: '#a9abb8',
  rockDark: '#6d7080', post: '#8a5a2b', lantern: '#ffe08a', accent: '#ff6fb5',
});

const FALLBACK_DECORATIONS = Object.freeze(['tree', 'pine', 'bush', 'flowers', 'rock']);

const FALLBACK_TEXT = Object.freeze({
  topple: 'TOPPLE!', combo: 'COMBO!', chain: 'CHAIN x{depth}', mystery: 'SURPRISE!', charge: 'CHARGE +{amount}',
});

/** Minimal built-in theme used when the theme file cannot be loaded. */
export const FALLBACK_THEME_SOURCE = Object.freeze({
  themeId: 'fallback',
  themeVersion: 1,
  presets: {
    default: {
      label: 'Stone',
      material: FALLBACK_MATERIAL,
      symbol: { shape: 'dot', color: '#2f3b44', accent: '#f4f8fb', layout: 'double' },
      glow: '#ffffff',
      power: [{ component: 'glow', radius: 0.9, intensity: 0.7, lifeMs: 400 }],
    },
  },
});

function deepFreeze(value) {
  if (value && typeof value === 'object' && !Object.isFrozen(value)) {
    Object.freeze(value);
    for (const key of Object.keys(value)) {
      deepFreeze(value[key]);
    }
  }
  return value;
}

function isObject(value) {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}

/**
 * @param raw parsed theme JSON (untrusted shape)
 * @param knownComponents names registered in the effect system
 * @returns {{ theme: object, issues: string[] }} theme is deeply frozen
 */
export function normalizeTheme(raw, knownComponents) {
  const issues = [];
  const known = new Set(knownComponents);
  const source = isObject(raw) ? raw : (issues.push('theme: not an object; using the built-in fallback'), FALLBACK_THEME_SOURCE);

  const number = (value, [min, max, fallback], path) => {
    if (value === undefined) {
      return fallback;
    }
    if (typeof value !== 'number' || !Number.isFinite(value)) {
      issues.push(`${path}: not a number`);
      return fallback;
    }
    if (value < min || value > max) {
      issues.push(`${path}: ${value} clamped to [${min}, ${max}]`);
      return Math.min(max, Math.max(min, value));
    }
    return value;
  };

  const color = (value, fallback, path) => {
    if (value === undefined) {
      return fallback;
    }
    if (!isHexColor(value)) {
      issues.push(`${path}: not a #rgb or #rrggbb color`);
      return fallback;
    }
    return value;
  };

  const oneOf = (value, allowed, fallback, path) => {
    if (value === undefined) {
      return fallback;
    }
    if (!allowed.includes(value)) {
      issues.push(`${path}: unknown value '${String(value)}'`);
      return fallback;
    }
    return value;
  };

  const colors = (value, fallback, path) => {
    if (value === undefined) {
      return fallback;
    }
    if (!Array.isArray(value) || value.length === 0) {
      issues.push(`${path}: must be a non-empty color list`);
      return fallback;
    }
    const valid = value.slice(0, 8).filter((c) => isHexColor(c));
    if (valid.length !== Math.min(8, value.length)) {
      issues.push(`${path}: invalid colors dropped`);
    }
    return valid.length > 0 ? valid : fallback;
  };

  const section = (input, ranges, path) => {
    const out = {};
    const object = isObject(input) ? input : {};
    for (const [key, range] of Object.entries(ranges)) {
      out[key] = number(object[key], range, `${path}.${key}`);
    }
    return out;
  };

  const effectList = (list, path) => {
    if (list === undefined) {
      return [];
    }
    if (!Array.isArray(list)) {
      issues.push(`${path}: must be a list`);
      return [];
    }
    const result = [];
    list.forEach((entry, index) => {
      const where = `${path}[${index}]`;
      if (!isObject(entry) || typeof entry.component !== 'string') {
        issues.push(`${where}: missing component`);
        return;
      }
      if (!known.has(entry.component)) {
        issues.push(`${where}: unknown component '${entry.component}' dropped`);
        return;
      }
      const spec = { component: entry.component };
      for (const [key, value] of Object.entries(entry)) {
        if (key === 'component') {
          continue;
        }
        if (key in EFFECT_NUMBERS) {
          spec[key] = number(value, EFFECT_NUMBERS[key], `${where}.${key}`);
        } else if (key === 'colors') {
          spec.colors = colors(value, ['#ffffff'], `${where}.colors`);
        } else if (key === 'color') {
          spec.color = color(value, '#ffffff', `${where}.color`);
        } else if (key === 'shape') {
          spec.shape = oneOf(value, PARTICLE_SHAPES, 'circle', `${where}.shape`);
        } else if (key === 'plane') {
          spec.plane = oneOf(value, ['screen', 'floor'], 'screen', `${where}.plane`);
        } else if (key === 'direction') {
          spec.direction = oneOf(value, ['back', 'forward', 'both'], 'back', `${where}.direction`);
        } else if (key === 'additive' || key === 'inward') {
          spec[key] = value === true;
        } else {
          issues.push(`${where}.${key}: unknown parameter ignored`);
        }
      }
      // Universal parameters always exist, so every component can rely on them.
      for (const key of ['lifeMs', 'count', 'size', 'radius']) {
        if (spec[key] === undefined) {
          spec[key] = EFFECT_NUMBERS[key][2];
        }
      }
      result.push(Object.freeze(spec));
    });
    return result;
  };

  const preset = (input, path, fallback) => {
    const object = isObject(input) ? input : {};
    const material = isObject(object.material) ? object.material : {};
    const symbol = isObject(object.symbol) ? object.symbol : {};
    const base = fallback ? fallback.material : FALLBACK_MATERIAL;
    const out = {
      label: typeof object.label === 'string' ? object.label.slice(0, 40) : (fallback ? fallback.label : 'Stone'),
      material: {
        base: color(material.base, base.base, `${path}.material.base`),
        light: color(material.light, base.light, `${path}.material.light`),
        dark: color(material.dark, base.dark, `${path}.material.dark`),
        edge: color(material.edge, base.edge, `${path}.material.edge`),
        rim: color(material.rim, base.rim, `${path}.material.rim`),
        finish: oneOf(material.finish, MATERIAL_FINISHES, base.finish, `${path}.material.finish`),
        pattern: oneOf(material.pattern, MATERIAL_PATTERNS, base.pattern, `${path}.material.pattern`),
      },
      symbol: {
        shape: oneOf(symbol.shape, SYMBOL_SHAPES, fallback ? fallback.symbol.shape : 'dot', `${path}.symbol.shape`),
        color: color(symbol.color, fallback ? fallback.symbol.color : '#2f3b44', `${path}.symbol.color`),
        accent: color(symbol.accent, fallback ? fallback.symbol.accent : '#f4f8fb', `${path}.symbol.accent`),
        layout: oneOf(symbol.layout, SYMBOL_LAYOUTS, fallback ? fallback.symbol.layout : 'double', `${path}.symbol.layout`),
      },
      glow: color(object.glow, fallback ? fallback.glow : '#ffffff', `${path}.glow`),
      highlight: object.highlight === true,
    };
    for (const list of EFFECT_LISTS) {
      out[list] = effectList(object[list], `${path}.${list}`);
    }
    return out;
  };

  const normalizeEnvironment = (envSource, path) => {
    const environment = {};
    for (const [key, fallback] of Object.entries(FALLBACK_ENVIRONMENT)) {
      environment[key] = color(envSource[key], fallback, `${path}.${key}`);
    }
    environment.bokehColors = colors(envSource.bokehColors, ['#ffd166', '#c77dff', '#4cc9f0'], `${path}.bokehColors`);
    environment.flowerColors = colors(envSource.flowerColors, ['#ff6fb5', '#ffd166', '#ffffff', '#b388ff'], `${path}.flowerColors`);
    Object.assign(environment, section(envSource, DEFAULT_SETTINGS.environment, path));
    let kinds = FALLBACK_DECORATIONS;
    if (envSource.decorations !== undefined) {
      if (Array.isArray(envSource.decorations)) {
        kinds = envSource.decorations.filter((k) => DECORATION_KINDS.includes(k)).slice(0, 8);
        if (kinds.length !== Math.min(8, envSource.decorations.length)) {
          issues.push(`${path}.decorations: unknown kinds dropped`);
        }
      } else {
        issues.push(`${path}.decorations: must be a list`);
      }
    }
    environment.decorations = kinds;
    environment.edge = oneOf(envSource.edge, EDGE_DECORATIONS, 'lantern', `${path}.edge`);
    environment.castle = typeof envSource.castle === 'boolean' ? envSource.castle : true;
    environment.label = typeof envSource.label === 'string' ? envSource.label.slice(0, 40) : '';
    return environment;
  };

  const envSource = isObject(source.environment) ? source.environment : {};
  const environment = normalizeEnvironment(envSource, 'environment');
  // Named environments inherit every key they do not set from the base environment (the meadow).
  const environments = { [DEFAULT_ENVIRONMENT]: environment };
  const namedSource = isObject(source.environments) ? source.environments : {};
  for (const [id, value] of Object.entries(namedSource)) {
    if (!ENVIRONMENT_ID.test(id) || !isObject(value)) {
      issues.push(`environments.${id}: not a valid environment and ignored`);
      continue;
    }
    environments[id] = id === DEFAULT_ENVIRONMENT && Object.keys(value).every((k) => k === 'label')
      ? { ...environment, label: typeof value.label === 'string' ? value.label.slice(0, 40) : '' }
      : normalizeEnvironment({ ...envSource, ...value }, `environments.${id}`);
  }

  const cameraSource = isObject(source.camera) ? source.camera : {};
  const firstPersonSource = isObject(cameraSource.firstPerson) ? cameraSource.firstPerson : {};
  const camera = {
    ...section(cameraSource, DEFAULT_SETTINGS.camera, 'camera'),
    firstPerson: {
      enabled: typeof firstPersonSource.enabled === 'boolean' ? firstPersonSource.enabled : true,
      ...section(firstPersonSource, DEFAULT_SETTINGS.firstPerson, 'camera.firstPerson'),
    },
  };

  const quality = {};
  const qualitySource = isObject(source.quality) ? source.quality : {};
  for (const tier of QUALITY_TIERS) {
    const tierSource = isObject(qualitySource[tier]) ? qualitySource[tier] : {};
    if (!isObject(qualitySource[tier]) && source !== FALLBACK_THEME_SOURCE) {
      issues.push(`quality.${tier}: missing; defaults used`);
    }
    quality[tier] = {
      ...section(tierSource, DEFAULT_SETTINGS.quality, `quality.${tier}`),
      shadows: typeof tierSource.shadows === 'boolean' ? tierSource.shadows : QUALITY_DEFAULT_FLAGS.shadows,
    };
  }

  const rewardTypes = {};
  const rewardSource = isObject(source.rewardTypes) ? source.rewardTypes : {};
  for (const [type, value] of Object.entries({ default: { icon: 'star', color: '#ffffff' }, ...rewardSource })) {
    const object = isObject(value) ? value : {};
    rewardTypes[type] = {
      icon: oneOf(object.icon, SYMBOL_SHAPES, 'star', `rewardTypes.${type}.icon`),
      color: color(object.color, '#ffffff', `rewardTypes.${type}.color`),
    };
  }

  const presetSource = isObject(source.presets) ? source.presets : {};
  const defaultPreset = preset(presetSource.default ?? FALLBACK_THEME_SOURCE.presets.default, 'presets.default', null);
  if (!isObject(presetSource.default)) {
    issues.push('presets.default: missing; built-in default used');
  }
  const presets = { default: defaultPreset };
  for (const [token, value] of Object.entries(presetSource)) {
    if (token === 'default') {
      continue;
    }
    if (!/^stone-[a-z0-9-]{1,32}$/.test(token)) {
      issues.push(`presets.${token}: not a visual token (stone-*) and ignored`);
      continue;
    }
    presets[token] = preset(value, `presets.${token}`, defaultPreset);
  }

  const events = {};
  const eventSource = isObject(source.events) ? source.events : {};
  for (const name of EVENT_LISTS) {
    events[name] = effectList(eventSource[name], `events.${name}`);
  }

  const textSource = isObject(source.text) ? source.text : {};
  const text = {};
  for (const [key, fallback] of Object.entries(FALLBACK_TEXT)) {
    text[key] = typeof textSource[key] === 'string' && textSource[key].length <= 40 ? textSource[key] : fallback;
  }
  for (const key of Object.keys(textSource)) {
    if (!(key in FALLBACK_TEXT)) {
      issues.push(`text.${key}: unknown key ignored`);
    }
  }

  // Dead configuration is a defect, not a harmless extra: a misspelt section silently changes nothing.
  for (const key of Object.keys(source)) {
    if (!THEME_KEYS.has(key)) {
      issues.push(`${key}: unknown theme section ignored`);
    }
  }

  const theme = {
    themeId: typeof source.themeId === 'string' ? source.themeId.slice(0, 40) : 'unnamed',
    themeVersion: Number.isInteger(source.themeVersion) ? source.themeVersion : 1,
    text,
    environment,
    environments,
    stone: section(source.stone, DEFAULT_SETTINGS.stone, 'stone'),
    camera,
    timing: section(source.timing, DEFAULT_SETTINGS.timing, 'timing'),
    quality,
    rewardTypes,
    presets,
    events,
  };
  if (theme.camera.maxVisibleStones < theme.camera.minVisibleStones) {
    issues.push('camera.maxVisibleStones: below minVisibleStones; raised');
    theme.camera.maxVisibleStones = theme.camera.minVisibleStones;
  }
  if (theme.stone.spacing <= theme.stone.width) {
    issues.push('stone.spacing: must exceed stone.width; widened');
    theme.stone.spacing = theme.stone.width * 1.4;
  }
  return { theme: deepFreeze(theme), issues: Object.freeze(issues) };
}

const derived = new Map();

/**
 * Visual preset for a stone. Unknown tokens (a stone type added to the game config before the theme)
 * get the default preset tinted with a stable hue, so different types stay distinguishable.
 */
export function presetFor(theme, visualToken, isMystery = false) {
  const found = theme.presets[visualToken];
  if (found) {
    return found;
  }
  const key = `${theme.themeId}|${visualToken}|${isMystery}`;
  let preset = derived.get(key);
  if (!preset) {
    const h = hashString(String(visualToken)) % 360;
    const base = theme.presets.default;
    preset = deepFreeze({
      ...base,
      label: String(visualToken).replace(/^stone-/, ''),
      derived: true,
      material: {
        ...base.material,
        base: hslHex(h, 62, 58),
        light: hslHex(h, 80, 86),
        dark: hslHex(h, 55, 34),
        edge: hslHex(h, 50, 16),
      },
      glow: hslHex(h, 90, 70),
      symbol: { ...base.symbol, shape: isMystery ? 'question' : base.symbol.shape },
    });
    derived.set(key, preset);
  }
  return preset;
}

export function rewardStyle(theme, rewardType) {
  return theme.rewardTypes[rewardType] ?? theme.rewardTypes.default;
}

