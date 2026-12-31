import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

export const OUTCOMES = ['coinsSmall', 'coinsMedium', 'coinsLarge', 'relic', 'shield', 'raid', 'wreck', 'jackpot'];
export const MEANINGFUL = ['coinsLarge', 'relic', 'shield', 'raid', 'wreck', 'jackpot'];
export const BIG_MOMENTS = ['coinsLarge', 'raid', 'wreck', 'jackpot'];
export const FLOW_BUCKETS = ['tumble', 'raid', 'questsEvents', 'giftsAds'];
export const BEGIN_MARKER = '<!-- g0-tumble-sim-v2:begin -->';
export const END_MARKER = '<!-- g0-tumble-sim-v2:end -->';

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
  const keys = Object.keys(weights);
  return keys[keys.length - 1];
}

function randomInt(range, rng) {
  return range.min + Math.floor(rng() * (range.max - range.min + 1));
}

export function validateConfig(config) {
  const errors = [];
  const require = (condition, message) => {
    if (!condition) errors.push(message);
  };
  require(config && typeof config === 'object', 'config must be an object');
  if (!config || typeof config !== 'object') return errors;
  require(config.schemaVersion === 2, 'schemaVersion must be 2');
  require(typeof config.configVersion === 'string' && config.configVersion.length > 0, 'configVersion is required');
  const lanes = config.lanes ?? [];
  require(lanes.length === 3, 'exactly three lanes are required');
  for (const lane of lanes) {
    for (const table of ['weights', 'chargedWeights']) {
      if (!lane[table]) {
        errors.push(`lane ${lane.id} needs ${table}`);
        continue;
      }
      const total = sum(OUTCOMES.map((o) => lane[table][o] ?? 0));
      require(total === 100, `lane ${lane.id} ${table} must total 100 (got ${total})`);
      for (const must of ['raid', 'wreck', 'jackpot']) require((lane[table][must] ?? 0) > 0, `lane ${lane.id} ${table} must keep ${must}`);
    }
  }
  require((config.charge?.max ?? 0) >= 1, 'charge.max must be positive');
  require((config.worlds ?? []).length >= 2, 'at least two worlds are required');
  require((config.raid?.targetChoiceCount ?? 0) >= 1, 'raid.targetChoiceCount must be positive');
  require((config.quests?.dailyPool ?? []).length >= (config.quests?.dailySlots ?? 0), 'quests.dailyPool must hold dailySlots');
  require((config.streaks?.days ?? []).length === 7, 'streaks.days must have seven days');
  require((config.events ?? []).length > 0, 'events must not be empty');
  require(config.pass?.tiers === 30, 'pass.tiers must be 30');
  require((config.shop?.skus ?? []).length > 0, 'shop.skus must not be empty');
  require(config.ads && config.ads.interstitials === false, 'ads.interstitials must stay false');
  require((config.levels?.thresholds ?? []).length > 0, 'levels.thresholds must not be empty');
  require(!!config.acceptance?.coinFlowBandsBp, 'acceptance coin flow bands are required');
  return errors;
}

export function loadConfig(filePath) {
  return JSON.parse(fs.readFileSync(filePath, 'utf8'));
}

const MINUTE = 60000;
const DAY_MINUTES = 1440;
const EPOCH_UTC = Date.UTC(2026, 0, 5, 0, 0, 0);

function dayNumber(utcMinutes) {
  return Math.floor(utcMinutes / DAY_MINUTES);
}

function eventWindow(def, utcMinutes) {
  if (!def.enabled) return null;
  const date = new Date(EPOCH_UTC + utcMinutes * MINUTE);
  if (def.kind === 'weekend') {
    const dow = date.getUTCDay();
    if (!(def.weekendDays ?? [6, 0]).includes(dow)) return null;
    const start = utcMinutes - (date.getUTCHours() * 60 + date.getUTCMinutes()) - (dow === 0 ? DAY_MINUTES : 0);
    return { start, end: start + def.durationHours * 60 };
  }
  const epoch = Date.parse(def.epochUtc);
  const duration = def.durationHours * 60;
  const cycle = (def.durationHours + (def.cooldownHours ?? 0)) * 60;
  const absolute = EPOCH_UTC + utcMinutes * MINUTE;
  if (absolute < epoch) return null;
  const index = Math.floor((absolute - epoch) / (cycle * MINUTE));
  const start = (epoch - EPOCH_UTC) / MINUTE + index * cycle;
  const end = start + duration;
  if (utcMinutes >= end) return null;
  return { start, end };
}

function createPlayer(config, playerIndex, seed) {
  const rng = createRng(mixSeed(seed, playerIndex));
  const worlds = config.worlds.map((world) => ({
    id: world.id,
    steps: world.landmarks.map(() => 0),
    damaged: world.landmarks.map(() => false),
  }));
  return {
    rng,
    coins: 0,
    shields: 0,
    charge: 0,
    everRaid: false,
    everShield: false,
    pushes: 0,
    psMeaningful: 0,
    psBig: 0,
    worldIndex: 0,
    worlds,
    rivals: Array.from({ length: config.rivals.rivalCount }, (_, i) => ({
      id: `sparring-${i + 1}`,
      vault: config.rivals.startingVaultCoins,
      shield: 0,
      damaged: 0,
    })),
    incomingCount: 0,
    revengeTarget: null,
    revengeExpires: -1,
    cards: new Array(config.album.sets * config.album.cardsPerSet).fill(false),
    dust: 0,
    completedSetMask: 0,
    uniqueCards: 0,
    xp: 0,
    levelIndex: 0,
    pushedThisDay: 0,
    upgradesThisDay: 0,
    raidsOrWrecksThisDay: 0,
    raidsToday: 0,
    metrics: { pushes: 0, upgrades: 0, raidsOrWrecks: 0, chargedPushes: 0, bigMoments: 0 },
    weeklyPushes: 0,
    weeklyClaimed: false,
    weekIndex: 0,
    questDay: -1,
    questSlots: [],
    questClaimed: [false, false, false],
    questDouble: false,
    streakDay: 1,
    eventPoints: {},
    eventClaimed: {},
    eventWindowStart: {},
    passXp: 0,
    freeMask: 0,
    leagueCrowns: 0,
    leagueClaimedWeek: -1,
    faucets: { tumble: 0, raid: 0, questsEvents: 0, giftsAds: 0 },
    sinks: 0,
    maxShields: 0,
    maxSteal: 0,
    minCoins: 0,
    weightedCounts: { pushes: 0, charged: 0, chargedBig: 0, raidOutcomes: 0, wreckOutcomes: 0, bigMoments: 0, meaningful: 0, visibleProgress: 0 },
    outcomeCounts: Object.fromEntries(OUTCOMES.map((o) => [o, 0])),
    laneCounts: { fortune: 0, relics: 0, guard: 0 },
    firstRaidPush: 0,
    firstShieldPush: 0,
    firstRelicPush: 0,
    upgrades: 0,
    raids: 0,
    wrecks: 0,
    cardsGranted: 0,
    worldCompleteDay: -1,
    world2CompleteDay: -1,
    balanceSamples: [],
    maxMeaningfulGap: 0,
    maxBigGap: 0,
    maxVisibleGap: 0,
    firstUpgradePush: 0,
  };
}

