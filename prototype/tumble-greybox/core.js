export const OUTCOMES = ['coinsSmall', 'coinsMedium', 'coinsLarge', 'relic', 'shield', 'raid', 'wreck', 'jackpot'];
export const MEANINGFUL = ['coinsLarge', 'relic', 'shield', 'raid', 'wreck', 'jackpot'];
export const LANES = ['fortune', 'relics', 'guard'];
export const LANE_LABELS = { fortune: 'Fortune', relics: 'Relics', guard: 'Guard' };

export function mixSeed(seed, index) {
  let x = (seed >>> 0) ^ Math.imul(index + 1, 0x9e3779b1);
  x = Math.imul(x ^ (x >>> 16), 0x85ebca6b);
  x = Math.imul(x ^ (x >>> 13), 0xc2b2ae35);
  return (x ^ (x >>> 16)) >>> 0;
}

export class Rng {
  constructor(seed) {
    this.state = seed >>> 0;
  }

  nextUint() {
    this.state = (this.state + 0x6d2b79f5) >>> 0;
    let t = this.state;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return (t ^ (t >>> 14)) >>> 0;
  }

  nextDouble() {
    return this.nextUint() / 4294967296;
  }

  range(min, max) {
    if (max <= min) return min;
    const span = max - min + 1;
    return min + (this.nextUint() % span);
  }
}

function sumOf(values) {
  return values.reduce((acc, value) => acc + value, 0);
}

function pickWeighted(weights, rng) {
  const keys = Object.keys(weights);
  const total = sumOf(keys.map((key) => Number(weights[key]) || 0));
  if (total <= 0) return keys[0];
  let roll = rng.nextDouble() * total;
  for (const key of keys) {
    roll -= Number(weights[key]) || 0;
    if (roll < 0) return key;
  }
  return keys[keys.length - 1];
}

function restrict(weights, allowed) {
  const table = {};
  for (const outcome of allowed) table[outcome] = Number(weights[outcome]) || 0;
  return table;
}

export function createSession(config, seed) {
  const totalCards = config.album.sets * config.album.cardsPerSet;
  return {
    config,
    seed,
    rng: new Rng(mixSeed(seed, 0)),
    revision: 0,
    coins: 0,
    shields: 0,
    pushes: config.pushes.start,
    cards: new Array(totalCards).fill(false),
    uniqueCards: 0,
    duplicates: 0,
    crafted: 0,
    dust: 0,
    rivals: Array.from({ length: config.rivals.rivalCount }, (_, i) => ({
      id: `sparring-${i + 1}`,
      name: `${config.rivals.label} ${i + 1}`,
      vault: config.rivals.startingVaultCoins,
      shield: 0,
      damagedLandmarks: 0,
      sparring: true,
    })),
    landmarks: config.worlds[0].landmarks.map((landmark) => ({
      id: landmark.id,
      name: landmark.name,
      steps: [...landmark.steps],
      step: 0,
      damaged: false,
    })),
    resolver: { totalPushes: 0, pushesSinceMeaningful: 0, pushesSinceBigMoment: 0, everRaid: false, everShield: false },
    firstRaidPush: 0,
    firstShieldPush: 0,
    firstRelicPush: 0,
    faucets: { tumble: 0, raid: 0, questsEvents: 0, giftsAds: 0 },
    sinks: 0,
    upgrades: 0,
    minCoins: 0,
    maxShields: 0,
    maxRaidSteal: 0,
    jackpots: 0,
    raids: 0,
    wreckShieldBreaks: 0,
    wreckDamages: 0,
    incomingWrecks: 0,
    incomingBlocked: 0,
    incomingDamaged: 0,
    worldCompleteDay: null,
    lastResult: null,
    history: [],
  };
}

function addCoins(session, amount, bucket) {
  if (amount <= 0) return;
  session.coins += amount;
  session.faucets[bucket] += amount;
}

function chooseLane(session) {
  const policy = session.config.lanePolicyBp;
  return pickWeighted({ fortune: policy.fortune, relics: policy.relics, guard: policy.guard }, session.rng);
}

