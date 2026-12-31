// Full-screen Tower page: a growing procedural tower, zone cards, and only the actions that make sense right now.
import { submitWithRetry } from '../api.js';
import { lineEl as el } from './line-page.js';
import { createTowerScene } from './tower-scene.js';
import { icon, errorState, loadingState, setBusy } from '../ui/art.js';

function formatAmount(value) {
  const number = Number(value) || 0;
  if (number >= 1_000_000) return `${(number / 1_000_000).toFixed(number >= 10_000_000 ? 0 : 1)}M`;
  if (number >= 10_000) return `${(number / 1_000).toFixed(number >= 100_000 ? 0 : 1)}K`;
  return String(number);
}

function pips(count, max, className) {
  const box = el('span', `tower-pips ${className}`);
  for (let i = 0; i < max; i++) {
    box.append(el('span', i < count ? 'tower-pip is-on' : 'tower-pip'));
  }
  return box;
}

function costChip(kind, amount) {
  const chip = el('span', 'tower-cost-chip');
  chip.append(icon(kind === 'Gems' ? 'gem' : 'coin'), el('span', null, formatAmount(amount)));
  return chip;
}

export function createTowerPage({ page, api, intents, host }) {
  let scene = null;
  let view = null;
  let selected = null;
  let busy = false;
  let shell = null;
  let generation = 0;

  function cleanup() {
    generation += 1;
    scene?.dispose();
    scene = null;
    shell = null;
    view = null;
    selected = null;
    busy = false;
  }

  function buildShell() {
    const root = el('div', 'tower-page');
    const hero = el('div', 'tower-hero');
    const canvas = el('canvas', 'tower-canvas');
    canvas.setAttribute('role', 'img');
    canvas.setAttribute('aria-label', 'Your growing tower');
    const heroBar = el('div', 'tower-hero-bar');
    const stats = el('div', 'tower-hero-stats');
    const powerPill = el('span', 'tower-pill tower-power');
    const tributePill = el('span', 'tower-pill tower-tribute');
    stats.append(powerPill, tributePill);
    const collect = el('button', 'line-action tower-collect');
    collect.type = 'button';
    heroBar.append(stats, collect);
    hero.append(canvas, heroBar);

    const message = el('p', 'tower-message');
    message.setAttribute('role', 'status');
    message.setAttribute('aria-live', 'polite');

    const help = el('p', 'tower-help', 'Upgrade a zone with Coins and Gems to grow it taller, add shield slots and make room for more tribute. Tribute builds up every day. Shields guard it from raids — Repair appears only when a zone has actually been damaged.');

    const zones = el('div', 'tower-zones');
    root.append(hero, message, help, zones);
    page.getBody().replaceChildren(root);

    scene = createTowerScene(canvas, {
      onSelectZone: (zoneId) => selectZone(zoneId),
    });
    shell = { root, canvas, powerPill, tributePill, collect, message, zones };
    collect.addEventListener('click', () => act('collect', null));
    scene.start();
  }

  function totalTribute() {
    return (view?.zones || []).reduce((sum, zone) => sum + (zone.tribute || 0), 0);
  }

  function selectZone(zoneId) {
    if (!view || !view.zones?.some((zone) => zone.zoneId === zoneId)) return;
    selected = zoneId;
    scene?.select(zoneId);
    for (const card of shell?.zones.querySelectorAll('.tower-zone-card') || []) {
      card.classList.toggle('is-selected', card.dataset.zone === zoneId);
    }
  }

  function describeTower() {
    if (!view) return 'Your tower';
    const zones = view.zones.map((zone) => `${zone.displayName} level ${zone.level}, ${zone.shields} of ${zone.maxShields} shields, ${formatAmount(zone.tribute)} tribute`);
    return `Your tower: ${zones.join('; ')}.`;
  }

  function zoneCard(zone) {
    const maxed = zone.level >= zone.maxLevel;
    const damaged = zone.shields < zone.maxShields;
    const card = el('article', `tower-zone-card${selected === zone.zoneId ? ' is-selected' : ''}${damaged ? ' is-damaged' : ''}`);
    card.dataset.zone = zone.zoneId;

    const head = el('header', 'tower-zone-head');
    const title = el('div', 'tower-zone-title');
    title.append(el('h3', 'tower-zone-name', zone.displayName));
    title.append(el('span', 'tower-zone-level', `Level ${zone.level} / ${zone.maxLevel}`));
    head.append(title);
    head.append(pips(zone.level, zone.maxLevel, 'tower-level-pips'));
    if (zone.attackerVisible) {
      head.append(el('span', 'tower-zone-tag tower-zone-tag-raid', 'Raid target'));
    }

    const tributeRow = el('div', 'tower-row');
    const tributeLabel = el('span', 'tower-row-label');
    tributeLabel.append(icon('coin'), el('span', null, 'Tribute'));
    const tributeValue = el('strong', 'tower-row-value', `${formatAmount(zone.tribute)} / ${formatAmount(zone.tributeCap)}`);
    const progress = el('div', 'tower-progress');
    const fill = el('span', 'tower-progress-fill');
    fill.style.width = `${Math.min(100, Math.max(0, (zone.tribute / Math.max(1, zone.tributeCap)) * 100))}%`;
    progress.append(fill);
    tributeRow.append(tributeLabel, tributeValue, progress);

    const shieldRow = el('div', 'tower-row tower-shield-row');
    const shieldLabel = el('span', 'tower-row-label');
    shieldLabel.append(icon('shield'), el('span', null, 'Shields'));
    const shieldPips = el('span', 'tower-shield-pips');
    for (let s = 0; s < zone.maxShields; s++) {
      shieldPips.append(el('span', s < zone.shields ? 'tower-shield is-on' : 'tower-shield'));
    }
    const shieldValue = el('strong', 'tower-row-value', `${zone.shields} / ${zone.maxShields}`);
    shieldRow.append(shieldLabel, shieldPips, shieldValue);

    const body = el('div', 'tower-zone-body');
    body.append(tributeRow, shieldRow);
    if (damaged) {
      body.append(el('p', 'tower-damage-note', 'Damaged: repair restores this zone’s shields to full.'));
    } else if (!maxed) {
      body.append(el('p', 'tower-next-note', 'Next level: taller tower, +1 shield slot and a larger tribute room.'));
    } else {
      body.append(el('p', 'tower-next-note tower-next-max', 'Maximum level reached.'));
    }

    const actions = el('div', 'tower-zone-actions');
    const upgrade = el('button', 'primary small tower-upgrade');
    upgrade.type = 'button';
    if (maxed) {
      upgrade.textContent = 'Max level';
      upgrade.disabled = true;
    } else {
      const label = el('span', 'tower-button-label');
      label.append(el('span', null, 'Upgrade'));
      const costs = el('span', 'tower-costs');
      costs.append(costChip('Coins', zone.upgradeCoins));
      if ((zone.upgradeGems || 0) > 0) costs.append(costChip('Gems', zone.upgradeGems));
      label.append(costs);
      label.append(el('span', 'visually-hidden', ` for ${zone.displayName} to level ${zone.level + 1}`));
      upgrade.append(label);
      upgrade.disabled = busy || !zone.canUpgrade;
    }
    upgrade.addEventListener('click', () => act('upgrade', zone.zoneId));

    actions.append(upgrade);
    if (damaged) {
      const repair = el('button', 'line-action tower-repair');
      repair.type = 'button';
      const label = el('span', 'tower-button-label');
      label.append(el('span', null, 'Repair shields'));
      const costs = el('span', 'tower-costs');
      costs.append(costChip('Coins', zone.repairCoins));
      label.append(costs);
      label.append(el('span', 'visually-hidden', ` for ${zone.displayName}`));
      repair.append(label);
      repair.title = 'Repair restores a damaged zone’s shields after it was raided';
      repair.disabled = busy || !zone.canRepair;
      repair.addEventListener('click', () => act('repair', zone.zoneId));
      actions.append(repair);
    }
    body.append(actions);
    card.append(head, body);
    card.addEventListener('click', (event) => {
      if (event.target.closest('button')) return;
      selectZone(zone.zoneId);
    });
    return card;
  }

  function render() {
    if (!shell || !view) return;
    const zones = view.zones || [];
    const totalLevels = zones.reduce((sum, zone) => sum + zone.level, 0);
    const maxLevels = zones.reduce((sum, zone) => sum + zone.maxLevel, 0);
    const tribute = totalTribute();
    shell.powerPill.replaceChildren(icon('star'), el('span', null, `Tower Power ${totalLevels}/${maxLevels}`));
    shell.tributePill.replaceChildren(icon('coin'), el('span', null, `${formatAmount(tribute)} tribute ready`));
    shell.collect.replaceChildren(icon('coin'), el('span', null, tribute > 0 ? `Collect ${formatAmount(tribute)}` : 'Nothing to collect yet'));
    shell.collect.disabled = busy || tribute <= 0;
    shell.collect.hidden = zones.length === 0;
    shell.canvas.setAttribute('aria-label', describeTower());
    shell.zones.replaceChildren(...zones.map(zoneCard));
    scene?.setView(view);
    if (selected && zones.some((zone) => zone.zoneId === selected)) {
      scene?.select(selected);
    }
    for (const button of shell.root.querySelectorAll('button')) {
      if (busy) button.disabled = true;
    }
  }

  function setMessage(text, kind = 'info') {
    if (!shell) return;
    shell.message.textContent = text;
    shell.message.dataset.kind = kind;
  }

  async function act(kind, zoneId) {
    if (busy) return;
    const collectedAmount = totalTribute();
    busy = true;
    setMessage('');
    setBusy(shell?.root, true);
    render();
    try {
      const intent = kind === 'upgrade'
        ? intents.upgrade(host.getRevision(), zoneId)
        : kind === 'repair'
          ? intents.repair(host.getRevision(), zoneId)
          : intents.collect(host.getRevision());
      const result = await submitWithRetry(api, intent);
      host.setRevision(result.revision);
      host.applyWallet(result.wallet);
      view = result.tower;
      host.notify();
      if (kind === 'collect') {
        setMessage(`Collected ${formatAmount(collectedAmount)} tribute.`, 'success');
        scene?.celebrate(view.zones?.[0]?.zoneId, 'collect');
        host.tone?.(720, 0.12, 'sine', 0.04);
        host.tone?.(960, 0.16, 'sine', 0.03);
      } else if (kind === 'repair') {
        const zone = view.zones.find((z) => z.zoneId === zoneId);
        setMessage(`${zone?.displayName || 'Zone'} shields repaired to full.`, 'success');
        selectZone(zoneId);
        scene?.celebrate(zoneId, 'upgrade');
        host.tone?.(620, 0.14, 'triangle', 0.04);
      } else {
        const zone = view.zones.find((z) => z.zoneId === zoneId);
        setMessage(`${zone?.displayName || 'Zone'} is now level ${zone?.level || 2}!`, 'success');
        selectZone(zoneId);
        scene?.celebrate(zoneId, 'upgrade');
        host.tone?.(780, 0.14, 'sine', 0.045);
      }
    } catch (error) {
      setMessage(error.message || 'The tower action was refused.', 'error');
    } finally {
      busy = false;
      setBusy(shell?.root, false);
      render();
    }
  }

  async function open() {
    cleanup();
    const token = generation;
    page.open({ heading: 'Your Tower', className: 'tower-screen', onClose: cleanup });
    page.getBody().replaceChildren(loadingState('Building your tower view...'));
    try {
      const loaded = await api.read('/api/v1/tower');
      if (token !== generation || !page.isOpen()) return;
      view = loaded;
      selected = view.zones?.[0]?.zoneId ?? null;
      buildShell();
      setMessage(`Tower ready — ${formatAmount(totalTribute())} tribute waiting.`);
      render();
    } catch (error) {
      if (token !== generation || !page.isOpen()) return;
      const box = errorState(`Could not load the tower: ${error.message}`, { onRetry: open, title: 'Tower unavailable' });
      box.classList.add('line-page-error');
      page.getBody().replaceChildren(box);
    }
  }

  return { open };
}