function addCoins(p, config, amount, bucket) {
  if (amount <= 0) return;
  p.coins += amount;
  p.faucets[bucket] += amount;
}

function grantCard(p, config) {
  const sets = config.album.sets;
  const perSet = config.album.cardsPerSet;
  const live = Math.min(config.album.liveSets ?? sets, sets);
  let setIndex = live - 1;
  for (let s = 0; s < live; s++) {
    let complete = true;
    for (let c = 0; c < perSet; c++) {
      if (!p.cards[s * perSet + c]) { complete = false; break; }
    }
    if (!complete) { setIndex = s; break; }
  }
  const missing = [];
  for (let c = 0; c < perSet; c++) {
    const index = setIndex * perSet + c;
    if (!p.cards[index]) missing.push(index);
  }
  if (missing.length === 0) {
    p.dust += config.album.duplicateDust;
  } else {
    const pick = missing[Math.floor(p.rng() * missing.length)];
    if (missing.length === 1 || p.rng() < 0.65) {
      p.cards[pick] = true;
      p.uniqueCards++;
    } else {
      p.dust += config.album.duplicateDust;
    }
  }
  while (p.dust >= config.album.craftCostDust) {
    const missingAll = p.cards.findIndex((owned) => !owned);
    if (missingAll < 0) break;
    p.cards[missingAll] = true;
    p.uniqueCards++;
    p.dust -= config.album.craftCostDust;
  }
  for (let s = 0; s < live; s++) {
    if ((p.completedSetMask & (1 << s)) !== 0) continue;
    let complete = true;
    for (let c = 0; c < perSet; c++) {
      if (!p.cards[s * perSet + c]) { complete = false; break; }
    }
    if (complete) {
      p.completedSetMask |= 1 << s;
      addCoins(p, config, config.album.setCompletionCoins, 'questsEvents');
    }
  }
  p.cardsGranted++;
}

function grantCards(p, config, count) {
  for (let i = 0; i < count; i++) grantCard(p, config);
}

function chooseLane(config, rng) {
  return pickWeighted({ fortune: config.lanePolicyBp.fortune, relics: config.lanePolicyBp.relics, guard: config.lanePolicyBp.guard }, rng);
}

function laneTable(config, laneId, charged) {
  const lane = config.lanes.find((l) => l.id === laneId) ?? config.lanes[0];
  return charged ? lane.chargedWeights : lane.weights;
}

function restricted(table, allowed) {
  const out = {};
  for (const key of allowed) out[key] = table[key];
  return out;
}

function chooseOutcome(config, p, laneId, ftuePush, charged) {
  if (ftuePush > 0) {
    const step = config.ftue.script.find((s) => s.push === ftuePush);
    if (step) return step.outcome;
  }
  const table = laneTable(config, laneId, charged);
  if (!p.everRaid && p.pushes >= config.pity.firstRaidWithinPushes - 1) return 'raid';
  if (!p.everShield && p.pushes >= config.pity.firstShieldWithinPushes - 1) return 'shield';
  if (p.psBig >= config.pity.bigMomentWithinPushes - 1) return pickWeighted(restricted(table, config.pity.bigMoments), p.rng);
  if (p.psMeaningful >= config.pity.meaningfulWithinPushes - 1) return pickWeighted(restricted(table, MEANINGFUL), p.rng);
  return pickWeighted(table, p.rng);
}

function addEventPoints(config, p, result, utcMinutes) {
  for (let i = 0; i < config.events.length; i++) {
    const def = config.events[i];
    const window = eventWindow(def, utcMinutes);
    if (!window) continue;
    const key = String(window.start);
    if (p.eventWindowStart[def.id] !== key) {
      p.eventWindowStart[def.id] = key;
      p.eventPoints[def.id] = 0;
      p.eventClaimed[def.id] = 0;
    }
    let gain = def.pointsPerPush;
    if (BIG_MOMENTS.includes(result.outcome)) gain += def.pointsPerBigMoment;
    if (result.outcome === 'raid' || result.outcome === 'wreck') gain += def.pointsPerRaidOrWreck;
    if (result.charged) gain += def.pointsPerChargedPush;
    p.eventPoints[def.id] = (p.eventPoints[def.id] ?? 0) + gain;
  }
}

function applyVaultRaidDouble(config, p, utcMinutes) {
  for (const def of config.events) {
    if (def.kind !== 'weekend') continue;
    if (!eventWindow(def, utcMinutes)) continue;
    if (p.raidsToday < def.doubleStealFirstRaids) return true;
  }
  return false;
}

function pickRichest(p) {
  let best = 0;
  for (let i = 1; i < p.rivals.length; i++) if (p.rivals[i].vault > p.rivals[best].vault) best = i;
  return best;
}

function resolveRaid(config, p, utcMinutes) {
  const index = pickRichest(p);
  const rival = p.rivals[index];
  const share = Math.floor((rival.vault * config.rivals.stealShareBp) / 10000);
  let steal = Math.min(rival.vault, config.rivals.stealCapCoins, share);
  if (steal < config.rivals.minVaultForRaid) {
    steal = Math.min(config.rivals.stealCapCoins, randomInt(config.rewards.coinsMedium, p.rng));
  } else {
    rival.vault -= steal;
  }
  let bonus = 0;
  if (steal > 0) {
    if (p.revengeTarget === rival.id && utcMinutes <= p.revengeExpires) {
      bonus = Math.min(config.rivals.stealCapCoins - steal, Math.floor((steal * config.raid.revengeBonusBp) / 10000));
    }
    if (applyVaultRaidDouble(config, p, utcMinutes)) {
      bonus = Math.max(bonus, Math.min(config.rivals.stealCapCoins - steal, steal));
    }
  }
  if (steal + bonus > p.maxSteal) p.maxSteal = steal + bonus;
  addCoins(p, config, steal + bonus, 'raid');
  p.raidsToday++;
  p.raids++;
  p.raidsOrWrecksThisDay++;
  p.metrics.raidsOrWrecks++;
  p.passXp += 15;
  p.leagueCrowns += config.league.raidCrowns;
}

function resolveWreck(config, p) {
  let index = p.rivals.findIndex((r) => r.shield > 0);
  if (index < 0) index = pickRichest(p);
  if (index < 0) return;
  const rival = p.rivals[index];
  if (rival.shield > 0) rival.shield--;
  else rival.damaged++;
  p.wrecks++;
  p.raidsOrWrecksThisDay++;
  p.metrics.raidsOrWrecks++;
  p.passXp += 15;
  p.leagueCrowns += config.league.raidCrowns;
}