function laneWeights(config, laneId) {
  const lane = config.lanes.find((item) => item.id === laneId) || config.lanes[0];
  return lane.weights;
}

export function chooseOutcome(config, laneId, resolver, rng, ftuePush) {
  if (ftuePush > 0) {
    const step = config.ftue.script.find((item) => item.push === ftuePush);
    if (step) return step.outcome;
  }
  const weights = laneWeights(config, laneId);
  if (!resolver.everRaid && resolver.totalPushes >= config.pity.firstRaidWithinPushes - 1) return 'raid';
  if (!resolver.everShield && resolver.totalPushes >= config.pity.firstShieldWithinPushes - 1) return 'shield';
  if (resolver.pushesSinceMeaningful >= config.pity.meaningfulWithinPushes - 1) return pickWeighted(restrict(weights, MEANINGFUL), rng);
  if (resolver.pushesSinceBigMoment >= config.pity.bigMomentWithinPushes - 1) return pickWeighted(restrict(weights, config.pity.bigMoments), rng);
  return pickWeighted(weights, rng);
}

export function grantCard(session) {
  const config = session.config;
  const perSet = config.album.cardsPerSet;
  const sets = config.album.sets;
  const isSetComplete = (setId) => {
    for (let c = 0; c < perSet; c += 1) if (!session.cards[setId * perSet + c]) return false;
    return true;
  };
  let setIndex = sets - 1;
  for (let i = 0; i < sets; i += 1) {
    if (!isSetComplete(i)) { setIndex = i; break; }
  }
  const missing = [];
  for (let c = 0; c < perSet; c += 1) {
    const index = setIndex * perSet + c;
    if (!session.cards[index]) missing.push(index);
  }
  if (missing.length === 0 && session.cards.every(Boolean)) {
    session.duplicates += 1;
    session.dust += config.album.duplicateDust;
    return { duplicate: true, crafted: false, setId: setIndex, cardIndex: 0 };
  }
  const pick = missing[session.rng.range(0, missing.length - 1)];
  let gained = false;
  if (missing.length === 1 || session.rng.nextDouble() < 0.65) {
    session.cards[pick] = true;
    session.uniqueCards += 1;
    gained = true;
  } else {
    const owned = [];
    for (let c = 0; c < perSet; c += 1) {
      const index = setIndex * perSet + c;
      if (session.cards[index]) owned.push(index);
    }
    if (owned.length > 0) {
      session.duplicates += 1;
      session.dust += config.album.duplicateDust;
    } else {
      session.cards[pick] = true;
      session.uniqueCards += 1;
      gained = true;
    }
  }
  let crafted = false;
  while (session.dust >= config.album.craftCostDust) {
    const firstMissing = session.cards.findIndex((owned) => !owned);
    if (firstMissing < 0) break;
    session.cards[firstMissing] = true;
    session.uniqueCards += 1;
    session.dust -= config.album.craftCostDust;
    session.crafted += 1;
    crafted = true;
  }
  return { duplicate: !gained, crafted, setId: Math.floor(pick / perSet), cardIndex: pick % perSet };
}

function richestRival(session) {
  let best = 0;
  for (let i = 1; i < session.rivals.length; i += 1) if (session.rivals[i].vault > session.rivals[best].vault) best = i;
  return session.rivals[best];
}

function raidRichest(session) {
  const config = session.config;
  const target = richestRival(session);
  const vaultBefore = target.vault;
  const share = Math.floor((vaultBefore * config.rivals.stealShareBp) / 10000);
  const steal = Math.min(vaultBefore, config.rivals.stealCapCoins, share);
  let capped = steal >= config.rivals.stealCapCoins || share > config.rivals.stealCapCoins;
  if (steal < config.rivals.minVaultForRaid) {
    const fallback = session.rng.range(config.rewards.coinsMedium.min, config.rewards.coinsMedium.max);
    return { ok: true, targetId: target.id, stolen: Math.min(config.rivals.stealCapCoins, fallback), cap: config.rivals.stealCapCoins, vaultBefore, vaultAfter: target.vault, capped: false, sparring: true };
  }
  target.vault -= steal;
  return { ok: true, targetId: target.id, stolen: steal, cap: config.rivals.stealCapCoins, vaultBefore, vaultAfter: target.vault, capped, sparring: true };
}

