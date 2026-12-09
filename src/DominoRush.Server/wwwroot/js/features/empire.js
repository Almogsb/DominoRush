// Domino Empire (continuation spec 8.2, 9): a canvas-drawn Empire that grows with every building level, and build cards.
// The server decides costs, levels, unlocks and prestige; this screen only draws the committed EmpireView.
import { el, formatNumber } from './registry.js';
import { drawEmpire } from './empire-scene.js';

const reducedMotion = () => typeof matchMedia === 'function' && matchMedia('(prefers-reduced-motion: reduce)').matches;

const LAYER_NAMES = { base: 'Base', towers: 'Towers', statues: 'Statues', effects: 'Effects' };

// One animation loop per mounted screen; it runs only while the screen is open and motion is allowed.
const scenes = new WeakMap();

function sceneOf(container) {
  let scene = scenes.get(container);
  if (!scene) {
    scene = { view: null, frame: 0, running: false, start: 0 };
    scenes.set(container, scene);
  }
  return scene;
}

function paint(container, t) {
  const scene = sceneOf(container);
  const canvas = container.querySelector('.empire-canvas');
  if (!canvas || !scene.view) {
    return;
  }
  const width = Math.max(280, canvas.clientWidth || 640);
  const height = Math.round(Math.min(380, Math.max(220, width * 0.42)));
  const ratio = Math.min(2, globalThis.devicePixelRatio || 1);
  if (canvas.width !== Math.round(width * ratio) || canvas.height !== Math.round(height * ratio)) {
    canvas.width = Math.round(width * ratio);
    canvas.height = Math.round(height * ratio);
    canvas.style.height = `${height}px`;
  }
  const ctx = canvas.getContext('2d');
  ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
  drawEmpire(ctx, width, height, scene.view, t);
}

function startLoop(container) {
  const scene = sceneOf(container);
  if (scene.running || reducedMotion()) {
    paint(container, 0);
    return;
  }
  scene.running = true;
  const step = (now) => {
    if (!scene.running) {
      return;
    }
    if (!scene.start) {
      scene.start = now;
    }
    paint(container, (now - scene.start) / 1000);
    scene.frame = requestAnimationFrame(step);
  };
  scene.frame = requestAnimationFrame(step);
}

function stopLoop(container) {
  const scene = sceneOf(container);
  scene.running = false;
  cancelAnimationFrame(scene.frame);
}

function describeScene(view) {
  const built = view.buildings.filter((b) => b.inTier && b.level > 0);
  const parts = built.map((b) => `${b.displayName} level ${b.level}`);
  return `${view.tierName}, ${view.world.displayName}: ${parts.length ? parts.join(', ') : 'nothing built yet'}.`;
}

function pips(level, max) {
  if (max > 12) {
    return el('span', { class: 'empire-level-text', text: `Lv ${level} / ${max}` });
  }
  const row = el('span', { class: 'level-pips', role: 'img', 'aria-label': `Level ${level} of ${max}` });
  for (let i = 0; i < max; i++) {
    row.append(el('span', { class: i < level ? 'pip pip-on' : 'pip' }));
  }
  return row;
}