function maybeLevelUp(config, p) {
  const thresholds = config.levels.thresholds;
  while (p.levelIndex < thresholds.length && p.xp >= thresholds[p.levelIndex]) {
    p.levelIndex++;
    if (config.levels.levelUpCoins > 0) addCoins(p, config, config.levels.levelUpCoins, 'questsEvents');
    p.levelUps = (p.levelUps ?? 0) + 1;
  }
}

function upgradeLoop(config, p, utcMinutes, extra) {
  const world = p.worlds[p.worldIndex];
  if (!world) return;
  for (let guard = 0; guard < 200; guard++) {
    let acted = false;
    for (let i = 0; i < world.steps.length; i++) {
      if (world.damaged[i] && p.coins >= config.incoming.repairCoins) {
        p.coins -= config.incoming.repairCoins;
        p.sinks += config.incoming.repairCoins;
        world.damaged[i] = false;
        addCoins(p, config, config.incoming.rebuildRewardCoins, 'questsEvents');
        acted = true;
        break;
      }
    }
    if (acted) continue;
    const worldConfig = config.worlds[p.worldIndex];
    let best = -1;
    let bestCost = Infinity;
    for (let i = 0; i < world.steps.length; i++) {
      if (world.damaged[i]) continue;
      const cost = worldConfig.landmarks[i].steps[world.steps[i]];
      if (cost !== undefined && cost <= p.coins && cost < bestCost) {
        bestCost = cost;
        best = i;
      }
    }
    if (best < 0) break;
    p.coins -= bestCost;
    p.sinks += bestCost;
    world.steps[best]++;
    p.upgrades++;
    p.upgradesThisDay++;
    p.metrics.upgrades++;
    p.xp += bestCost;
    if (p.firstUpgradePush === 0) p.firstUpgradePush = p.pushes;
    p.passXp += 5;
    p.leagueCrowns += config.league.upgradeCrowns;
    maybeLevelUp(config, p);
    const complete = worldConfig.landmarks.every((landmark, i) => world.steps[i] >= landmark.steps.length);
    if (complete) {
      if (p.worldIndex === 0 && p.worldCompleteDay < 0) p.worldCompleteDay = utcMinutes / DAY_MINUTES;
      if (p.worldIndex === 1 && p.world2CompleteDay < 0) p.world2CompleteDay = utcMinutes / DAY_MINUTES;
      if (p.worldIndex + 1 < p.worlds.length) p.worldIndex++;
      break;
    }
  }
}

function questSlotOrder(config, day) {
  const pool = config.quests.dailyPool;
  const count = config.quests.dailySlots;
  const offset = (day * 2) % pool.length;
  const slots = [];
  for (let i = 0; i < count; i++) slots.push(pool[(offset + i) % pool.length]);
  return slots;
}

function metricProgress(p, metric) {
  return p.metrics[metric] ?? 0;
}

function beginDay(config, p, day) {
  if (p.questDay !== day) {
    p.questDay = day;
    p.questSlots = questSlotOrder(config, day);
    p.questClaimed = p.questSlots.map(() => false);
    p.questDouble = false;
    p.metrics.pushes = 0;
    p.metrics.upgrades = 0;
    p.metrics.raidsOrWrecks = 0;
    p.metrics.chargedPushes = 0;
    p.metrics.bigMoments = 0;
    p.psVisible = 0;
  }
  if (day > 0 && day % 7 === 0 && day !== p.weekIndex) {
    p.weekIndex = day;
    p.weeklyPushes = 0;
    p.weeklyClaimed = false;
    if (p.leagueClaimedWeek !== day - 1) {
      const tierIndex = leagueTierIndex(config, leagueRank(config, p.leagueCrowns, day - 1));
      addCoins(p, config, config.league.tierCoins[tierIndex], 'questsEvents');
      p.leagueClaimedWeek = day - 1;
      p.leagueCrowns = 0;
    }
  }
}

function claimQuestsAndEvents(config, p, utcMinutes, state) {
  for (let i = 0; i < p.questSlots.length; i++) {
    if (p.questClaimed[i]) continue;
    const def = p.questSlots[i];
    if (metricProgress(p, def.metric) < def.target) continue;
    p.questClaimed[i] = true;
    const doubled = p.questDouble;
    p.questDouble = false;
    addCoins(p, config, def.coins, 'questsEvents');
    if (doubled && def.coins > 0) addCoins(p, config, def.coins, 'giftsAds');
    grantCards(p, config, def.card);
    if (def.shield > 0) { p.shields = Math.min(config.shields.cap, p.shields + def.shield); if (p.shields > p.maxShields) p.maxShields = p.shields; }
    p.passXp += 10;
    state.questsClaimed++;
  }
  const weekly = config.quests.weekly[0];
  if (!p.weeklyClaimed && p.weeklyPushes >= weekly.target) {
    p.weeklyClaimed = true;
    addCoins(p, config, weekly.coins, 'questsEvents');
    grantCards(p, config, weekly.card);
    p.passXp += 25;
    state.questsClaimed++;
  }

  // Events
  for (let i = 0; i < config.events.length; i++) {
    const def = config.events[i];
    const window = eventWindow(def, utcMinutes);
    if (!window) continue;
    const points = p.eventPoints[def.id] ?? 0;
    let mask = p.eventClaimed[def.id] ?? 0;
    for (let m = 0; m < def.milestones.length; m++) {
      if ((mask & (1 << m)) !== 0) continue;
      if (points < def.milestones[m]) continue;
      mask |= 1 << m;
      addCoins(p, config, def.milestoneCoins[m], 'questsEvents');
      grantCards(p, config, def.milestoneCards[m]);
      if (def.milestoneShields[m] > 0) { p.shields = Math.min(config.shields.cap, p.shields + def.milestoneShields[m]); if (p.shields > p.maxShields) p.maxShields = p.shields; }
      p.leagueCrowns += config.league.milestoneCrowns;
      p.passXp += 10;
      state.eventsClaimed++;
    }
    p.eventClaimed[def.id] = mask;
  }

  // Pass free track
  const tier = Math.min(config.pass.tiers, Math.floor(p.passXp / config.pass.xpPerTier));
  for (let t = 1; t <= tier; t++) {
    if ((p.freeMask & (1 << (t - 1))) !== 0) continue;
    p.freeMask |= 1 << (t - 1);
    addCoins(p, config, config.pass.freeTierCoins + (t - 1) * config.pass.freeTierCoinsStep, 'questsEvents');
    state.passTiersClaimed++;
  }
}

function leagueRank(config, crowns, week) {
  let ahead = 0;
  for (let i = 0; i < config.league.size - 1; i++) {
    let h = 2166136261 ^ (week * 2654435761);
    const text = `${week}:${i}`;
    for (let c = 0; c < text.length; c++) {
      h ^= text.charCodeAt(c);
      h = Math.imul(h, 16777619);
    }
    const bot = (h >>> 0) % 900;
    if (bot > crowns) ahead++;
  }
  return ahead + 1;
}