function wreckBest(session) {
  const candidates = session.rivals;
  if (candidates.length === 0) return { ok: false };
  let target = candidates.find((rival) => rival.shield > 0);
  if (target) {
    target.shield -= 1;
    return { ok: true, targetId: target.id, shieldBroken: true, landmarkDamaged: false, sparring: true };
  }
  target = richestRival(session);
  target.damagedLandmarks += 1;
  return { ok: true, targetId: target.id, shieldBroken: false, landmarkDamaged: true, sparring: true };
}

function baseStones(outcome) {
  switch (outcome) {
    case 'jackpot': return 48;
    case 'coinsLarge': return 34;
    case 'raid': return 30;
    case 'wreck': return 26;
    case 'relic': return 24;
    case 'shield': return 20;
    case 'coinsMedium': return 18;
    default: return 12;
  }
}

export function buildTimeline(config, lane, result, rng) {
  const events = [];
  const outcome = result.outcome;
  const material = lane === 'relics' ? 'candy' : (lane === 'guard' ? 'stone' : 'wood');
  const stones = baseStones(outcome) + rng.range(0, 7);
  events.push({ t: 0, kind: 'lineup' });
  events.push({ t: 0.35, kind: 'chain', stones, material });
  events.push({ t: 2.6, kind: 'outcome_banner', outcome });
  if (['coinsLarge', 'raid', 'wreck', 'jackpot'].includes(outcome)) events.push({ t: 2.7, kind: 'big_moment', outcome });
  if (outcome === 'coinsSmall' || outcome === 'coinsMedium' || outcome === 'coinsLarge') events.push({ t: 2.9, kind: 'coins_fly', amount: result.rewards.coins, outcome });
  else if (outcome === 'jackpot') {
    events.push({ t: 3.05, kind: 'coins_fly', amount: result.rewards.coins, outcome });
    events.push({ t: 3.3, kind: 'card_flip', amount: result.rewards.relicCards, outcome });
  } else if (outcome === 'relic') events.push({ t: 2.9, kind: 'card_flip', amount: result.rewards.relicCards, outcome });
  else if (outcome === 'shield') events.push({ t: 2.9, kind: result.rewards.shieldOverflow ? 'coins_fly' : 'shield_glow', amount: result.rewards.shieldOverflow ? result.rewards.coins : 1, outcome });
  else if (outcome === 'raid') events.push({ t: 3.0, kind: 'raid_prompt', amount: result.rewards.raidStolen, targetId: result.rewards.raidTargetId, sparring: true, outcome });
  else if (outcome === 'wreck') events.push({ t: 3.0, kind: 'wreck_prompt', targetId: result.rewards.wreckTargetId, sparring: true, outcome });
  events.push({ t: 3.8, kind: 'settled', outcome });
  events.sort((a, b) => a.t - b.t);
  return events;
}