function buildCard(building, host) {
  const card = el('div', { class: `empire-card card-paper${building.inTier ? '' : ' empire-card-locked'}`, 'data-building': building.id }, [
    el('div', { class: 'empire-card-head' }, [
      el('strong', { class: 'empire-card-name', text: building.displayName }),
      pips(building.level, building.maxLevel),
    ]),
    el('div', { class: 'empire-layers' }, building.layers.length
      ? building.layers.map((layer) => el('span', { class: 'empire-chip', text: LAYER_NAMES[layer] || layer }))
      : [el('span', { class: 'empire-chip empire-chip-empty', text: 'Empty plot' })]),
  ]);
  if (building.unlockText) {
    card.append(el('p', { class: `empire-unlock${building.unlockActive ? ' empire-unlock-on' : ''}`, text: building.unlockActive ? `Active: ${building.unlockText}` : building.unlockText }));
  }
  if (!building.inTier) {
    card.append(el('p', { class: 'feature-note', text: 'Opens in a later Empire tier.' }));
    return card;
  }
  if (building.nextCost === null || building.nextCost === undefined) {
    card.append(el('p', { class: 'empire-done', text: 'Tier level reached' }));
    return card;
  }
  const button = el('button', {
    type: 'button',
    class: 'primary small',
    disabled: !building.affordable,
    'aria-label': `Build ${building.displayName} level ${building.level + 1} for ${formatNumber(building.nextCost)} Coins`,
  }, [el('span', { class: 'coin-token', 'aria-hidden': 'true' }), ` ${formatNumber(building.nextCost)}`]);
  button.addEventListener('click', async () => {
    button.disabled = true;
    try {
      const result = await host.intent('/api/v1/empire/build', { buildingId: building.id });
      host.toast(result.prestiged
        ? `${result.empire.tierName} unlocked: welcome to ${result.empire.world.displayName}!`
        : `${building.displayName} reached level ${result.level}.`, 'success');
    } catch (error) {
      host.toast(error.message, 'error');
      button.disabled = false;
    }
  });
  card.append(el('div', { class: 'empire-card-foot' }, [button]));
  return card;
}

export default {
  id: 'empire',
  title: 'Empire',
  available: (boot) => Boolean(boot.meta && boot.meta.empire),

  badge(boot) {
    const empire = boot.meta.empire;
    const affordable = empire.buildings.filter((b) => b.affordable).length;
    return affordable > 0 ? affordable : null;
  },

  mount(container) {
    container.append(
      el('div', { class: 'empire-head' }, [
        el('h3', { class: 'empire-ribbon' }),
        el('div', { class: 'empire-facts' }),
      ]),
      el('canvas', { class: 'empire-canvas', role: 'img' }),
      el('p', { class: 'empire-next feature-note' }),
      el('div', { class: 'empire-grid' }),
    );
  },

  update(container, boot, host) {
    const view = boot.meta.empire;
    const scene = sceneOf(container);
    scene.view = view;
    const inTier = view.buildings.filter((b) => b.inTier);
    const done = inTier.filter((b) => b.level >= view.world.levelCap).length;
    container.querySelector('.empire-ribbon').textContent = `${view.tierName} · ${view.world.displayName}`;
    container.querySelector('.empire-facts').replaceChildren(...[
      el('span', { class: 'empire-pill', text: `Prestige ${formatNumber(view.totalLevels)}` }),
      el('span', { class: 'empire-pill', text: `${done} / ${inTier.length} at level ${view.world.levelCap}` }),
      view.world.generated ? el('span', { class: 'empire-pill empire-pill-generated', text: 'Procedural world' }) : null,
    ].filter(Boolean));
    container.querySelector('.empire-canvas').setAttribute('aria-label', describeScene(view));
    container.querySelector('.empire-next').textContent = view.complete
      ? 'Every world is complete. Your Empire is legendary!'
      : view.nextWorld
        ? `Complete every building to reach the next tier: ${view.nextWorld.displayName} (level cap ${view.nextWorld.levelCap}). Levels are kept.`
        : 'Complete every building of this tier.';

    const focused = document.activeElement && document.activeElement.closest && document.activeElement.closest('[data-building]');
    const focusId = focused ? focused.dataset.building : null;
    const grid = container.querySelector('.empire-grid');
    grid.replaceChildren(...view.buildings.map((b) => buildCard(b, host)));
    if (focusId) {
      const again = grid.querySelector(`[data-building="${focusId}"] button`);
      if (again && !again.disabled) {
        again.focus();
      }
    }
    paint(container, 0);
  },

  opened(container) {
    startLoop(container);
  },

  closed(container) {
    stopLoop(container);
  },
};