function leagueTierIndex(config, rank) {
  for (let i = 0; i < config.league.tierMaxRanks.length; i++) {
    if (rank <= config.league.tierMaxRanks[i]) return i;
  }
  return config.league.tierMaxRanks.length - 1;
}

function simulatePlayer(config, playerIndex, seed, days) {
  const p = createPlayer(config, playerIndex, seed);
  const state = {
    questsClaimed: 0,
    eventsClaimed: 0,
    passTiersClaimed: 0,
    streakClaims: 0,
    adImpressions: 0,
    incomingWrecks: 0,
    repairs: 0,
    upgradesTotal: 0,
    pushesTotal: 0,
  };
  let extraPushes = 0;
  const upgradesPerPlayer = [];
  for (let day = 0; day < days; day++) {
    const dayStart = day * DAY_MINUTES;
    beginDay(config, p, day);
    // Rival vaults accrue daily.
    for (const rival of p.rivals) {
      rival.vault = Math.min(config.rivals.vaultCapCoins, rival.vault + config.rivals.vaultIncomePerDayCoins);
      if (rival.shield < 1 && p.rng() * 10000 < config.rivals.rivalShieldChanceBp) rival.shield++;
    }
    p.raidsToday = 0;

    // Daily gift push.
    extraPushes += config.dailies.giftPushes;
    // Streak chest (auto-claimed once per day at first open).
    const streak = config.streaks.days[p.streakDay - 1];
    p.streakDay = p.streakDay >= config.streaks.days.length ? 1 : p.streakDay + 1;
    addCoins(p, config, streak.coins, 'giftsAds');
    grantCards(p, config, streak.card);
    if (streak.shield > 0) p.shields = Math.min(config.shields.cap, p.shields + streak.shield);
    extraPushes += streak.push;
    state.streakClaims++;

    // Rewarded ads: modelled opt-in engagement (simulated, never interstitials).
    for (const placement of config.ads.placements) {
      const probability = placement.rewardType === 'coins' ? 0.35 : placement.rewardType === 'push' ? 0.3 : 0.25;
      for (let i = 0; i < placement.dailyCap; i++) {
        if (p.rng() >= probability) continue;
        state.adImpressions++;
        if (placement.rewardType === 'coins') addCoins(p, config, placement.amount, 'giftsAds');
        else if (placement.rewardType === 'push') extraPushes += placement.amount;
        else if (placement.rewardType === 'questDouble') p.questDouble = true;
      }
    }

    // Incoming sparring wreck at the configured daily rate.
    if (p.rng() * 10000 < config.incoming.wrecksPerDayBp) {
      state.incomingWrecks++;
      p.incomingCount++;
      const attacker = p.rivals[(p.incomingCount - 1) % p.rivals.length];
      p.revengeTarget = attacker.id;
      p.revengeExpires = dayStart + DAY_MINUTES + config.raid.revengeHours * 60;
      if (p.shields > 0) p.shields--;
      else {
        const world = p.worlds[p.worldIndex];
        if (world) {
          const idx = world.damaged.findIndex((d, i) => !d && world.steps[i] > 0) >= 0
            ? world.damaged.findIndex((d, i) => !d && world.steps[i] > 0)
            : Math.max(0, world.damaged.findIndex((d) => !d));
          if (idx >= 0) world.damaged[idx] = true;
        }
      }
    }

    const basePushes = config.sessions.perDay * config.sessions.pushesPerSession + (day === 0 ? config.pushes.ftuePushes - config.sessions.pushesPerSession : 0);
    let budget = basePushes + extraPushes;
    extraPushes = 0;
    let levelsAccounted = p.levelUps ?? 0;
    for (let k = 0; k < budget; k++) {
      const sessionIndex = Math.min(config.sessions.perDay - 1, Math.floor(k / config.sessions.pushesPerSession));
      const utcMinutes = dayStart + sessionIndex * Math.floor(DAY_MINUTES / config.sessions.perDay) + 30;
      const lane = chooseLane(config, p.rng);
      p.pushes++;
      p.metrics.pushes++;
      state.pushesTotal++;
      p.weightedCounts.pushes++;
      const charged = p.charge >= config.charge.max;
      if (charged) { p.charge = 1; p.weightedCounts.charged++; p.metrics.chargedPushes++; }
      else p.charge++;
      const ftuePush = p.pushes <= config.pushes.ftuePushes ? p.pushes : 0;
      const outcome = chooseOutcome(config, p, lane, ftuePush, charged);
      p.outcomeCounts[outcome]++;
      if (p.laneCounts[lane] !== undefined) p.laneCounts[lane]++;
      if (outcome === 'raid' && p.firstRaidPush === 0) p.firstRaidPush = p.pushes;
      if (outcome === 'shield' && p.firstShieldPush === 0) p.firstShieldPush = p.pushes;
      if (outcome === 'relic' && p.firstRelicPush === 0) p.firstRelicPush = p.pushes;
      const result = { outcome, charged };
      const big = BIG_MOMENTS.includes(outcome);
      const meaningful = MEANINGFUL.includes(outcome);

      if (outcome === 'coinsSmall') addCoins(p, config, randomInt(config.rewards.coinsSmall, p.rng), 'tumble');
      else if (outcome === 'coinsMedium') addCoins(p, config, randomInt(config.rewards.coinsMedium, p.rng), 'tumble');
      else if (outcome === 'coinsLarge') addCoins(p, config, randomInt(config.rewards.coinsLarge, p.rng), 'tumble');
      else if (outcome === 'jackpot') {
        addCoins(p, config, randomInt(config.rewards.jackpot, p.rng), 'tumble');
        grantCards(p, config, config.rewards.jackpotRelicCards);
      } else if (outcome === 'relic') grantCards(p, config, config.rewards.relicCards);
      else if (outcome === 'shield') {
        p.everShield = true;
        if (p.shields < config.shields.cap) { p.shields++; if (p.shields > p.maxShields) p.maxShields = p.shields; }
        else addCoins(p, config, config.rewards.shieldOverflowCoins, 'tumble');
      } else if (outcome === 'raid') {
        p.everRaid = true;
        p.weightedCounts.raidOutcomes++;
        resolveRaid(config, p, utcMinutes);
      } else if (outcome === 'wreck') {
        p.weightedCounts.wreckOutcomes++;
        resolveWreck(config, p);
      }

      if (meaningful) p.psMeaningful = 0; else p.psMeaningful++;
      if (big) p.psBig = 0; else p.psBig++;
      if (big) {
        p.metrics.bigMoments++;
        p.weightedCounts.bigMoments++;
        if (charged) p.weightedCounts.chargedBig++;
      }
      p.weeklyPushes++;
      addEventPoints(config, p, result, utcMinutes);

      const upgradesBefore = p.upgrades;
      upgradeLoop(config, p, utcMinutes, extraPushes);
      if (p.upgrades > upgradesBefore) upgradesPerPlayer.push(p.upgrades);
      if ((p.levelUps ?? 0) > levelsAccounted) {
        const gained = (p.levelUps - levelsAccounted) * config.levels.levelUpPushes;
        levelsAccounted = p.levelUps;
        budget += gained;
      }
      if (meaningful || p.upgrades > upgradesBefore) { p.maxVisibleGap = Math.max(p.maxVisibleGap, p.psVisible ?? 0); p.psVisible = 0; p.weightedCounts.visibleProgress++; } else { p.psVisible = (p.psVisible ?? 0) + 1; p.maxVisibleGap = Math.max(p.maxVisibleGap, p.psVisible); }
      p.maxMeaningfulGap = Math.max(p.maxMeaningfulGap, Math.max(0, p.psMeaningful));
      p.maxBigGap = Math.max(p.maxBigGap, Math.max(0, p.psBig));
      if (p.coins < p.minCoins) p.minCoins = p.coins;
    }

    claimQuestsAndEvents(config, p, dayStart + DAY_MINUTES - 1, state);
    p.balanceSamples.push(p.coins);
    state.upgradesTotal += p.upgrades;
  }

  p.state = state;
  p.upgradesPerPlayer = upgradesPerPlayer;
  return p;
}