export function push(session, laneChoice) {
  const config = session.config;
  if (session.pushes <= 0) {
    return { ok: false, error: 'NoPushes', lane: laneChoice || 'fortune', revision: session.revision, pushBalance: session.pushes, coins: session.coins, shields: session.shields, uniqueCards: session.uniqueCards, timeline: [] };
  }
  const lane = laneChoice || chooseLane(session);
  session.pushes -= 1;
  session.revision += 1;
  const resolver = session.resolver;
  resolver.totalPushes += 1;
  const ftuePush = resolver.totalPushes <= config.pushes.ftuePushes ? resolver.totalPushes : 0;
  const outcome = chooseOutcome(config, lane, resolver, session.rng, ftuePush);
  const rewards = { coins: 0, relicCards: 0, shieldDelta: 0, shieldOverflow: false, raid: false, raidTargetId: null, raidStolen: 0, raidVaultBefore: 0, raidVaultAfter: 0, raidCapped: false, wreck: false, wreckTargetId: null, wreckShieldBroken: false, wreckLandmarkDamaged: false };
  let gainedCards = 0;

  if (outcome === 'coinsSmall' || outcome === 'coinsMedium' || outcome === 'coinsLarge') {
    const range = config.rewards[outcome];
    rewards.coins = session.rng.range(range.min, range.max);
    addCoins(session, rewards.coins, 'tumble');
  } else if (outcome === 'jackpot') {
    session.jackpots += 1;
    const range = config.rewards.jackpot;
    rewards.coins = session.rng.range(range.min, range.max);
    addCoins(session, rewards.coins, 'tumble');
    gainedCards = config.rewards.jackpotRelicCards;
  } else if (outcome === 'relic') {
    gainedCards = config.rewards.relicCards;
  } else if (outcome === 'shield') {
    if (session.shields < config.shields.cap) {
      session.shields += 1;
      rewards.shieldDelta = 1;
      session.maxShields = Math.max(session.maxShields, session.shields);
    } else {
      rewards.shieldOverflow = true;
      rewards.coins = config.rewards.shieldOverflowCoins;
      addCoins(session, rewards.coins, 'tumble');
    }
  } else if (outcome === 'raid') {
    const launch = raidRichest(session);
    session.raids += 1;
    if (launch.ok) {
      rewards.raid = true;
      rewards.raidTargetId = launch.targetId;
      rewards.raidStolen = launch.stolen;
      rewards.raidVaultBefore = launch.vaultBefore;
      rewards.raidVaultAfter = launch.vaultAfter;
      rewards.raidCapped = launch.capped;
      rewards.coins = launch.stolen;
      addCoins(session, launch.stolen, 'raid');
      session.maxRaidSteal = Math.max(session.maxRaidSteal, launch.stolen);
    }
  } else if (outcome === 'wreck') {
    const wreck = wreckBest(session);
    if (wreck.ok) {
      rewards.wreck = true;
      rewards.wreckTargetId = wreck.targetId;
      rewards.wreckShieldBroken = wreck.shieldBroken;
      rewards.wreckLandmarkDamaged = wreck.landmarkDamaged;
      if (wreck.shieldBroken) session.wreckShieldBreaks += 1;
      if (wreck.landmarkDamaged) session.wreckDamages += 1;
    }
  }

  for (let i = 0; i < gainedCards; i += 1) grantCard(session);
  rewards.relicCards = gainedCards;

  if (MEANINGFUL.includes(outcome)) resolver.pushesSinceMeaningful = 0; else resolver.pushesSinceMeaningful += 1;
  if (config.pity.bigMoments.includes(outcome)) resolver.pushesSinceBigMoment = 0; else resolver.pushesSinceBigMoment += 1;
  if (outcome === 'raid') { resolver.everRaid = true; if (!session.firstRaidPush) session.firstRaidPush = resolver.totalPushes; }
  if (outcome === 'shield') { resolver.everShield = true; if (!session.firstShieldPush) session.firstShieldPush = resolver.totalPushes; }
  if (outcome === 'relic' && !session.firstRelicPush) session.firstRelicPush = resolver.totalPushes;
  session.minCoins = Math.min(session.minCoins, session.coins);

  const result = {
    ok: true,
    outcomeId: `tum_${resolver.totalPushes}_${session.revision}`,
    lane,
    configVersion: config.configVersion,
    revision: session.revision,
    pushBalance: session.pushes,
    outcome,
    bigMoment: ['coinsLarge', 'raid', 'wreck', 'jackpot'].includes(outcome),
    rewards,
    coins: session.coins,
    shields: session.shields,
    uniqueCards: session.uniqueCards,
    totalPushes: resolver.totalPushes,
  };
  result.timeline = buildTimeline(config, lane, result, session.rng);
  session.lastResult = result;
  session.history.push(result);
  return result;
}

export function cheapestAffordableIndex(session) {
  let bestIndex = -1;
  let bestCost = Infinity;
  for (let i = 0; i < session.landmarks.length; i += 1) {
    const landmark = session.landmarks[i];
    if (landmark.damaged || landmark.step >= landmark.steps.length) continue;
    const cost = landmark.steps[landmark.step];
    if (cost <= session.coins && cost < bestCost) { bestCost = cost; bestIndex = i; }
  }
  return bestIndex;
}

