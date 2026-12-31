import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

export const OUTCOMES = ['coinsSmall', 'coinsMedium', 'coinsLarge', 'relic', 'shield', 'raid', 'wreck', 'jackpot'];
export const MEANINGFUL = ['coinsLarge', 'relic', 'shield', 'raid', 'wreck', 'jackpot'];
export const BIG_MOMENTS = ['coinsLarge', 'raid', 'wreck', 'jackpot'];
export const FLOW_BUCKETS = ['tumble', 'raid', 'questsEvents', 'giftsAds'];
export const BEGIN_MARKER = '<!-- g0-tumble-sim:begin -->';
export const END_MARKER = '<!-- g0-tumble-sim:end -->';

export function createRng(seed) {
  let state = seed >>> 0;
  return () => {
    state = (state + 0x6d2b79f5) >>> 0;
    let t = state;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function mixSeed(seed, index) {
  let x = (seed >>> 0) ^ Math.imul(index + 1, 0x9e3779b1);
  x = Math.imul(x ^ (x >>> 16), 0x85ebca6b);
  x = Math.imul(x ^ (x >>> 13), 0xc2b2ae35);
  return (x ^ (x >>> 16)) >>> 0;
}

function clampInt(value) {
  return Number.isFinite(value) ? Math.max(0, Math.floor(value)) : 0;
}

function roundBp(part, total) {
  if (total <= 0) return 0;
  return Math.round((part / total) * 10000);
}

function sum(values) {
  return values.reduce((acc, value) => acc + value, 0);
}

function median(values) {
  if (values.length === 0) return 0;
  const sorted = [...values].sort((a, b) => a - b);
  const mid = Math.floor(sorted.length / 2);
  return sorted.length % 2 === 0 ? (sorted[mid - 1] + sorted[mid]) / 2 : sorted[mid];
}

function quantile(values, q) {
  if (values.length === 0) return 0;
  const sorted = [...values].sort((a, b) => a - b);
  const index = Math.min(sorted.length - 1, Math.max(0, Math.ceil(q * sorted.length) - 1));
  return sorted[index];
}

function pickWeighted(weights, rng) {
  const total = sum(Object.values(weights));
  if (total <= 0) throw new Error('weight table is empty');
  let roll = rng() * total;
  for (const [key, weight] of Object.entries(weights)) {
    roll -= weight;
    if (roll < 0) return key;
  }
  return Object.keys(weights)[Object.keys(weights).length - 1];
}

export function validateConfig(config) {
  const errors = [];
  const require = (condition, message) => {
    if (!condition) errors.push(message);
  };

  require(config && typeof config === 'object', 'config must be an object');
  if (!config || typeof config !== 'object') return errors;

  require(config.schemaVersion === 1, 'schemaVersion must be 1');
  require(typeof config.configVersion === 'string' && config.configVersion.length > 0, 'configVersion is required');

  const pushes = config.pushes ?? {};
  require(Number.isInteger(pushes.start) && pushes.start > 0, 'pushes.start must be a positive integer');
  require(Number.isInteger(pushes.capacity) && pushes.capacity >= pushes.start, 'pushes.capacity must be >= pushes.start');
  require(Number.isInteger(pushes.regenMinutes) && pushes.regenMinutes > 0, 'pushes.regenMinutes must be positive');
  require(Number.isInteger(pushes.ftuePushes) && pushes.ftuePushes > 0 && pushes.ftuePushes <= pushes.start, 'pushes.ftuePushes must fit within pushes.start');

  require(Number.isInteger(config.shields?.cap) && config.shields.cap >= 1, 'shields.cap must be at least 1');

  const lanes = Array.isArray(config.lanes) ? config.lanes : [];
  require(lanes.length === 3, 'exactly three lanes are required');
  const laneIds = new Set(lanes.map((lane) => lane.id));
  for (const id of ['fortune', 'relics', 'guard']) {
    require(laneIds.has(id), `lane ${id} is required`);
  }
  for (const lane of lanes) {
    require(typeof lane.name === 'string' && lane.name.length > 0, `lane ${lane.id} needs a name`);
    const weights = lane.weights ?? {};
    for (const outcome of OUTCOMES) {
      require(Number.isFinite(weights[outcome]) && weights[outcome] >= 0, `lane ${lane.id} weight for ${outcome} must be non-negative`);
    }
    const total = sum(OUTCOMES.map((outcome) => Number(weights[outcome] ?? 0)));
    require(total === 100, `lane ${lane.id} weights must total 100 (got ${total})`);
    require((weights.raid ?? 0) > 0, `lane ${lane.id} must keep raid outcomes possible`);
    require((weights.wreck ?? 0) > 0, `lane ${lane.id} must keep wreck outcomes possible`);
    require((weights.jackpot ?? 0) > 0, `lane ${lane.id} must keep jackpot outcomes possible`);
  }

  const policy = config.lanePolicyBp ?? {};
  const policyTotal = sum(lanes.map((lane) => Number(policy[lane.id] ?? 0)));
  require(policyTotal === 10000, `lanePolicyBp must total 10000 (got ${policyTotal})`);

  const rewards = config.rewards ?? {};
  for (const key of ['coinsSmall', 'coinsMedium', 'coinsLarge', 'jackpot']) {
    const range = rewards[key] ?? {};
    require(Number.isFinite(range.min) && Number.isFinite(range.max) && range.min > 0 && range.min <= range.max, `rewards.${key} needs 0 < min <= max`);
  }
  require(Number.isFinite(rewards.shieldOverflowCoins) && rewards.shieldOverflowCoins >= 0, 'rewards.shieldOverflowCoins must be non-negative');
  require(Number.isInteger(rewards.relicCards) && rewards.relicCards >= 1, 'rewards.relicCards must be at least 1');
  require(Number.isInteger(rewards.jackpotRelicCards) && rewards.jackpotRelicCards >= 0, 'rewards.jackpotRelicCards must be non-negative');

  const pity = config.pity ?? {};
  for (const key of ['meaningfulWithinPushes', 'bigMomentWithinPushes', 'firstRaidWithinPushes', 'firstShieldWithinPushes']) {
    require(Number.isInteger(pity[key]) && pity[key] >= 1, `pity.${key} must be a positive integer`);
  }
  require(Array.isArray(pity.bigMoments) && pity.bigMoments.every((outcome) => OUTCOMES.includes(outcome)), 'pity.bigMoments must list valid outcomes');

  const ftue = config.ftue?.script ?? [];
  require(Array.isArray(ftue) && ftue.length > 0, 'ftue.script must not be empty');
  for (const step of ftue) {
    require(Number.isInteger(step.push) && step.push >= 1, 'ftue step push must be a positive integer');
    require(OUTCOMES.includes(step.outcome), `ftue outcome ${step.outcome} is not valid`);
  }

  const sessions = config.sessions ?? {};
  require(Number.isInteger(sessions.perDay) && sessions.perDay >= 1 && 1440 % sessions.perDay === 0, 'sessions.perDay must divide 1440');
  require(Number.isInteger(sessions.pushesPerSession) && sessions.pushesPerSession >= 1, 'sessions.pushesPerSession must be positive');

  const rivals = config.rivals ?? {};
  require(Number.isInteger(rivals.rivalCount) && rivals.rivalCount >= 1, 'rivals.rivalCount must be positive');
  require(Number.isFinite(rivals.vaultIncomePerDayCoins) && rivals.vaultIncomePerDayCoins >= 0, 'rivals.vaultIncomePerDayCoins must be non-negative');
  require(Number.isFinite(rivals.vaultCapCoins) && rivals.vaultCapCoins > 0, 'rivals.vaultCapCoins must be positive');
  require(Number.isFinite(rivals.stealShareBp) && rivals.stealShareBp > 0 && rivals.stealShareBp <= 10000, 'rivals.stealShareBp must be in (0, 10000]');
  require(Number.isFinite(rivals.stealCapCoins) && rivals.stealCapCoins > 0, 'rivals.stealCapCoins must be positive');
  require(Number.isFinite(rivals.rivalShieldChanceBp) && rivals.rivalShieldChanceBp >= 0 && rivals.rivalShieldChanceBp <= 10000, 'rivals.rivalShieldChanceBp must be within 0..10000');

  const album = config.album ?? {};
  require(Number.isInteger(album.cardsPerSet) && album.cardsPerSet > 0, 'album.cardsPerSet must be positive');
  require(Number.isInteger(album.sets) && album.sets > 0, 'album.sets must be positive');
  require(Number.isInteger(album.duplicateDust) && album.duplicateDust > 0, 'album.duplicateDust must be positive');
  require(Number.isInteger(album.craftCostDust) && album.craftCostDust > 0, 'album.craftCostDust must be positive');

  const worlds = Array.isArray(config.worlds) ? config.worlds : [];
  require(worlds.length >= 1, 'at least one world is required');
  for (const world of worlds) {
    const landmarks = Array.isArray(world.landmarks) ? world.landmarks : [];
    require(landmarks.length === (config.design?.landmarksPerWorld ?? 6), `world ${world.id} must have ${config.design?.landmarksPerWorld ?? 6} landmarks`);
    for (const landmark of landmarks) {
      const steps = Array.isArray(landmark.steps) ? landmark.steps : [];
      require(steps.length === (config.design?.upgradeStepsPerLandmark ?? 4), `landmark ${landmark.id} must have ${config.design?.upgradeStepsPerLandmark ?? 4} steps`);
      require(steps.every((cost, index) => Number.isFinite(cost) && cost > 0 && (index === 0 || cost > steps[index - 1])), `landmark ${landmark.id} steps must rise`);
    }
  }

  const daily = config.daily ?? {};
  for (const key of ['questsEventsCoins', 'giftsCoins', 'adsCoins']) {
    require(Number.isFinite(daily[key]) && daily[key] >= 0, `daily.${key} must be non-negative`);
  }

  const acceptance = config.acceptance ?? {};
  for (const bucket of FLOW_BUCKETS) {
    const band = acceptance.coinFlowBandsBp?.[bucket];
    require(Array.isArray(band) && band.length === 2 && band[0] >= 0 && band[1] <= 10000 && band[0] <= band[1], `acceptance band for ${bucket} must be [low, high] within 0..10000`);
  }

  return errors;
}

export function loadConfig(filePath) {
  const config = JSON.parse(fs.readFileSync(filePath, 'utf8'));
  const errors = validateConfig(config);
  if (errors.length > 0) {
    throw new Error(`invalid Tumble config ${filePath}:\n- ${errors.join('\n- ')}`);
  }
  return config;
}

function randomCoins(range, rng) {
  const min = Math.round(range.min);
  const max = Math.round(range.max);
  return min + Math.floor(rng() * (max - min + 1));
}

function chooseLane(config, rng) {
  const weights = {};
  for (const lane of config.lanes) weights[lane.id] = config.lanePolicyBp[lane.id];
  return pickWeighted(weights, rng);
}

function laneWeights(config, laneId) {
  const lane = config.lanes.find((item) => item.id === laneId);
  if (!lane) throw new Error(`unknown lane ${laneId}`);
  return lane.weights;
}

function restrictedWeights(weights, allowed) {
  const restricted = {};
  for (const outcome of allowed) restricted[outcome] = Number(weights[outcome] ?? 0);
  return restricted;
}

function createPlayerState(config, world, rng) {
  return {
    rng,
    coins: 0,
    shields: 0,
    dust: 0,
    cards: new Array(config.album.sets * config.album.cardsPerSet).fill(false),
    landmarks: world.landmarks.map((landmark) => ({ id: landmark.id, steps: landmark.steps, nextStep: 0 })),
    rivals: Array.from({ length: config.rivals.rivalCount }, () => ({
      vault: config.rivals.startingVaultCoins,
      shield: 0,
      damaged: 0,
    })),
    pushesStored: config.pushes.start,
    lastRegenMinute: 0,
    totalPushes: 0,
    pushesSinceMeaningful: 0,
    pushesSinceBigMoment: 0,
    everRaid: false,
    everShield: false,
    pushesSinceVisible: 0,
    worldCompleted: false,
    worldCompleteDay: null,
    firstUpgradePush: null,
    lastUpgradeMinute: null,
    upgradeGaps: [],
    coinFaucets: { tumble: 0, raid: 0, questsEvents: 0, giftsAds: 0 },
    coinSinks: 0,
    upgrades: 0,
    landmarksCompleted: 0,
    cardsCollected: 0,
    duplicateCards: 0,
    craftedCards: 0,
    cardsFromJackpot: 0,
    shieldsGained: 0,
    shieldsSpent: 0,
    incomingWrecks: 0,
    incomingBlocked: 0,
    incomingDamaged: 0,
    raids: 0,
    raidCoins: 0,
    wreckShieldBreaks: 0,
    wreckDamages: 0,
    jackpots: 0,
    relics: 0,
    outcomeCounts: Object.fromEntries(OUTCOMES.map((outcome) => [outcome, 0])),
    laneCounts: Object.fromEntries(config.lanes.map((lane) => [lane.id, 0])),
    maxShieldsHeld: 0,
    maxRaidSteal: 0,
    maxPushesWithoutVisibleProgress: 0,
    maxPushesBetweenBigMoments: 0,
    maxPushesBetweenMeaningful: 0,
    firstRaidPush: null,
    firstShieldPush: null,
    firstRelicPush: null,
    minCoinsBalance: 0,
    visiblePushes: 0,
  };
}

function addCoins(state, amount, bucket) {
  if (amount <= 0) return;
  state.coins += amount;
  state.coinFaucets[bucket] += amount;
}

function grantCard(state, config) {
  const perSet = config.album.cardsPerSet;
  const total = state.cards.length;
  let setIndex = 0;
  for (let i = 0; i < config.album.sets; i += 1) {
    let complete = true;
    for (let c = 0; c < perSet; c += 1) {
      if (!state.cards[i * perSet + c]) {
        complete = false;
        break;
      }
    }
    if (!complete) {
      setIndex = i;
      break;
    }
    setIndex = i;
  }
  let missing = [];
  for (let c = 0; c < perSet; c += 1) {
    const index = setIndex * perSet + c;
    if (!state.cards[index]) missing.push(index);
  }
  if (missing.length === 0 && state.cards.every(Boolean)) {
    const index = Math.floor(state.rng() * total);
    state.duplicateCards += 1;
    state.dust += config.album.duplicateDust;
    return;
  }
  const pick = missing[Math.floor(state.rng() * missing.length)];
  if (missing.length === 1 || state.rng() < 0.65) {
    state.cards[pick] = true;
    state.cardsCollected += 1;
  } else {
    const owned = [];
    for (let c = 0; c < perSet; c += 1) {
      const index = setIndex * perSet + c;
      if (state.cards[index]) owned.push(index);
    }
    if (owned.length > 0) {
      const duplicate = owned[Math.floor(state.rng() * owned.length)];
      state.duplicateCards += 1;
      state.dust += config.album.duplicateDust;
    } else {
      state.cards[pick] = true;
      state.cardsCollected += 1;
    }
  }
  while (state.dust >= config.album.craftCostDust) {
    let crafted = false;
    for (let i = 0; i < config.album.sets && !crafted; i += 1) {
      for (let c = 0; c < perSet; c += 1) {
        const index = i * perSet + c;
        if (!state.cards[index]) {
          state.cards[index] = true;
          state.cardsCollected += 1;
          state.dust -= config.album.craftCostDust;
          state.craftedCards += 1;
          crafted = true;
          break;
        }
      }
    }
    if (!crafted) break;
  }
}

function grantRelic(state, config, count, fromJackpot = false) {
  for (let i = 0; i < count; i += 1) {
    grantCard(state, config);
    state.relics += 1;
    if (fromJackpot) state.cardsFromJackpot += 1;
  }
}

function attemptUpgrades(state, config, minute) {
  if (state.worldCompleted) return false;
  let upgraded = false;
  for (;;) {
    let best = null;
    for (const landmark of state.landmarks) {
      if (landmark.nextStep >= landmark.steps.length) continue;
      const cost = landmark.steps[landmark.nextStep];
      if (cost <= state.coins && (best === null || cost < best.cost)) {
        best = { landmark, cost };
      }
    }
    if (best === null) break;
    state.coins -= best.cost;
    state.coinSinks += best.cost;
    best.landmark.nextStep += 1;
    state.upgrades += 1;
    upgraded = true;
    if (state.firstUpgradePush === null) state.firstUpgradePush = state.totalPushes;
    if (state.lastUpgradeMinute !== null) state.upgradeGaps.push(minute - state.lastUpgradeMinute);
    state.lastUpgradeMinute = minute;
    if (best.landmark.nextStep === best.landmark.steps.length) state.landmarksCompleted += 1;
    if (state.landmarks.every((landmark) => landmark.nextStep === landmark.steps.length)) {
      state.worldCompleted = true;
      state.worldCompleteDay = minute / 1440;
      break;
    }
  }
  return upgraded;
}

function applyIncomingWreck(state, config, minute) {
  state.incomingWrecks += 1;
  if (state.shields > 0) {
    state.shields -= 1;
    state.shieldsSpent += 1;
    state.incomingBlocked += 1;
    return;
  }
  state.incomingDamaged += 1;
  const target = state.landmarks.find((landmark) => landmark.nextStep > 0 && landmark.nextStep < landmark.steps.length) ?? state.landmarks[0];
  target.damaged = true;
  target.damagedSince = minute;
  const repairCost = Math.max(0, Math.round(config.incoming.repairCoins));
  const paid = Math.min(state.coins, repairCost);
  state.coins -= paid;
  state.coinSinks += paid;
  addCoins(state, config.incoming.rebuildRewardCoins, 'questsEvents');
}

function chooseOutcome(config, state, laneId, currentPushNumber) {
  const scripted = config.ftue.script.find((step) => step.push === currentPushNumber);
  if (scripted) return scripted.outcome;

  const weights = laneWeights(config, laneId);
  if (!state.everRaid && state.totalPushes >= config.pity.firstRaidWithinPushes - 1) return 'raid';
  if (!state.everShield && state.totalPushes >= config.pity.firstShieldWithinPushes - 1) return 'shield';
  if (state.pushesSinceMeaningful >= config.pity.meaningfulWithinPushes - 1) {
    return pickWeighted(restrictedWeights(weights, MEANINGFUL), state.rng);
  }
  if (state.pushesSinceBigMoment >= config.pity.bigMomentWithinPushes - 1) {
    return pickWeighted(restrictedWeights(weights, config.pity.bigMoments), state.rng);
  }
  return pickWeighted(weights, state.rng);
}

function resolveOutcome(state, config, outcome, minute) {
  switch (outcome) {
    case 'coinsSmall': {
      addCoins(state, randomCoins(config.rewards.coinsSmall, state.rng), 'tumble');
      break;
    }
    case 'coinsMedium': {
      addCoins(state, randomCoins(config.rewards.coinsMedium, state.rng), 'tumble');
      break;
    }
    case 'coinsLarge': {
      addCoins(state, randomCoins(config.rewards.coinsLarge, state.rng), 'tumble');
      break;
    }
    case 'jackpot': {
      state.jackpots += 1;
      addCoins(state, randomCoins(config.rewards.jackpot, state.rng), 'tumble');
      grantRelic(state, config, config.rewards.jackpotRelicCards, true);
      break;
    }
    case 'relic': {
      grantRelic(state, config, config.rewards.relicCards, false);
      break;
    }
    case 'shield': {
      if (state.shields < config.shields.cap) {
        state.shields += 1;
        state.shieldsGained += 1;
        state.maxShieldsHeld = Math.max(state.maxShieldsHeld, state.shields);
      } else {
        addCoins(state, config.rewards.shieldOverflowCoins, 'tumble');
      }
      break;
    }
    case 'raid': {
      state.raids += 1;
      const target = state.rivals.reduce((best, rival) => (rival.vault > best.vault ? rival : best), state.rivals[0]);
      let steal = Math.min(
        target.vault,
        config.rivals.stealCapCoins,
        Math.floor((target.vault * config.rivals.stealShareBp) / 10000),
      );
      if (steal < config.rivals.minVaultForRaid) {
        steal = Math.min(config.rivals.stealCapCoins, randomCoins(config.rewards.coinsMedium, state.rng));
      } else {
        target.vault -= steal;
      }
      addCoins(state, steal, 'raid');
      state.raidCoins += steal;
      state.maxRaidSteal = Math.max(state.maxRaidSteal, steal);
      break;
    }
    case 'wreck': {
      const target = state.rivals.reduce((best, rival) => (rival.damaged + rival.vault > best.damaged + best.vault ? rival : best), state.rivals[0]);
      if (target.shield > 0) {
        target.shield -= 1;
        state.wreckShieldBreaks += 1;
      } else {
        target.damaged += 1;
        state.wreckDamages += 1;
      }
      break;
    }
    default:
      throw new Error(`unknown outcome ${outcome}`);
  }
  return minute;
}

function simulatePlayer(config, world, playerIndex, seed, days) {
  const rng = createRng(mixSeed(seed, playerIndex));
  const state = createPlayerState(config, world, rng);
  const sessionsPerDay = config.sessions.perDay;
  const sessionMinutes = 1440 / sessionsPerDay;

  for (let day = 0; day < days; day += 1) {
    for (let session = 0; session < sessionsPerDay; session += 1) {
      const sessionStart = day * 1440 + session * sessionMinutes;
      const elapsed = sessionStart - state.lastRegenMinute;
      const regen = Math.floor(elapsed / config.pushes.regenMinutes);
      if (regen > 0) {
        state.pushesStored = Math.min(config.pushes.capacity, state.pushesStored + regen);
        state.lastRegenMinute = sessionStart - (elapsed % config.pushes.regenMinutes);
      }

      const finalSessionOfDay = session === sessionsPerDay - 1;
      if (finalSessionOfDay) {
        addCoins(state, config.daily.questsEventsCoins, 'questsEvents');
        addCoins(state, config.daily.giftsCoins, 'giftsAds');
        addCoins(state, config.daily.adsCoins, 'giftsAds');
        for (const rival of state.rivals) {
          rival.vault = Math.min(config.rivals.vaultCapCoins, rival.vault + config.rivals.vaultIncomePerDayCoins);
          if (rival.shield < 1 && rng() * 10000 < config.rivals.rivalShieldChanceBp) rival.shield += 1;
        }
        attemptUpgrades(state, config, sessionStart);
      }

      const isFirstSession = day === 0 && session === 0;
      const pushBudget = isFirstSession ? Math.min(config.pushes.ftuePushes, state.pushesStored) : Math.min(config.sessions.pushesPerSession, state.pushesStored);
      for (let p = 0; p < pushBudget; p += 1) {
        const minute = sessionStart + p;
        state.pushesStored -= 1;
        state.totalPushes += 1;
        const currentPushNumber = state.totalPushes;
        const laneId = chooseLane(config, state.rng);
        state.laneCounts[laneId] += 1;
        const outcome = chooseOutcome(config, state, laneId, isFirstSession ? currentPushNumber : -1);
        state.outcomeCounts[outcome] += 1;
        resolveOutcome(state, config, outcome, minute);

        if (MEANINGFUL.includes(outcome)) {
          state.pushesSinceMeaningful = 0;
          state.maxPushesBetweenMeaningful = Math.max(state.maxPushesBetweenMeaningful, 0);
        } else {
          state.pushesSinceMeaningful += 1;
          state.maxPushesBetweenMeaningful = Math.max(state.maxPushesBetweenMeaningful, state.pushesSinceMeaningful);
        }
        if (config.pity.bigMoments.includes(outcome)) {
          state.pushesSinceBigMoment = 0;
        } else {
          state.pushesSinceBigMoment += 1;
          state.maxPushesBetweenBigMoments = Math.max(state.maxPushesBetweenBigMoments, state.pushesSinceBigMoment);
        }
        if (outcome === 'raid') {
          state.everRaid = true;
          if (state.firstRaidPush === null) state.firstRaidPush = currentPushNumber;
        }
        if (outcome === 'shield') {
          state.everShield = true;
          if (state.firstShieldPush === null) state.firstShieldPush = currentPushNumber;
        }
        if (outcome === 'relic' && state.firstRelicPush === null) state.firstRelicPush = currentPushNumber;

        const upgraded = attemptUpgrades(state, config, minute);
        const visible = MEANINGFUL.includes(outcome) || upgraded;
        if (visible) {
          state.pushesSinceVisible = 0;
          state.visiblePushes += 1;
        } else {
          state.pushesSinceVisible += 1;
          state.maxPushesWithoutVisibleProgress = Math.max(state.maxPushesWithoutVisibleProgress, state.pushesSinceVisible);
        }
        if (state.coins < state.minCoinsBalance) state.minCoinsBalance = state.coins;
      }

      if (session === sessionsPerDay - 1 && rng() * 10000 < config.incoming.wrecksPerDayBp) {
        applyIncomingWreck(state, config, sessionStart + sessionMinutes - 1);
        attemptUpgrades(state, config, sessionStart + sessionMinutes - 1);
      }
    }
  }

  return state;
}

function emptyTotals() {
  return {
    players: 0,
    pushes: 0,
    upgrades: 0,
    landmarksCompleted: 0,
    worldCompleted: 0,
    raids: 0,
    raidCoins: 0,
    wreckShieldBreaks: 0,
    wreckDamages: 0,
    jackpots: 0,
    relics: 0,
    cardsCollected: 0,
    duplicateCards: 0,
    craftedCards: 0,
    shieldsGained: 0,
    shieldsSpent: 0,
    incomingWrecks: 0,
    incomingBlocked: 0,
    incomingDamaged: 0,
    coinSinks: 0,
    visiblePushes: 0,
    faucets: { tumble: 0, raid: 0, questsEvents: 0, giftsAds: 0 },
    outcomes: Object.fromEntries(OUTCOMES.map((outcome) => [outcome, 0])),
    lanes: { fortune: 0, relics: 0, guard: 0 },
    maxShieldsHeld: 0,
    maxRaidSteal: 0,
    maxPushesWithoutVisibleProgress: 0,
    maxPushesBetweenBigMoments: 0,
    maxPushesBetweenMeaningful: 0,
    minCoinsBalance: 0,
    firstRaidMaxPush: 0,
    firstShieldMaxPush: 0,
    firstRelicMaxPush: 0,
    firstUpgradeMaxPush: 0,
    firstUpgradeWithinFtueLimit: 0,
    firstUpgradePushes: [],
    worldCompleteDays: [],
    upgradeGaps: [],
    finalBalances: [],
  };
}

export function runSimulation(config, options = {}) {
  const errors = validateConfig(config);
  if (errors.length > 0) throw new Error(`invalid config:\n- ${errors.join('\n- ')}`);
  const players = clampInt(options.players ?? 2000) || 1;
  const days = clampInt(options.days ?? 14) || 1;
  const seed = Number.isFinite(options.seed) ? Math.trunc(options.seed) >>> 0 : 20261224;
  const world = config.worlds[0];
  const ftueUpgradeLimit = config.acceptance.minFtueFirstUpgradeWithinPushes;
  const totals = emptyTotals();
  totals.players = players;

  for (let index = 0; index < players; index += 1) {
    const state = simulatePlayer(config, world, index, seed, days);
    totals.pushes += state.totalPushes;
    totals.upgrades += state.upgrades;
    totals.landmarksCompleted += state.landmarksCompleted;
    if (state.worldCompleted) {
      totals.worldCompleted += 1;
      totals.worldCompleteDays.push(state.worldCompleteDay);
    }
    totals.raids += state.raids;
    totals.raidCoins += state.raidCoins;
    totals.wreckShieldBreaks += state.wreckShieldBreaks;
    totals.wreckDamages += state.wreckDamages;
    totals.jackpots += state.jackpots;
    totals.relics += state.relics;
    totals.cardsCollected += state.cardsCollected;
    totals.duplicateCards += state.duplicateCards;
    totals.craftedCards += state.craftedCards;
    totals.shieldsGained += state.shieldsGained;
    totals.shieldsSpent += state.shieldsSpent;
    totals.incomingWrecks += state.incomingWrecks;
    totals.incomingBlocked += state.incomingBlocked;
    totals.incomingDamaged += state.incomingDamaged;
    totals.coinSinks += state.coinSinks;
    totals.visiblePushes += state.visiblePushes;
    for (const bucket of FLOW_BUCKETS) totals.faucets[bucket] += state.coinFaucets[bucket];
    for (const outcome of OUTCOMES) totals.outcomes[outcome] += state.outcomeCounts[outcome];
    for (const laneId of Object.keys(totals.lanes)) totals.lanes[laneId] += state.laneCounts[laneId] ?? 0;
    totals.maxShieldsHeld = Math.max(totals.maxShieldsHeld, state.maxShieldsHeld);
    totals.maxRaidSteal = Math.max(totals.maxRaidSteal, state.maxRaidSteal);
    totals.maxPushesWithoutVisibleProgress = Math.max(totals.maxPushesWithoutVisibleProgress, state.maxPushesWithoutVisibleProgress);
    totals.maxPushesBetweenBigMoments = Math.max(totals.maxPushesBetweenBigMoments, state.maxPushesBetweenBigMoments);
    totals.maxPushesBetweenMeaningful = Math.max(totals.maxPushesBetweenMeaningful, state.maxPushesBetweenMeaningful);
    totals.minCoinsBalance = Math.min(totals.minCoinsBalance, state.minCoinsBalance);
    totals.firstRaidMaxPush = Math.max(totals.firstRaidMaxPush, state.firstRaidPush ?? 0);
    totals.firstShieldMaxPush = Math.max(totals.firstShieldMaxPush, state.firstShieldPush ?? 0);
    totals.firstRelicMaxPush = Math.max(totals.firstRelicMaxPush, state.firstRelicPush ?? 0);
    totals.firstUpgradeMaxPush = Math.max(totals.firstUpgradeMaxPush, state.firstUpgradePush ?? 0);
    if (state.firstUpgradePush !== null && state.firstUpgradePush <= ftueUpgradeLimit) totals.firstUpgradeWithinFtueLimit += 1;
    if (state.firstUpgradePush !== null) totals.firstUpgradePushes.push(state.firstUpgradePush);
    totals.upgradeGaps.push(...state.upgradeGaps);
    totals.finalBalances.push(state.coins);
  }

  const totalFaucets = sum(FLOW_BUCKETS.map((bucket) => totals.faucets[bucket]));
  const coinFlowBp = Object.fromEntries(FLOW_BUCKETS.map((bucket) => [bucket, roundBp(totals.faucets[bucket], totalFaucets)]));
  const reconciliationError = totalFaucets - totals.coinSinks - sum(totals.finalBalances);
  const medianBalance = median(totals.finalBalances);
  const topDecileBalance = quantile(totals.finalBalances, 0.9);

  const metrics = {
    players,
    days,
    seed,
    configVersion: config.configVersion,
    totalPushes: totals.pushes,
    pushesPerPlayerPerDay: totals.pushes / players / days,
    totalFaucets,
    totalSinks: totals.coinSinks,
    faucets: { ...totals.faucets },
    coinFlowBp,
    reconciliationError,
    minCoinsBalance: totals.minCoinsBalance,
    medianCoinBalance: medianBalance,
    topDecileCoinBalance: topDecileBalance,
    totalUpgrades: totals.upgrades,
    upgradesPerPlayer: totals.upgrades / players,
    landmarksCompletedPerPlayer: totals.landmarksCompleted / players,
    medianGapMinutes: median(totals.upgradeGaps),
    firstUpgradePushMedian: median(totals.firstUpgradePushes),
    firstUpgradePushMax: totals.firstUpgradeMaxPush,
    firstUpgradeWithinFtueShareBp: roundBp(totals.firstUpgradeWithinFtueLimit, players),
    firstRaidMaxPush: totals.firstRaidMaxPush,
    firstShieldMaxPush: totals.firstShieldMaxPush,
    firstRelicMaxPush: totals.firstRelicMaxPush,
    maxPushesWithoutVisibleProgress: totals.maxPushesWithoutVisibleProgress,
    maxPushesBetweenMeaningful: totals.maxPushesBetweenMeaningful,
    maxPushesBetweenBigMoments: totals.maxPushesBetweenBigMoments,
    visiblePushShareBp: roundBp(totals.visiblePushes, totals.pushes),
    maxShieldsHeld: totals.maxShieldsHeld,
    shieldsGainedPerPlayer: totals.shieldsGained / players,
    shieldsSpentPerPlayer: totals.shieldsSpent / players,
    incomingWrecksPerPlayer: totals.incomingWrecks / players,
    incomingBlockedShareBp: roundBp(totals.incomingBlocked, totals.incomingWrecks),
    raidsPerPlayer: totals.raids / players,
    raidsPerPlayerPerDay: totals.raids / players / days,
    raidCoinsPerPlayer: totals.raidCoins / players,
    avgRaidSteal: totals.raids > 0 ? totals.raidCoins / totals.raids : 0,
    maxRaidSteal: totals.maxRaidSteal,
    wreckShieldBreaksPerPlayer: totals.wreckShieldBreaks / players,
    wreckDamagesPerPlayer: totals.wreckDamages / players,
    jackpotsPerPlayer: totals.jackpots / players,
    relicsPerPlayer: totals.relics / players,
    cardsCollectedPerPlayer: totals.cardsCollected / players,
    duplicateCardsPerPlayer: totals.duplicateCards / players,
    craftedCardsPerPlayer: totals.craftedCards / players,
    worldCompletionShareBp: roundBp(totals.worldCompleted, players),
    medianWorldCompleteDay: median(totals.worldCompleteDays),
    outcomeCounts: { ...totals.outcomes },
    laneCounts: { ...totals.lanes },
  };

  const acceptance = evaluateAcceptance(config, metrics);
  return { metrics, acceptance };
}

export function evaluateAcceptance(config, metrics) {
  const checks = [];
  const add = (id, title, passed, detail) => checks.push({ id, title, passed: Boolean(passed), detail });

  for (const bucket of FLOW_BUCKETS) {
    const [low, high] = config.acceptance.coinFlowBandsBp[bucket];
    const share = metrics.coinFlowBp[bucket];
    add(`flow-${bucket}`, `${bucket} coin share within ${(low / 100).toFixed(1)}%-${(high / 100).toFixed(1)}%`, share >= low && share <= high, `${(share / 100).toFixed(2)}%`);
  }
  add('reconcile', 'coin faucets minus sinks equal final balances (no unexplained coins)', metrics.reconciliationError === 0, `delta ${metrics.reconciliationError}`);
  add('no-negative', 'no player wallet goes negative', metrics.minCoinsBalance >= 0, `min ${metrics.minCoinsBalance}`);
  add('shield-cap', 'shields never exceed the cap', metrics.maxShieldsHeld <= config.shields.cap, `max ${metrics.maxShieldsHeld}/${config.shields.cap}`);
  add('raid-cap', 'raid steal never exceeds the cap', metrics.maxRaidSteal <= config.rivals.stealCapCoins, `max ${metrics.maxRaidSteal}/${config.rivals.stealCapCoins}`);
  add(
    'ftue-upgrade',
    `first landmark upgrade within ${config.acceptance.minFtueFirstUpgradeWithinPushes} pushes for all players`,
    metrics.firstUpgradeWithinFtueShareBp >= config.acceptance.minFtueFirstUpgradeShareBp && metrics.firstUpgradePushMax <= config.acceptance.minFtueFirstUpgradeWithinPushes,
    `share ${(metrics.firstUpgradeWithinFtueShareBp / 100).toFixed(1)}%, max push ${metrics.firstUpgradePushMax}`,
  );
  add('ftue-raid', `first raid within ${config.pity.firstRaidWithinPushes} pushes`, metrics.firstRaidMaxPush > 0 && metrics.firstRaidMaxPush <= config.pity.firstRaidWithinPushes, `max push ${metrics.firstRaidMaxPush}`);
  add('ftue-shield', `first shield within ${config.pity.firstShieldWithinPushes} pushes`, metrics.firstShieldMaxPush > 0 && metrics.firstShieldMaxPush <= config.pity.firstShieldWithinPushes, `max push ${metrics.firstShieldMaxPush}`);
  add('ftue-relic', 'first relic card within the first session', metrics.firstRelicMaxPush > 0 && metrics.firstRelicMaxPush <= config.pushes.ftuePushes, `max push ${metrics.firstRelicMaxPush}`);
  add(
    'visible-progress',
    `no streak longer than ${config.acceptance.maxPushesWithoutVisibleProgress} pushes without visible progress`,
    metrics.maxPushesWithoutVisibleProgress <= config.acceptance.maxPushesWithoutVisibleProgress,
    `max ${metrics.maxPushesWithoutVisibleProgress}`,
  );
  add(
    'big-moment',
    `no gap longer than ${config.acceptance.maxPushesBetweenBigMoments} pushes between big moments`,
    metrics.maxPushesBetweenBigMoments <= config.acceptance.maxPushesBetweenBigMoments,
    `max ${metrics.maxPushesBetweenBigMoments}`,
  );
  add(
    'world-completion',
    `median world completion within ${config.acceptance.worldCompletionMedianDaysMax} days`,
    metrics.worldCompletionShareBp >= 5000 && metrics.medianWorldCompleteDay <= config.acceptance.worldCompletionMedianDaysMax,
    `${(metrics.worldCompletionShareBp / 100).toFixed(1)}% complete, median day ${metrics.medianWorldCompleteDay.toFixed(1)}`,
  );
  return { passed: checks.every((check) => check.passed), checks };
}

function formatNumber(value, digits = 0) {
  if (!Number.isFinite(value)) return '0';
  return value.toLocaleString('en-US', { minimumFractionDigits: digits, maximumFractionDigits: digits });
}

export function renderMarkdown(config, result) {
  const m = result.metrics;
  const lines = [];
  lines.push(BEGIN_MARKER);
  lines.push(`Config \`${config.configVersion}\`, ${m.players} simulated players x ${m.days} days, seed ${m.seed}; ${formatNumber(m.totalPushes)} pushes (${formatNumber(m.pushesPerPlayerPerDay, 1)} per player per day).`);
  lines.push('');
  lines.push('## Coin faucets and flow mix');
  lines.push('');
  lines.push('| Source | Coins (total) | Coins / player | Share | Target band | Verdict |');
  lines.push('|---|---:|---:|---:|---|---|');
  for (const bucket of FLOW_BUCKETS) {
    const [low, high] = config.acceptance.coinFlowBandsBp[bucket];
    const share = m.coinFlowBp[bucket];
    lines.push(`| ${bucket} | ${formatNumber(m.faucets[bucket])} | ${formatNumber(m.faucets[bucket] / m.players, 1)} | ${(share / 100).toFixed(2)}% | ${(low / 100).toFixed(1)}%-${(high / 100).toFixed(1)}% | ${share >= low && share <= high ? 'PASS' : 'FAIL'} |`);
  }
  lines.push(`| **Total faucets** | **${formatNumber(m.totalFaucets)}** | **${formatNumber(m.totalFaucets / m.players, 1)}** | 100% | | |`);
  lines.push('');
  lines.push(`Total sinks: ${formatNumber(m.totalSinks)} coins (${formatNumber(m.totalSinks / m.players, 1)} per player); reconciliation delta ${formatNumber(m.reconciliationError)}; median balance ${formatNumber(m.medianCoinBalance, 0)}; top-decile balance ${formatNumber(m.topDecileCoinBalance, 0)}.`);
  lines.push('');
  lines.push('## Outcome and lane distribution');
  lines.push('');
  lines.push('| Outcome | Count | Share of pushes |');
  lines.push('|---|---:|---:|');
  for (const outcome of OUTCOMES) {
    const count = m.outcomeCounts[outcome] ?? 0;
    lines.push(`| ${outcome} | ${formatNumber(count)} | ${m.totalPushes > 0 ? ((count / m.totalPushes) * 100).toFixed(2) : '0.00'}% |`);
  }
  lines.push('');
  lines.push('| Lane | Pushes | Share |');
  lines.push('|---|---:|---:|');
  for (const lane of config.lanes) {
    const count = m.laneCounts[lane.id] ?? 0;
    lines.push(`| ${lane.name} (${lane.id}) | ${formatNumber(count)} | ${m.totalPushes > 0 ? ((count / m.totalPushes) * 100).toFixed(2) : '0.00'}% |`);
  }
  lines.push('');
  lines.push('## Pacing and progression');
  lines.push('');
  lines.push('| Metric | Value |');
  lines.push('|---|---|');
  lines.push(`| First landmark upgrade (median push / max push) | ${formatNumber(m.firstUpgradePushMedian, 1)} / ${m.firstUpgradePushMax} |`);
  lines.push(`| First upgrade within ${config.acceptance.minFtueFirstUpgradeWithinPushes} pushes | ${(m.firstUpgradeWithinFtueShareBp / 100).toFixed(1)}% of players |`);
  lines.push(`| First raid (max push) | ${m.firstRaidMaxPush} |`);
  lines.push(`| First shield (max push) | ${m.firstShieldMaxPush} |`);
  lines.push(`| First relic card (max push) | ${m.firstRelicMaxPush} |`);
  lines.push(`| Max pushes without visible progress | ${m.maxPushesWithoutVisibleProgress} |`);
  lines.push(`| Max pushes between meaningful outcomes | ${m.maxPushesBetweenMeaningful} |`);
  lines.push(`| Max pushes between big moments | ${m.maxPushesBetweenBigMoments} |`);
  lines.push(`| Pushes with visible progress | ${(m.visiblePushShareBp / 100).toFixed(2)}% |`);
  lines.push(`| Landmark upgrades per player | ${formatNumber(m.upgradesPerPlayer, 2)} |`);
  lines.push(`| Median minutes between upgrades | ${formatNumber(m.medianGapMinutes, 1)} |`);
  lines.push(`| Landmarks completed per player | ${formatNumber(m.landmarksCompletedPerPlayer, 2)} |`);
  lines.push(`| World completion | ${(m.worldCompletionShareBp / 100).toFixed(1)}% of players; median day ${formatNumber(m.medianWorldCompleteDay, 1)} |`);
  lines.push(`| Player balance (min / median / p90) | ${formatNumber(m.minCoinsBalance, 0)} / ${formatNumber(m.medianCoinBalance, 0)} / ${formatNumber(m.topDecileCoinBalance, 0)} |`);
  lines.push('');
  lines.push('## Social, shields, and collection');
  lines.push('');
  lines.push('| Metric | Value |');
  lines.push('|---|---|');
  lines.push(`| Raids launched per player | ${formatNumber(m.raidsPerPlayer, 2)} (${formatNumber(m.raidsPerPlayerPerDay, 2)} per day) |`);
  lines.push(`| Coins stolen per raid (average / max) | ${formatNumber(m.avgRaidSteal, 1)} / ${m.maxRaidSteal} |`);
  lines.push(`| Raid coins per player | ${formatNumber(m.raidCoinsPerPlayer, 1)} |`);
  lines.push(`| Wreck shield breaks / damages per player | ${formatNumber(m.wreckShieldBreaksPerPlayer, 2)} / ${formatNumber(m.wreckDamagesPerPlayer, 2)} |`);
  lines.push(`| Shields gained / spent per player | ${formatNumber(m.shieldsGainedPerPlayer, 2)} / ${formatNumber(m.shieldsSpentPerPlayer, 2)} |`);
  lines.push(`| Max shields held | ${m.maxShieldsHeld} (cap ${config.shields.cap}) |`);
  lines.push(`| Incoming wrecks per player; blocked share | ${formatNumber(m.incomingWrecksPerPlayer, 2)}; ${(m.incomingBlockedShareBp / 100).toFixed(1)}% |`);
  lines.push(`| Jackpots per player | ${formatNumber(m.jackpotsPerPlayer, 2)} |`);
  lines.push(`| Relic cards granted per player | ${formatNumber(m.relicsPerPlayer, 2)} |`);
  lines.push(`| Unique cards / duplicates / crafted per player | ${formatNumber(m.cardsCollectedPerPlayer, 2)} / ${formatNumber(m.duplicateCardsPerPlayer, 2)} / ${formatNumber(m.craftedCardsPerPlayer, 2)} |`);
  lines.push('');
  lines.push('## Acceptance');
  lines.push('');
  lines.push('| Check | Result | Detail |');
  lines.push('|---|---|---|');
  for (const check of result.acceptance.checks) {
    lines.push(`| ${check.title} | ${check.passed ? 'PASS' : 'FAIL'} | ${check.detail} |`);
  }
  lines.push('');
  lines.push(`Verdict: **${result.acceptance.passed ? 'PASS' : 'FAIL'}** (${result.acceptance.checks.filter((check) => check.passed).length}/${result.acceptance.checks.length} checks).`);
  lines.push(END_MARKER);
  return lines.join('\n');
}

function writeReport(filePath, block) {
  const existing = fs.existsSync(filePath) ? fs.readFileSync(filePath, 'utf8') : '# G0 Tumble economy simulation report\r\n\r\n';
  const normalized = block.replace(/\r\n/g, '\n').replace(/\n/g, '\r\n');
  const begin = existing.indexOf(BEGIN_MARKER);
  const end = existing.indexOf(END_MARKER);
  const updated = begin >= 0 && end > begin
    ? existing.slice(0, begin) + normalized + existing.slice(end + END_MARKER.length)
    : existing.replace(/\s+$/, '') + '\r\n\r\n' + normalized + '\r\n';
  fs.writeFileSync(filePath, updated, 'utf8');
}

function parseArgs(argv) {
  const options = {};
  for (let i = 0; i < argv.length; i += 1) {
    const arg = argv[i];
    if (arg === '--config') options.config = argv[++i];
    else if (arg === '--players') options.players = Number.parseInt(argv[++i], 10);
    else if (arg === '--days') options.days = Number.parseInt(argv[++i], 10);
    else if (arg === '--seed') options.seed = Number.parseInt(argv[++i], 10);
    else if (arg === '--report') options.report = argv[++i];
    else if (arg === '--quiet') options.quiet = true;
    else if (arg === '--help' || arg === '-h') options.help = true;
    else throw new Error(`unknown argument ${arg}`);
  }
  return options;
}

function main() {
  const scriptDir = path.dirname(fileURLToPath(import.meta.url));
  const repoRoot = path.resolve(scriptDir, '..', '..');
  let options;
  try {
    options = parseArgs(process.argv.slice(2));
  } catch (error) {
    console.error(error.message);
    process.exit(2);
  }
  if (options.help) {
    console.log('Usage: node tools/economy/tumble-sim.mjs [--config <file>] [--players <n>] [--days <n>] [--seed <n>] [--report <md>] [--quiet]');
    process.exit(0);
  }
  const configPath = path.resolve(options.config ?? path.join(repoRoot, 'config', 'g0', 'tumble-config.v1.json'));
  let config;
  try {
    config = loadConfig(configPath);
  } catch (error) {
    console.error(error.message);
    process.exit(2);
  }
  const players = Number.isFinite(options.players) ? options.players : 2000;
  const days = Number.isFinite(options.days) ? options.days : 14;
  const seed = Number.isFinite(options.seed) ? options.seed : 20261224;
  if (players < 1 || days < 1) {
    console.error('players and days must be >= 1');
    process.exit(2);
  }
  const result = runSimulation(config, { players, days, seed });
  const markdown = renderMarkdown(config, result);
  if (!options.quiet) console.log(markdown);
  if (options.report) {
    const reportPath = path.resolve(options.report);
    fs.mkdirSync(path.dirname(reportPath), { recursive: true });
    writeReport(reportPath, markdown);
    if (!options.quiet) console.log(`\nReport written to ${reportPath}`);
  }
  const failed = result.acceptance.checks.filter((check) => !check.passed);
  if (failed.length > 0) {
    console.error(`\nFAIL: ${failed.length} acceptance check(s) failed: ${failed.map((check) => check.id).join(', ')}`);
  } else {
    console.log(`\nPASS: ${result.acceptance.checks.length}/${result.acceptance.checks.length} acceptance checks.`);
  }
  process.exit(result.acceptance.passed ? 0 : 1);
}

const invokedPath = process.argv[1] ? pathToFileURL(path.resolve(process.argv[1])).href : '';
if (invokedPath === import.meta.url) {
  main();
}