export function runSimulation(config, options = {}) {
  const players = Math.max(1, options.players ?? 2000);
  const days = Math.max(1, options.days ?? 14);
  const seed = options.seed ?? 20261224;
  const totals = {
    outcomeCounts: Object.fromEntries(OUTCOMES.map((o) => [o, 0])),
    laneCounts: { fortune: 0, relics: 0, guard: 0 },
    faucets: Object.fromEntries(FLOW_BUCKETS.map((b) => [b, 0])),
    sinks: 0,
    balances: [],
    completeDays: [],
    complete2Days: [],
    maxMeaningfulGap: 0,
    maxBigGap: 0,
    maxVisibleGap: 0,
    maxShields: 0,
    maxSteal: 0,
    minCoins: 0,
    reconcileBad: 0,
    pushes: 0,
    charged: 0,
    chargedBig: 0,
    raidOutcomes: 0,
    wreckOutcomes: 0,
    bigMoments: 0,
    upgrades: 0,
    firstUpgradeWithin2: 0,
    firstUpgradeMax: 0,
    questsClaimed: 0,
    eventsClaimed: 0,
    passTiersClaimed: 0,
    streakClaims: 0,
    adImpressions: 0,
    incomingWrecks: 0,
    cardsGranted: 0,
    visibleProgress: 0,
    firstRaidMax: 0,
    firstShieldMax: 0,
    firstRelicMax: 0,
  };

  for (let i = 0; i < players; i++) {
    const p = simulatePlayer(config, i, seed, days);
    const s = p.state;
    for (const outcome of OUTCOMES) totals.outcomeCounts[outcome] += p.outcomeCounts[outcome];
    for (const lane of Object.keys(totals.laneCounts)) totals.laneCounts[lane] += p.laneCounts[lane] ?? 0;
    totals.firstRaidMax = Math.max(totals.firstRaidMax, p.firstRaidPush);
    totals.firstShieldMax = Math.max(totals.firstShieldMax, p.firstShieldPush);
    totals.firstRelicMax = Math.max(totals.firstRelicMax, p.firstRelicPush);
    totals.pushes += p.weightedCounts.pushes;
    totals.charged += p.weightedCounts.charged;
    totals.chargedBig += p.weightedCounts.chargedBig;
    totals.raidOutcomes += p.weightedCounts.raidOutcomes;
    totals.wreckOutcomes += p.weightedCounts.wreckOutcomes;
    totals.bigMoments += p.weightedCounts.bigMoments;
    totals.upgrades += p.upgrades;
    totals.firstUpgradeMax = Math.max(totals.firstUpgradeMax, p.firstUpgradePush);
    if (p.firstUpgradePush > 0 && p.firstUpgradePush <= 2) totals.firstUpgradeWithin2++;
    for (const bucket of FLOW_BUCKETS) totals.faucets[bucket] += p.faucets[bucket];
    totals.sinks += p.sinks;
    totals.balances.push(p.coins);
    if (p.worldCompleteDay >= 0) totals.completeDays.push(p.worldCompleteDay);
    if (p.world2CompleteDay >= 0) totals.complete2Days.push(p.world2CompleteDay);
    totals.maxMeaningfulGap = Math.max(totals.maxMeaningfulGap, p.maxMeaningfulGap);
    totals.maxBigGap = Math.max(totals.maxBigGap, p.maxBigGap);
    totals.maxVisibleGap = Math.max(totals.maxVisibleGap, p.maxVisibleGap);
    totals.maxShields = Math.max(totals.maxShields, p.maxShields);
    totals.maxSteal = Math.max(totals.maxSteal, p.maxSteal);
    totals.minCoins = Math.min(totals.minCoins, p.minCoins);
    const totalFaucets = sum(FLOW_BUCKETS.map((b) => p.faucets[b]));
    if (totalFaucets - p.sinks - p.coins !== 0) totals.reconcileBad++;
    totals.questsClaimed += s.questsClaimed;
    totals.eventsClaimed += s.eventsClaimed;
    totals.passTiersClaimed += s.passTiersClaimed;
    totals.streakClaims += s.streakClaims;
    totals.adImpressions += s.adImpressions;
    totals.incomingWrecks += s.incomingWrecks;
    totals.cardsGranted += p.cardsGranted;
    totals.visibleProgress += p.weightedCounts.visibleProgress;
    totals.firstUpgradeMax = Math.max(totals.firstUpgradeMax, p.firstUpgradePush);
    // Per-outcome tracking is approximate via a lightweight recount below.
  }

  totals.balances.sort((a, b) => a - b);
  const totalFaucets = sum(FLOW_BUCKETS.map((b) => totals.faucets[b]));
  const mixBp = Object.fromEntries(FLOW_BUCKETS.map((b) => [b, totalFaucets > 0 ? Math.round((totals.faucets[b] / totalFaucets) * 10000) : 0]));
  const medianBalance = median(totals.balances);
  const p90Balance = quantile(totals.balances, 0.9);
  const metrics = {
    players,
    days,
    seed,
    configVersion: config.configVersion,
    pushes: totals.pushes,
    pushesPerPlayerPerDay: totals.pushes / players / days,
    outcomeCounts: totals.outcomeCounts,
    laneCounts: totals.laneCounts,
    faucets: totals.faucets,
    faucetTotal: totalFaucets,
    faucetsPerPlayer: totalFaucets / players,
    mixBp,
    mixPct: Object.fromEntries(FLOW_BUCKETS.map((b) => [b, (totals.faucets[b] / Math.max(1, totalFaucets)) * 100])),
    sinks: totals.sinks,
    medianBalance,
    p90Balance,
    p90OverMedian: medianBalance > 0 ? p90Balance / medianBalance : 0,
    balanceMin: totals.balances.length > 0 ? totals.balances[0] : 0,
    worldCompleteShare: totals.completeDays.length / players,
    worldCompleteMedianDays: median(totals.completeDays),
    world2CompleteShare: totals.complete2Days.length / players,
    world2CompleteMedianDays: median(totals.complete2Days),
    maxMeaningfulGap: totals.maxMeaningfulGap,
    maxBigGap: totals.maxBigGap,
    maxVisibleGap: totals.maxVisibleGap,
    maxShields: totals.maxShields,
    maxSteal: totals.maxSteal,
    minCoins: totals.minCoins,
    reconcileBad: totals.reconcileBad,
    chargedPushes: totals.charged,
    chargedFrequency: totals.pushes > 0 ? totals.charged / totals.pushes : 0,
    chargedBigMomentRate: totals.charged > 0 ? totals.chargedBig / totals.charged : 0,
    raidFlow: totals.pushes > 0 ? totals.raidOutcomes / totals.pushes : 0,
    firstRaidMaxPush: totals.firstRaidMax,
    firstShieldMaxPush: totals.firstShieldMax,
    firstRelicMaxPush: totals.firstRelicMax,
    wreckFlow: totals.pushes > 0 ? totals.wreckOutcomes / totals.pushes : 0,
    bigMoments: totals.bigMoments,
    bigMomentRate: totals.pushes > 0 ? totals.bigMoments / totals.pushes : 0,
    upgradesPerPlayer: totals.upgrades / players,
    firstUpgradeWithin2Share: totals.firstUpgradeWithin2 / players,
    firstUpgradeMaxPush: totals.firstUpgradeMax,
    questsClaimedPerPlayer: totals.questsClaimed / players,
    eventsClaimedPerPlayer: totals.eventsClaimed / players,
    passTiersClaimedPerPlayer: totals.passTiersClaimed / players,
    streakClaimsPerPlayer: totals.streakClaims / players,
    adImpressionsPerPlayer: totals.adImpressions / players,
    incomingWrecksPerPlayer: totals.incomingWrecks / players,
    cardsGrantedPerPlayer: totals.cardsGranted / players,
    visibleProgressRate: totals.pushes > 0 ? totals.visibleProgress / totals.pushes : 0,
  };
  const checks = evaluateAcceptance(config, metrics);
  return { configVersion: config.configVersion, metrics, checks, acceptancePassed: checks.every((c) => c.pass) };
}