export function upgradeLandmark(session, index) {
  const config = session.config;
  const landmark = session.landmarks[index];
  if (!landmark) return { ok: false, error: 'UnknownLandmark' };
  if (landmark.damaged) {
    const paid = Math.min(session.coins, config.incoming.repairCoins);
    session.coins -= paid;
    session.sinks += paid;
    landmark.damaged = false;
    session.coins += config.incoming.rebuildRewardCoins;
    session.faucets.questsEvents += config.incoming.rebuildRewardCoins;
    session.revision += 1;
    return { ok: true, repaired: true, landmarkIndex: index, landmarkId: landmark.id, cost: paid, newStep: landmark.step };
  }
  if (landmark.step >= landmark.steps.length) return { ok: false, error: 'LimitReached' };
  const cost = landmark.steps[landmark.step];
  if (session.coins < cost) return { ok: false, error: 'NotEnoughCurrency', cost };
  session.coins -= cost;
  session.sinks += cost;
  const previousStep = landmark.step;
  landmark.step += 1;
  session.upgrades += 1;
  session.revision += 1;
  const landmarkCompleted = landmark.step >= landmark.steps.length;
  const worldCompleted = session.landmarks.every((item) => item.step >= item.steps.length);
  return { ok: true, repair: false, landmarkIndex: index, landmarkId: landmark.id, previousStep, newStep: landmark.step, cost, landmarkCompleted, worldCompleted, repaired: false };
}

export function incomingWreck(session) {
  session.incomingWrecks += 1;
  if (session.shields > 0) {
    session.shields -= 1;
    session.incomingBlocked += 1;
    session.revision += 1;
    return { ok: true, blocked: true, landmarkIndex: -1 };
  }
  session.incomingDamaged += 1;
  let target = session.landmarks.find((landmark) => !landmark.damaged && landmark.step > 0 && landmark.step < landmark.steps.length);
  if (!target) target = session.landmarks.find((landmark) => !landmark.damaged);
  if (!target) return { ok: false };
  target.damaged = true;
  session.revision += 1;
  return { ok: true, blocked: false, landmarkIndex: session.landmarks.indexOf(target), landmarkId: target.id };
}

export function dailyCycle(session) {
  const config = session.config;
  addCoins(session, config.daily.questsEventsCoins, 'questsEvents');
  addCoins(session, config.daily.giftsCoins, 'giftsAds');
  addCoins(session, config.daily.adsCoins, 'giftsAds');
  for (const rival of session.rivals) {
    rival.vault = Math.min(config.rivals.vaultCapCoins, rival.vault + config.rivals.vaultIncomePerDayCoins);
    if (rival.shield < 1 && session.rng.range(0, 9999) < config.rivals.rivalShieldChanceBp) rival.shield += 1;
  }
  session.pushes = config.pushes.start;
  session.revision += 1;
}

export function totalFaucets(session) {
  return session.faucets.tumble + session.faucets.raid + session.faucets.questsEvents + session.faucets.giftsAds;
}

export function reconcile(session) {
  return totalFaucets(session) - session.sinks - session.coins;
}

export function bannerFor(result) {
  const r = result.rewards;
  switch (result.outcome) {
    case 'coinsSmall': return `+${r.coins} coins`;
    case 'coinsMedium': return `Nice! +${r.coins} coins`;
    case 'coinsLarge': return `BIG STRIKE! +${r.coins} coins`;
    case 'relic': return 'Relic card found!';
    case 'shield': return r.shieldOverflow ? `Shields full: +${r.coins} coins` : 'Shield up! Blocks one incoming raid or wreck';
    case 'raid': return `Raid available: Sparring Rival ${r.raidStolen} coins`;
    case 'wreck': return r.wreckShieldBroken ? 'Wreck available: break a Sparring shield' : 'Wreck available: damage a Sparring landmark';
    case 'jackpot': return `CHAIN BONANZA! +${r.coins} coins + ${r.relicCards} cards`;
    default: return result.outcome;
  }
}