function band(value, low, high) {
  return value >= low && value <= high;
}

export function evaluateAcceptance(config, metrics) {
  const bands = config.acceptance.coinFlowBandsBp;
  const checks = [];
  const add = (id, label, actual, target, pass) => checks.push({ id, label, actual, target, pass });
  add('flow-tumble', 'Tumble coin share', (metrics.mixBp.tumble / 100).toFixed(2) + '%', (bands.tumble[0] / 100) + '%-' + (bands.tumble[1] / 100) + '%', band(metrics.mixBp.tumble, bands.tumble[0], bands.tumble[1]));
  add('flow-raid', 'Raid coin share', (metrics.mixBp.raid / 100).toFixed(2) + '%', (bands.raid[0] / 100) + '%-' + (bands.raid[1] / 100) + '%', band(metrics.mixBp.raid, bands.raid[0], bands.raid[1]));
  add('flow-quests', 'Quests + events coin share', (metrics.mixBp.questsEvents / 100).toFixed(2) + '%', (bands.questsEvents[0] / 100) + '%-' + (bands.questsEvents[1] / 100) + '%', band(metrics.mixBp.questsEvents, bands.questsEvents[0], bands.questsEvents[1]));
  add('flow-gifts', 'Gifts + ads coin share', (metrics.mixBp.giftsAds / 100).toFixed(2) + '%', (bands.giftsAds[0] / 100) + '%-' + (bands.giftsAds[1] / 100) + '%', band(metrics.mixBp.giftsAds, bands.giftsAds[0], bands.giftsAds[1]));
  const minDays = (config.acceptance.worldCompletionMedianDaysMinTenths ?? config.acceptance.worldCompletionMedianDaysMin * 10) / 10;
  const maxDays = (config.acceptance.worldCompletionMedianDaysMaxTenths ?? config.acceptance.worldCompletionMedianDaysMax * 10) / 10;
  add('world1-median', 'World 1 median completion day', metrics.worldCompleteMedianDays.toFixed(1), minDays + '-' + maxDays + ' days', band(metrics.worldCompleteMedianDays, minDays, maxDays));
  add('world1-share', 'World 1 completion share', (metrics.worldCompleteShare * 100).toFixed(1) + '%', '>= 50%', metrics.worldCompleteShare >= 0.5);
  add('balance-spread', 'p90 / median balance', metrics.p90OverMedian.toFixed(2) + 'x', '<=' + (config.acceptance.p90MedianBalanceMaxTenths / 10) + 'x', metrics.p90OverMedian <= config.acceptance.p90MedianBalanceMaxTenths / 10);
  add('gap-visible', 'Max pushes without visible progress', String(metrics.maxVisibleGap), '<=' + config.acceptance.maxPushesWithoutVisibleProgress, metrics.maxVisibleGap <= config.acceptance.maxPushesWithoutVisibleProgress);
  add('gap-meaningful', 'Max pushes between meaningful outcomes', String(metrics.maxMeaningfulGap), '<=' + config.acceptance.maxPushesBetweenMeaningfulOutcomes, metrics.maxMeaningfulGap <= config.acceptance.maxPushesBetweenMeaningfulOutcomes);
  add('gap-big', 'Max pushes between big moments', String(metrics.maxBigGap), '<=' + config.acceptance.maxPushesBetweenBigMoments, metrics.maxBigGap <= config.acceptance.maxPushesBetweenBigMoments);
  add('reconcile', 'Reconciliation delta', String(metrics.reconcileBad), '0', metrics.reconcileBad === 0);
  add('wallet', 'Minimum wallet', String(metrics.minCoins), '>= 0', metrics.minCoins >= 0);
  add('shields', 'Max shields held', String(metrics.maxShields), '<=' + config.shields.cap, metrics.maxShields <= config.shields.cap);
  add('steal', 'Max raid steal', String(metrics.maxSteal), '<=' + config.rivals.stealCapCoins, metrics.maxSteal <= config.rivals.stealCapCoins);
  add('charge-every', 'Charged pushes every 5 pushes', (metrics.chargedFrequency * 100).toFixed(1) + '% of pushes', '17%-23%', band(metrics.chargedFrequency, 0.17, 0.23));
  add('charge-big', 'Charged big-moment rate', (metrics.chargedBigMomentRate * 100).toFixed(1) + '%', '>=' + (config.acceptance.chargedBigMomentRateMinBp / 100) + '%', metrics.chargedBigMomentRate * 100 >= config.acceptance.chargedBigMomentRateMinBp / 100 - 0.0001);
  add('raid-flow', 'Raid outcome flow (raids / pushes)', (metrics.raidFlow * 100).toFixed(1) + '%', '12%-18%', band(metrics.raidFlow, 0.12, 0.18));
  add('ftue-upgrade', 'FTUE first upgrade within 2 pushes', (metrics.firstUpgradeWithin2Share * 100).toFixed(1) + '%', '100%', metrics.firstUpgradeWithin2Share * 100 >= config.acceptance.minFtueFirstUpgradeShareBp / 100);
  return checks;
}

function formatNumber(value, digits = 0) {
  return Number(value).toLocaleString('en-US', { minimumFractionDigits: digits, maximumFractionDigits: digits });
}

export function renderMarkdown(config, result) {
  const m = result.metrics;
  const lines = [];
  lines.push(`Config \`${result.configVersion}\`, ${m.players} simulated players x ${m.days} days, seed ${m.seed}; ${formatNumber(m.pushes)} pushes (${m.pushesPerPlayerPerDay.toFixed(1)} per player per day).`);
  lines.push('');
  lines.push('## Coin faucets and flow mix');
  lines.push('');
  lines.push('| Source | Coins (total) | Coins / player | Share | Target band | Verdict |');
  lines.push('|---|---:|---:|---:|---|---|');
  const bands = config.acceptance.coinFlowBandsBp;
  const bucketBand = { tumble: bands.tumble, raid: bands.raid, questsEvents: bands.questsEvents, giftsAds: bands.giftsAds };
  for (const bucket of FLOW_BUCKETS) {
    const share = m.mixPct[bucket];
    const range = bucketBand[bucket];
    const pass = m.mixBp[bucket] >= range[0] && m.mixBp[bucket] <= range[1];
    lines.push(`| ${bucket} | ${formatNumber(m.faucets[bucket])} | ${formatNumber(m.faucets[bucket] / m.players, 1)} | ${share.toFixed(2)}% | ${(range[0] / 100).toFixed(1)}%-${(range[1] / 100).toFixed(1)}% | ${pass ? 'PASS' : 'FAIL'} |`);
  }
  lines.push(`| **Total faucets** | **${formatNumber(m.faucetTotal)}** | **${formatNumber(m.faucetsPerPlayer, 1)}** | 100% | | |`);
  lines.push('');
  lines.push(`Total sinks: ${formatNumber(m.sinks)} coins (${formatNumber(m.sinks / m.players, 1)} per player); reconciliation delta ${m.reconcileBad}; median balance ${formatNumber(m.medianBalance)}; p90 balance ${formatNumber(m.p90Balance)} (p90/median ${m.p90OverMedian.toFixed(2)}x).`);
  lines.push('');
  lines.push('## Chain Charge, raids and pacing');
  lines.push('');
  lines.push('| Metric | Value | Target | Verdict |');
  lines.push('|---|---|---|---|');
  lines.push(`| Charged pushes | ${formatNumber(m.chargedPushes)} (${(m.chargedFrequency * 100).toFixed(1)}% of pushes) | every 5 pushes (17%-23%) | ${band(m.chargedFrequency, 0.17, 0.23) ? 'PASS' : 'FAIL'} |`);
  lines.push(`| Charged big-moment rate | ${(m.chargedBigMomentRate * 100).toFixed(1)}% | >= ${(config.acceptance.chargedBigMomentRateMinBp / 100).toFixed(0)}% | ${m.chargedBigMomentRate * 100 >= config.acceptance.chargedBigMomentRateMinBp / 100 ? 'PASS' : 'FAIL'} |`);
  lines.push(`| Raid outcome flow | ${(m.raidFlow * 100).toFixed(1)}% of pushes | 12%-18% | ${band(m.raidFlow, 0.12, 0.18) ? 'PASS' : 'FAIL'} |`);
  lines.push(`| Wreck outcome flow | ${(m.wreckFlow * 100).toFixed(1)}% of pushes | - | |`);
  lines.push(`| Big moments | ${formatNumber(m.bigMoments)} (${(m.bigMomentRate * 100).toFixed(1)}% of pushes) | - | |`);
  lines.push(`| Max pushes between big moments | ${m.maxBigGap} | <= ${config.acceptance.maxPushesBetweenBigMoments} | ${m.maxBigGap <= config.acceptance.maxPushesBetweenBigMoments ? 'PASS' : 'FAIL'} |`);
  lines.push(`| Max pushes between meaningful outcomes | ${m.maxMeaningfulGap} | <= ${config.acceptance.maxPushesBetweenMeaningfulOutcomes} | ${m.maxMeaningfulGap <= config.acceptance.maxPushesBetweenMeaningfulOutcomes ? 'PASS' : 'FAIL'} |`);
  lines.push(`| Max pushes without visible progress | ${m.maxVisibleGap} | <= ${config.acceptance.maxPushesWithoutVisibleProgress} | ${m.maxVisibleGap <= config.acceptance.maxPushesWithoutVisibleProgress ? 'PASS' : 'FAIL'} |`);
  lines.push(`| First landmark upgrade (max push) | ${m.firstUpgradeMaxPush} | <= 2 | ${m.firstUpgradeMaxPush <= 2 ? 'PASS' : 'FAIL'} |`);
  lines.push(`| FTUE upgrade within 2 pushes | ${(m.firstUpgradeWithin2Share * 100).toFixed(1)}% | 100% | ${m.firstUpgradeWithin2Share >= 0.9999 ? 'PASS' : 'FAIL'} |`);
  lines.push(`| Visible progress pushes | ${(m.visibleProgressRate * 100).toFixed(1)}% | - | |`);
  lines.push('');
  lines.push('## World completion and player balance');
  lines.push('');
  lines.push('| Metric | Value | Target | Verdict |');
  lines.push('|---|---|---|---|');
  const minDays = (config.acceptance.worldCompletionMedianDaysMinTenths ?? config.acceptance.worldCompletionMedianDaysMin * 10) / 10;
  const maxDays = (config.acceptance.worldCompletionMedianDaysMaxTenths ?? config.acceptance.worldCompletionMedianDaysMax * 10) / 10;
  lines.push(`| World 1 completion | ${(m.worldCompleteShare * 100).toFixed(1)}% of players; median day ${m.worldCompleteMedianDays.toFixed(1)} | median ${minDays}-${maxDays} days, >= 50% | ${(band(m.worldCompleteMedianDays, minDays, maxDays) && m.worldCompleteShare >= 0.5) ? 'PASS' : 'FAIL'} |`);
  lines.push(`| World 2 (Candy Harbor) completion | ${(m.world2CompleteShare * 100).toFixed(1)}% of players; median day ${m.world2CompleteMedianDays > 0 ? m.world2CompleteMedianDays.toFixed(1) : 'n/a'} | secondary | |`);
  lines.push(`| Player balance (min / median / p90) | ${formatNumber(m.balanceMin)} / ${formatNumber(m.medianBalance)} / ${formatNumber(m.p90Balance)} | p90/median <= ${(config.acceptance.p90MedianBalanceMaxTenths / 10).toFixed(1)}x | ${m.p90OverMedian <= config.acceptance.p90MedianBalanceMaxTenths / 10 ? 'PASS' : 'FAIL'} |`);
  lines.push(`| Landmark upgrades per player | ${m.upgradesPerPlayer.toFixed(2)} | - | |`);
  lines.push(`| Max shields / max steal | ${m.maxShields} / ${m.maxSteal} | <= ${config.shields.cap} / <= ${config.rivals.stealCapCoins} | ${(m.maxShields <= config.shields.cap && m.maxSteal <= config.rivals.stealCapCoins) ? 'PASS' : 'FAIL'} |`);
  lines.push(`| Min wallet / reconcile mismatches | ${m.minCoins} / ${m.reconcileBad} | >= 0 / 0 | ${(m.minCoins >= 0 && m.reconcileBad === 0) ? 'PASS' : 'FAIL'} |`);
  lines.push('');
  lines.push('## Meta systems exercised');
  lines.push('');
  lines.push('| System | Per player (14 days) |');
  lines.push('|---|---:|');
  lines.push(`| Daily + weekly quests claimed | ${m.questsClaimedPerPlayer.toFixed(1)} |`);
  lines.push(`| Event milestones claimed | ${m.eventsClaimedPerPlayer.toFixed(1)} |`);
  lines.push(`| Pass free tiers claimed | ${m.passTiersClaimedPerPlayer.toFixed(1)} |`);
  lines.push(`| Streak chests claimed | ${m.streakClaimsPerPlayer.toFixed(1)} |`);
  lines.push(`| Opt-in rewarded ad impressions | ${m.adImpressionsPerPlayer.toFixed(1)} |`);
  lines.push(`| Incoming sparring wrecks | ${m.incomingWrecksPerPlayer.toFixed(1)} |`);
  lines.push(`| Relic cards granted | ${m.cardsGrantedPerPlayer.toFixed(1)} |`);
  lines.push('');
  lines.push('## Acceptance summary');
  lines.push('');
  lines.push('| Check | Actual | Target | Verdict |');
  lines.push('|---|---|---|---|');
  for (const check of result.checks) lines.push(`| ${check.label} | ${check.actual} | ${check.target} | ${check.pass ? 'PASS' : 'FAIL'} |`);
  lines.push('');
  lines.push(result.acceptancePassed ? '**All v2 acceptance checks pass.**' : '**One or more v2 acceptance checks fail; tune the v2 config before shipping.**');
  return lines.join('\n');
}

function writeReport(filePath, block) {
  const header = [
    '# G0/v2 Tumble economy simulation report',
    '',
    'Generated from `config/g0/tumble-config.v2.json` by `tools/economy/tumble-sim-v2.mjs`.',
    'Regenerate with `powershell -ExecutionPolicy Bypass -File scripts\\g0-economy-simulation-v2.ps1` (add `-Players`, `-Days`, `-Seed` to test another cohort; the default cohort is 2,000 simulated players over 14 days at seed 20261224). The simulation is deterministic and offline; the block below is replaced between its markers on every run.',
    '',
    'Model summary: each simulated player plays three sessions per day of up to three pushes (five scripted FTUE pushes in the first session), with Chain Charge every five pushes, daily gift and 7-day streak chests, three rotating daily quests plus a weekly quest, Tumble Rush / Vault Raid event windows, the 30-tier pass free track, opt-in simulated rewarded ads (60% ad-free, no interstitials), incoming Sparring wrecks and discounted repairs, and a greedy cheapest-affordable upgrade policy across Sunny Valley (world 1) and Candy Harbor (world 2). Coins from the `questsEvents` bucket include quest, event, pass, level-up, set-completion and rebuild rewards; `giftsAds` includes streak, daily gift, opt-in ad coins and the doubled-quest ad bonus. Sinks include landmark upgrades and discounted repairs.',
    '',
    BEGIN_MARKER,
  ].join('\n');
  fs.mkdirSync(path.dirname(filePath), { recursive: true });
  fs.writeFileSync(filePath, `${header}\n${block}\n${END_MARKER}\n`, 'utf8');
}

function parseArgs(argv) {
  const args = { config: null, players: 2000, days: 14, seed: 20261224, report: null, quiet: false };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--config') args.config = argv[++i];
    else if (a === '--players') args.players = Number(argv[++i]);
    else if (a === '--days') args.days = Number(argv[++i]);
    else if (a === '--seed') args.seed = Number(argv[++i]);
    else if (a === '--report') args.report = argv[++i];
    else if (a === '--quiet') args.quiet = true;
  }
  return args;
}

function main() {
  const args = parseArgs(process.argv.slice(2));
  const here = path.dirname(fileURLToPath(import.meta.url));
  const repo = path.resolve(here, '..', '..');
  const configPath = args.config ?? path.join(repo, 'config', 'g0', 'tumble-config.v2.json');
  const reportPath = args.report ?? path.join(repo, 'docs', 'g0', 'economy-simulation-report-v2.md');
  const config = loadConfig(configPath);
  const errors = validateConfig(config);
  if (errors.length > 0) {
    console.error('Invalid config:\n - ' + errors.join('\n - '));
    process.exit(2);
  }
  const result = runSimulation(config, { players: args.players, days: args.days, seed: args.seed });
  const block = renderMarkdown(config, result);
  writeReport(reportPath, block);
  if (!args.quiet) {
    console.log(block);
    console.log(`Report written to ${reportPath}`);
  } else {
    const m = result.metrics;
    console.log(`v2 sim ${m.players}p x ${m.days}d: mix tumble ${(m.mixPct.tumble).toFixed(1)}% raid ${(m.mixPct.raid).toFixed(1)}% quests ${(m.mixPct.questsEvents).toFixed(1)}% gifts ${(m.mixPct.giftsAds).toFixed(1)}%; world1 median ${m.worldCompleteMedianDays.toFixed(1)}d; p90/median ${m.p90OverMedian.toFixed(2)}x; charge ${(m.chargedFrequency * 100).toFixed(1)}%, charged big ${(m.chargedBigMomentRate * 100).toFixed(1)}%, raid flow ${(m.raidFlow * 100).toFixed(1)}%; acceptance ${result.acceptancePassed ? 'PASS' : 'FAIL'}`);
  }
  process.exit(result.acceptancePassed ? 0 : 1);
}

const invokedPath = process.argv[1] ? pathToFileURL(path.resolve(process.argv[1])).href : '';
if (import.meta.url === invokedPath) main();
