// Animation event system. Converts an already committed TOPPLE run (or a PLACE result) into a
// renderer-agnostic, time-ordered presentation script of cues.
//
// Invariants (checked by the browser presentation specs):
// - Pure: no DOM, clock, randomness, network or storage. The input is never mutated; the output is
//   deeply frozen.
// - Presentation only re-times what the server already decided. Every committed ledger entry is
//   presented exactly once, with exactly the committed type and amount, and nothing else is ever
//   presented as a reward. A run whose timeline disagrees with its ledger is refused, so the caller
//   falls back to the summary of the saved result.
// - Normal, Fast and Skip present the same rewards; only timing differs. Skip has no timed cues.
// - Progression (Phase 4): grants without a stone (Freeze bank, Legacy bonuses, Perfect reward, multiplier) arrive
//   with the bonus stage announced for their source; the Charge award and every Legacy drop must equal the
//   committed progress record, or the run is refused like any other disagreement.

export const CueKind = Object.freeze({
  CameraReveal: 'CameraReveal',
  StonePush: 'StonePush',
  StoneFall: 'StoneFall',
  MysterySuspense: 'MysterySuspense',
  StonePower: 'StonePower',
  Reward: 'Reward',
  MysteryReveal: 'MysteryReveal',
  LegacyReveal: 'LegacyReveal',
  ComboBonus: 'ComboBonus',
  ChainReaction: 'ChainReaction',
  BonusStage: 'BonusStage',
  ChargeAward: 'ChargeAward',
  AttackCharge: 'AttackCharge',
  ShieldGain: 'ShieldGain',
  Finale: 'Finale',
  Summary: 'Summary',
  StoneEnter: 'StoneEnter',
});

export const PresentationMode = Object.freeze({ Normal: 'Normal', Fast: 'Fast', Skip: 'Skip' });

/** Timeline kinds this build presents. Unknown future kinds are reported in ignoredKinds. */
export const PRESENTED_TIMELINE_KINDS = Object.freeze([
  'StoneFall', 'Reward', 'MysteryReveal', 'ComboBonus', 'ChainReaction', 'LegacyReveal', 'BonusStage', 'ChargeAward', 'AttackCharge', 'ShieldGain', 'Summary',
]);

// A stone's power plays with its own activation (its base reward or Mystery reveal); combo, reaction and progression
// grants that land on it later never move it.
const OWN_REWARD_SOURCES = Object.freeze(['Stone', 'Mystery']);

// Phase 4 progression grants: paid after the last stone, never on a stone, each group announced by a BonusStage.
export const PROGRESSION_SOURCES = Object.freeze(['Frozen', 'Legacy', 'Perfect', 'Multiplier', 'LevelUp']);

// Battle Coins (a charge or shields with no room), the Reward Engine and the stone tier bonus arrive the same way,
// announced by their own bonus stage.
export const STAGE_SOURCES = Object.freeze([...PROGRESSION_SOURCES, 'Battle', 'Machine', 'Tier']);

// A headline banner (combo, bonus stage, Charge, or a chain reaction two or more levels deep) stays readable at least
// this long (Normal speed) before the finale replaces it.
const COMBO_HOLD_MS = 450;

const KIND_ORDER = [
  CueKind.CameraReveal, CueKind.StonePush, CueKind.StoneFall, CueKind.MysterySuspense, CueKind.StonePower,
  CueKind.Reward, CueKind.MysteryReveal, CueKind.LegacyReveal, CueKind.ComboBonus, CueKind.ChainReaction,
  CueKind.BonusStage, CueKind.AttackCharge, CueKind.ShieldGain, CueKind.ChargeAward, CueKind.Finale, CueKind.Summary,
];

export class PresentationError extends Error {
  constructor(message) {
    super(message);
    this.name = 'PresentationError';
  }
}

export function deepFreeze(value) {
  if (value && typeof value === 'object' && !Object.isFrozen(value)) {
    Object.freeze(value);
    for (const key of Object.keys(value)) {
      deepFreeze(value[key]);
    }
  }
  return value;
}

// A huge TOPPLE must still read as a quick wave: cap the whole presentation, not the committed run.
// Fast is capped at 40% of the Normal cap so the mode ratio stays true.
const MAX_NORMAL_PRESENTATION_MS = 2800;
const MAX_FAST_PRESENTATION_MS = Math.round(MAX_NORMAL_PRESENTATION_MS * 0.4);

/** Time scale of a mode: Normal 1, Fast the configured factor (at most 0.4), Skip 0. */
export function speedFor(mode, fastSpeedFactor) {
  if (mode === PresentationMode.Skip) {
    return 0;
  }
  if (mode === PresentationMode.Fast) {
    const factor = Number(fastSpeedFactor);
    return Number.isFinite(factor) && factor > 0 ? Math.min(factor, 0.4) : 0.4;
  }
  if (mode === PresentationMode.Normal) {
    return 1;
  }
  throw new PresentationError(`Unknown presentation mode '${String(mode)}'.`);
}

function ensure(condition, message) {
  if (!condition) {
    throw new PresentationError(message);
  }
}

function sumByType(items) {
  const totals = new Map();
  for (const item of items) {
    totals.set(item.rewardType, (totals.get(item.rewardType) || 0) + item.amount);
  }
  return Array.from(totals, ([rewardType, amount]) => ({ rewardType, amount }))
    .sort((a, b) => (a.rewardType < b.rewardType ? -1 : a.rewardType > b.rewardType ? 1 : 0));
}

function validateStones(stones) {
  ensure(Array.isArray(stones) && stones.length > 0, 'The run has no stones.');
  const ids = new Set();
  stones.forEach((stone, index) => {
    ensure(stone && typeof stone.instanceId === 'string', `Stone #${index} has no instance id.`);
    ensure(stone.position === index, `Stone positions must be contiguous from 0 (found ${stone.position} at ${index}).`);
    ensure(!ids.has(stone.instanceId), `Duplicate stone ${stone.instanceId}.`);
    ids.add(stone.instanceId);
  });
}

/** Banner text of a combo: Collections and Streaks show their count, an Interaction its name. */
export function comboLabel(combo) {
  const name = typeof combo.displayName === 'string' && combo.displayName !== '' ? combo.displayName : String(combo.comboId);
  return combo.family === 'Interaction' ? name : `${name} x${combo.count}`;
}

/** What the timeline shows of a committed reaction firing: its stone, depth, ability and targets. */
function firingKey(instanceId, depth, abilityId, targets) {
  return `${instanceId}|${depth}|${abilityId}|${targets.join(',')}`;
}

/**
 * A committed reaction firing: its source, the stones it reached and how deep it is. It grants nothing itself;
 * its grants are ordinary ledger entries (source Reaction, on the targets) presented by their own Reward events.
 */
function reactionShow(event, stoneById, stoneCount) {
  const source = stoneById.get(event.stoneInstanceId);
  ensure(source && source.position === event.position, `ChainReaction from unknown stone ${event.stoneInstanceId}.`);
  const targets = Array.isArray(event.targetPositions) ? event.targetPositions : [];
  ensure(
    targets.length > 0 && targets.every((p) => Number.isInteger(p) && p >= 0 && p < stoneCount && p !== source.position),
    `ChainReaction from ${source.instanceId} has invalid targets.`,
  );
  ensure(Number.isInteger(event.depth) && event.depth >= 1, `ChainReaction from ${source.instanceId} has an invalid depth.`);
  return {
    position: source.position,
    instanceId: source.instanceId,
    targetPositions: [...targets],
    depth: event.depth,
    abilityId: typeof event.abilityId === 'string' ? event.abilityId : '',
    timelineMs: event.atMs,
  };
}

/**
 * Announces a committed combo. Its grants are ordinary ledger entries (source Combo, on the anchor stone),
 * presented by their own Reward events; the banner may only show exactly those committed amounts.
 */
function comboShow(combo, event, stoneById, stoneCount, ledger) {
  const anchor = stoneById.get(event.stoneInstanceId);
  ensure(
    anchor && anchor.position === event.position && combo.anchorStoneId === anchor.instanceId && combo.anchorPosition === anchor.position,
    `ComboBonus ${combo.achievementId} has the wrong stone.`,
  );
  ensure(
    Array.isArray(combo.positions) && combo.positions.length > 0 && combo.positions.every((p) => Number.isInteger(p) && p >= 0 && p < stoneCount),
    `Combo ${combo.achievementId} has invalid positions.`,
  );
  ensure(Array.isArray(combo.rewards) && combo.rewards.every((r) => Number.isSafeInteger(r.amount) && r.amount > 0), `Combo ${combo.achievementId} has a non-positive reward.`);
  const ruleId = `combo:${combo.comboId}:${combo.tier}`;
  const granted = ledger.filter((e) => e.sourceType === 'Combo' && e.sourceId === anchor.instanceId && e.ruleId === ruleId);
  const amounts = sumByType(combo.rewards);
  ensure(JSON.stringify(sumByType(granted)) === JSON.stringify(amounts), `Combo ${combo.achievementId} differs from its committed grants.`);
  return {
    achievementId: combo.achievementId,
    comboId: String(combo.comboId),
    family: String(combo.family),
    tier: combo.tier,
    count: combo.count,
    label: comboLabel(combo),
    position: anchor.position,
    instanceId: anchor.instanceId,
    positions: [...combo.positions],
    amounts,
    timelineMs: event.atMs,
  };
}

/** Banner text of a progression bonus stage, from the committed run only. */
export function stageLabel(sourceType, sourceId, progress) {
  switch (sourceType) {
    case 'Frozen':
      return 'Freeze bonus';
    case 'Legacy': {
      const slot = (progress && Array.isArray(progress.loadout) ? progress.loadout : []).find((s) => s.itemId === sourceId);
      return slot && typeof slot.displayName === 'string' && slot.displayName !== '' ? slot.displayName : String(sourceId);
    }
    case 'Perfect':
      return 'Perfect Topple!';
    case 'Machine':
      return 'Reward Engine bonus';
    case 'Battle':
      return sourceId === 'shield' ? 'Shields full: bonus Coins' : 'Attacks full: bonus Coins';
    case 'Multiplier': {
      const basisPoints = progress && Number.isSafeInteger(progress.multiplierBasisPoints) ? progress.multiplierBasisPoints : 0;
      return `Multiplier x${(1 + basisPoints / 10000).toFixed(2)}`;
    }
    case 'LevelUp':
      return progress && Number.isSafeInteger(progress.levelAfter) ? `Level ${progress.levelAfter}!` : 'Level up!';
    case 'Tier': {
      const basisPoints = progress && Number.isSafeInteger(progress.tierBonusBasisPoints) ? progress.tierBonusBasisPoints : 0;
      return `Stone tier +${Math.round(basisPoints / 100)}%`;
    }
    default:
      return String(sourceType);
  }
}

/**
 * A committed progression bonus stage (Phase 4): the grants of one source (Freeze bank, an equipped Legacy item, the
 * claimed Perfect target, the multiplier). It grants nothing itself; its grants are ordinary ledger entries presented
 * by their own Reward events, and the banner may only show exactly those committed amounts.
 */
function stageShow(event, run, stoneCount) {
  const match = typeof event.outcomeId === 'string' ? /^([A-Za-z]+):(.+)$/.exec(event.outcomeId) : null;
  ensure(match && STAGE_SOURCES.includes(match[1]), `BonusStage ${String(event.outcomeId)} is not a bonus stage.`);
  const [, sourceType, sourceId] = match;
  const progress = run.progress;
  if (sourceType === 'Battle') {
    ensure(run.battle && typeof run.battle === 'object', `BonusStage ${event.outcomeId} without a committed battle record.`);
  } else {
    ensure(progress && typeof progress === 'object', `BonusStage ${event.outcomeId} without a committed progress record.`);
  }
  const granted = run.ledger.filter((e) => e.sourceType === sourceType && e.sourceId === sourceId);
  ensure(granted.length > 0, `BonusStage ${event.outcomeId} has no committed grants.`);
  if (sourceType === 'Perfect') {
    ensure(progress.perfect && progress.perfect.claimed === true && progress.perfect.target && progress.perfect.target.targetId === sourceId,
      `BonusStage ${event.outcomeId} is not the claimed Perfect target.`);
  } else if (sourceType === 'Legacy') {
    ensure(Array.isArray(progress.loadout) && progress.loadout.some((s) => s.itemId === sourceId), `BonusStage ${event.outcomeId} is not an equipped item.`);
  } else if (sourceType === 'Multiplier') {
    ensure(Number.isSafeInteger(progress.multiplierBasisPoints) && progress.multiplierBasisPoints > 0, `BonusStage ${event.outcomeId} without a multiplier.`);
  } else if (sourceType === 'Tier') {
    ensure(Number.isSafeInteger(progress.tierBonusBasisPoints) && progress.tierBonusBasisPoints > 0, `BonusStage ${event.outcomeId} without a tier bonus.`);
  } else if (sourceType === 'LevelUp') {
    ensure(Number.isSafeInteger(progress.levelAfter) && progress.levelAfter > progress.levelBefore, `BonusStage ${event.outcomeId} without a level gained.`);
  }
  return {
    stageId: event.outcomeId,
    sourceType,
    sourceId,
    label: stageLabel(sourceType, sourceId, progress),
    amounts: sumByType(granted),
    position: stoneCount - 1,
    timelineMs: event.atMs,
  };
}

/** A Legacy stone reveals the item it dropped; the item must be a committed drop of exactly that stone. */
function legacyRevealShow(event, run, stoneById) {
  const stone = stoneById.get(event.stoneInstanceId);
  ensure(stone && stone.position === event.position, `LegacyReveal for unknown stone ${event.stoneInstanceId}.`);
  const drops = run.progress && Array.isArray(run.progress.legacyDrops) ? run.progress.legacyDrops : [];
  const drop = drops.find((d) => d.stoneInstanceId === stone.instanceId && d.itemId === event.outcomeId);
  ensure(drop, `LegacyReveal ${String(event.outcomeId)} on ${stone.instanceId} is not a committed drop.`);
  return {
    position: stone.position,
    instanceId: stone.instanceId,
    itemId: drop.itemId,
    label: typeof drop.displayName === 'string' && drop.displayName !== '' ? drop.displayName : String(drop.itemId),
    surplusCharge: Number.isSafeInteger(drop.surplusCharge) && drop.surplusCharge > 0 ? drop.surplusCharge : 0,
    timelineMs: event.atMs,
  };
}

/**
 * @param {object} run ToppleResponse JSON from POST /api/v1/topple or GET /api/v1/topples/{runId}
 * @param {{ mode: string, fastSpeedFactor: number, timing: object }} options timing comes from the visual theme
 */
export function buildToppleScript(run, options) {
  ensure(run && typeof run === 'object', 'A run is required.');
  const speed = speedFor(options.mode, options.fastSpeedFactor);
  const timing = options.timing;
  const stones = run.stones;
  validateStones(stones);
  ensure(Array.isArray(run.ledger), 'The run has no ledger.');
  ensure(run.timeline && Array.isArray(run.timeline.events), 'The run has no timeline.');

  const stoneById = new Map(stones.map((s) => [s.instanceId, s]));
  const ledgerById = new Map();
  for (const entry of run.ledger) {
    ensure(typeof entry.entryId === 'string' && !ledgerById.has(entry.entryId), `Invalid or duplicate ledger entry ${entry.entryId}.`);
    ensure(Number.isSafeInteger(entry.amount) && entry.amount > 0, `Ledger entry ${entry.entryId} is not a positive grant.`);
    ledgerById.set(entry.entryId, entry);
  }

  const comboById = new Map();
  for (const combo of Array.isArray(run.combos) ? run.combos : []) {
    ensure(combo && typeof combo.achievementId === 'string' && !comboById.has(combo.achievementId), 'Invalid or duplicate combo.');
    comboById.set(combo.achievementId, combo);
  }

  // A stone can fire identically more than once (two Chains replay the same Fire), so the committed firings
  // are counted and every ChainReaction event uses up exactly one of them.
  const unshownFirings = new Map();
  for (const burst of Array.isArray(run.reactions) ? run.reactions : []) {
    ensure(burst && typeof burst.sourceStoneId === 'string' && Array.isArray(burst.targetPositions), 'Invalid committed reaction.');
    const key = firingKey(burst.sourceStoneId, burst.depth, burst.abilityId, burst.targetPositions);
    unshownFirings.set(key, (unshownFirings.get(key) || 0) + 1);
  }

  const events = run.timeline.events
    .map((event, index) => ({ event, index }))
    .sort((a, b) => a.event.atMs - b.event.atMs || a.index - b.index)
    .map((x) => x.event);

  const fallAt = new Array(stones.length).fill(null);
  const rewards = [];
  const combos = [];
  const reactions = [];
  const stages = [];
  const legacyReveals = [];
  const presented = new Set();
  const announced = new Set();
  const announcedStages = new Map();
  const revealedDrops = new Set();
  let charge = null;
  let attackCharge = null;
  let shieldGain = null;
  const committedBattle = run.battle && typeof run.battle === 'object' ? run.battle : null;
  const ignoredKinds = new Set();
  for (const event of events) {
    ensure(Number.isFinite(event.atMs) && event.atMs >= 0, 'Timeline times must be non-negative numbers.');
    switch (event.kind) {
      case 'StoneFall': {
        const stone = stoneById.get(event.stoneInstanceId);
        ensure(stone && stone.position === event.position, `StoneFall for unknown stone ${event.stoneInstanceId}.`);
        if (fallAt[stone.position] === null) {
          fallAt[stone.position] = event.atMs;
        }
        break;
      }
      case 'Reward':
      case 'MysteryReveal': {
        const entry = ledgerById.get(event.entryId);
        ensure(entry, `Timeline reward ${event.entryId} is not in the committed ledger.`);
        ensure(!presented.has(entry.entryId), `Ledger entry ${entry.entryId} would be presented twice.`);
        ensure(entry.rewardType === event.rewardType && entry.amount === event.amount, `Timeline reward ${entry.entryId} differs from the ledger.`);
        const mystery = event.kind === 'MysteryReveal';
        ensure(mystery === (entry.sourceType === 'Mystery'), `Timeline reward ${entry.entryId} has the wrong kind.`);
        if (STAGE_SOURCES.includes(entry.sourceType)) {
          // A progression grant belongs to no stone; it arrives with the bonus stage announced for its source.
          const stageId = `${entry.sourceType}:${entry.sourceId}`;
          ensure(event.stoneInstanceId == null, `Timeline reward ${entry.entryId} is a progression grant on a stone.`);
          ensure(announcedStages.get(stageId) === event.atMs, `Timeline reward ${entry.entryId} arrives without its bonus stage.`);
          presented.add(entry.entryId);
          rewards.push({
            entryId: entry.entryId,
            rewardType: entry.rewardType,
            amount: entry.amount,
            instanceId: null,
            position: stones.length - 1,
            mystery: false,
            outcomeId: null,
            stageId,
            timelineMs: event.atMs,
          });
          break;
        }
        ensure(entry.sourceId === event.stoneInstanceId && stoneById.has(entry.sourceId), `Timeline reward ${entry.entryId} has the wrong stone.`);
        presented.add(entry.entryId);
        rewards.push({
          entryId: entry.entryId,
          rewardType: entry.rewardType,
          amount: entry.amount,
          instanceId: entry.sourceId,
          position: stoneById.get(entry.sourceId).position,
          mystery,
          outcomeId: mystery ? event.outcomeId ?? null : null,
          timelineMs: event.atMs,
        });
        break;
      }
      case 'Summary':
        break;
      case 'ComboBonus': {
        const combo = comboById.get(event.outcomeId);
        ensure(combo, `ComboBonus ${event.outcomeId} is not a committed combo.`);
        ensure(!announced.has(combo.achievementId), `Combo ${combo.achievementId} would be announced twice.`);
        announced.add(combo.achievementId);
        combos.push(comboShow(combo, event, stoneById, stones.length, run.ledger));
        break;
      }
      case 'ChainReaction': {
        const reaction = reactionShow(event, stoneById, stones.length);
        const key = firingKey(reaction.instanceId, reaction.depth, reaction.abilityId, reaction.targetPositions);
        const left = unshownFirings.get(key) || 0;
        ensure(left > 0, `ChainReaction from ${reaction.instanceId} is not a committed reaction, or is shown twice.`);
        unshownFirings.set(key, left - 1);
        reactions.push(reaction);
        break;
      }
      case 'BonusStage': {
        const stage = stageShow(event, run, stones.length);
        ensure(!announcedStages.has(stage.stageId), `Bonus stage ${stage.stageId} would be announced twice.`);
        announcedStages.set(stage.stageId, event.atMs);
        stages.push(stage);
        break;
      }
      case 'ChargeAward': {
        const committed = run.progress && run.progress.charge ? run.progress.charge.total : 0;
        ensure(charge === null, 'The Charge award would be announced twice.');
        ensure(Number.isSafeInteger(event.amount) && event.amount > 0 && event.amount === committed, 'The Charge award differs from the committed award.');
        charge = { amount: event.amount, position: stones.length - 1, timelineMs: event.atMs };
        break;
      }
      case 'AttackCharge': {
        ensure(attackCharge === null, 'The attack charge would be announced twice.');
        ensure(committedBattle && committedBattle.chargeId && event.amount === committedBattle.multiplier && event.outcomeId === committedBattle.chargeId,
          'The attack charge differs from the committed battle record.');
        attackCharge = { multiplier: event.amount, position: stones.length - 1, timelineMs: event.atMs };
        break;
      }
      case 'ShieldGain': {
        ensure(shieldGain === null, 'The shield gain would be announced twice.');
        ensure(committedBattle && Number.isSafeInteger(event.amount) && event.amount > 0 && event.amount === committedBattle.shieldsAfter - committedBattle.shieldsBefore,
          'The shield gain differs from the committed battle record.');
        shieldGain = { amount: event.amount, shieldsAfter: committedBattle.shieldsAfter, position: stones.length - 1, timelineMs: event.atMs };
        break;
      }
      case 'LegacyReveal': {
        const reveal = legacyRevealShow(event, run, stoneById);
        ensure(!revealedDrops.has(reveal.instanceId), `Legacy drop of ${reveal.instanceId} would be revealed twice.`);
        revealedDrops.add(reveal.instanceId);
        legacyReveals.push(reveal);
        break;
      }
      default:
        ignoredKinds.add(String(event.kind));
    }
  }

  ensure(presented.size === ledgerById.size, 'The timeline does not present every committed ledger entry.');
  ensure(announced.size === comboById.size, 'The timeline does not announce every committed combo.');
  ensure([...unshownFirings.values()].every((left) => left === 0), 'The timeline does not show every committed reaction.');
  if (run.progress && typeof run.progress === 'object') {
    const drops = Array.isArray(run.progress.legacyDrops) ? run.progress.legacyDrops : [];
    ensure(revealedDrops.size === drops.length, 'The timeline does not reveal every committed Legacy drop.');
    const total = run.progress.charge ? run.progress.charge.total : 0;
    ensure((total > 0) === (charge !== null), 'The timeline does not announce the committed Charge award.');
  }
  if (committedBattle && run.timeline.timelineVersion >= 5) {
    ensure(Boolean(committedBattle.chargeId) === (attackCharge !== null), 'The timeline does not announce the committed attack charge.');
    ensure((committedBattle.shieldsAfter > committedBattle.shieldsBefore) === (shieldGain !== null), 'The timeline does not announce the committed shields.');
  }
  const totals = sumByType(rewards);
  if (run.ledgerSummary && Array.isArray(run.ledgerSummary.totals)) {
    const committed = sumByType(run.ledgerSummary.totals);
    ensure(JSON.stringify(committed) === JSON.stringify(totals), 'Presented rewards differ from the committed totals.');
  }

  // A stone without its own fall event (future timelines) falls one interval after its predecessor.
  const interval = Number.isFinite(run.timeline.stoneIntervalMs) ? run.timeline.stoneIntervalMs : 100;
  for (let i = 0; i < fallAt.length; i += 1) {
    if (fallAt[i] === null) {
      fallAt[i] = i === 0 ? 0 : fallAt[i - 1] + interval;
    }
  }

  const fallDuration = Number.isFinite(run.timeline.fallDurationMs) ? run.timeline.fallDurationMs : 300;
  const base = {
    runId: String(run.runId ?? ''),
    mode: options.mode,
    speed,
    stoneCount: stones.length,
    stones: stones.map((s) => ({ ...s })),
    rewards,
    combos,
    reactions,
    stages,
    legacyReveals,
    charge: charge ? charge.amount : 0,
    attackMultiplier: attackCharge ? attackCharge.multiplier : 0,
    shieldsGained: shieldGain ? shieldGain.amount : 0,
    totals,
    walletAfter: Array.isArray(run.wallet) ? run.wallet.map((w) => ({ ...w })) : [],
    ignoredKinds: Array.from(ignoredKinds).sort(),
  };

  if (speed === 0) {
    return deepFreeze({ ...base, durationMs: 0, fallDurationMs: 0, falls: [], cues: [] });
  }

  const intro = Math.round(timing.revealMs * speed);
  const at = (ms) => intro + Math.round(ms * speed);
  const scaledFall = Math.max(1, Math.round(fallDuration * speed));
  const cues = [];
  const add = (cue) => cues.push(cue);

  add({ kind: CueKind.CameraReveal, atMs: 0, durationMs: intro, fromPosition: stones.length - 1, toPosition: 0 });
  add({ kind: CueKind.StonePush, atMs: Math.max(0, at(fallAt[0]) - Math.round(timing.pushMs * speed)), position: 0, instanceId: stones[0].instanceId });

  const falls = stones.map((stone, i) => ({ position: i, instanceId: stone.instanceId, atMs: at(fallAt[i]), durationMs: scaledFall }));
  for (const fall of falls) {
    add({ kind: CueKind.StoneFall, atMs: fall.atMs, position: fall.position, instanceId: fall.instanceId, durationMs: fall.durationMs });
  }

  const firstOwnRewardAt = new Map();
  for (const reward of rewards) {
    const time = at(reward.timelineMs);
    const own = reward.instanceId !== null && OWN_REWARD_SOURCES.includes(ledgerById.get(reward.entryId).sourceType);
    if (own && (!firstOwnRewardAt.has(reward.position) || time < firstOwnRewardAt.get(reward.position))) {
      firstOwnRewardAt.set(reward.position, time);
    }
    if (reward.mystery) {
      const suspenseAt = Math.max(falls[reward.position].atMs, time - Math.round(timing.suspenseMs * speed));
      add({ kind: CueKind.MysterySuspense, atMs: suspenseAt, position: reward.position, instanceId: reward.instanceId, entryId: reward.entryId });
    }
    add({
      kind: reward.mystery ? CueKind.MysteryReveal : CueKind.Reward,
      atMs: time,
      position: reward.position,
      instanceId: reward.instanceId,
      entryId: reward.entryId,
      rewardType: reward.rewardType,
      amount: reward.amount,
      outcomeId: reward.outcomeId,
    });
  }

  for (const fall of falls) {
    const own = firstOwnRewardAt.get(fall.position);
    const time = own !== undefined ? Math.max(fall.atMs, own) : fall.atMs + Math.round(scaledFall * 0.6);
    add({ kind: CueKind.StonePower, atMs: time, position: fall.position, instanceId: fall.instanceId });
  }

  for (const reveal of legacyReveals) {
    add({
      kind: CueKind.LegacyReveal,
      atMs: Math.max(falls[reveal.position].atMs, at(reveal.timelineMs)),
      position: reveal.position,
      instanceId: reveal.instanceId,
      itemId: reveal.itemId,
      label: reveal.label,
      surplusCharge: reveal.surplusCharge,
    });
  }

  let lastCombo = 0;
  for (const combo of combos) {
    const time = at(combo.timelineMs);
    lastCombo = Math.max(lastCombo, time + Math.round(COMBO_HOLD_MS * speed));
    add({
      kind: CueKind.ComboBonus,
      atMs: time,
      position: combo.position,
      instanceId: combo.instanceId,
      achievementId: combo.achievementId,
      comboId: combo.comboId,
      family: combo.family,
      tier: combo.tier,
      positions: combo.positions,
      label: combo.label,
      amounts: combo.amounts,
    });
  }

  for (const reaction of reactions) {
    const time = at(reaction.timelineMs);
    if (reaction.depth >= 2) {
      lastCombo = Math.max(lastCombo, time + Math.round(COMBO_HOLD_MS * speed));
    }
    add({
      kind: CueKind.ChainReaction,
      atMs: time,
      position: reaction.position,
      instanceId: reaction.instanceId,
      sourcePosition: reaction.position,
      targetPositions: reaction.targetPositions,
      depth: reaction.depth,
      abilityId: reaction.abilityId,
    });
  }

  // Progression stages (Phase 4) come after the sequence, one banner at a time, like combos.
  for (const stage of stages) {
    const time = at(stage.timelineMs);
    lastCombo = Math.max(lastCombo, time + Math.round(COMBO_HOLD_MS * speed));
    add({
      kind: CueKind.BonusStage,
      atMs: time,
      position: stage.position,
      stageId: stage.stageId,
      sourceType: stage.sourceType,
      label: stage.label,
      amounts: stage.amounts,
    });
  }

  // Battle grants (continuation spec 2): an earned attack, then the shields gained; neither is a wallet grant.
  if (attackCharge) {
    const time = at(attackCharge.timelineMs);
    lastCombo = Math.max(lastCombo, time + Math.round(COMBO_HOLD_MS * speed));
    add({ kind: CueKind.AttackCharge, atMs: time, position: attackCharge.position, multiplier: attackCharge.multiplier });
  }

  if (shieldGain) {
    const time = at(shieldGain.timelineMs);
    lastCombo = Math.max(lastCombo, time + Math.round(COMBO_HOLD_MS * speed));
    add({ kind: CueKind.ShieldGain, atMs: time, position: shieldGain.position, amount: shieldGain.amount, shieldsAfter: shieldGain.shieldsAfter });
  }

  if (charge) {
    const time = at(charge.timelineMs);
    lastCombo = Math.max(lastCombo, time + Math.round(COMBO_HOLD_MS * speed));
    add({ kind: CueKind.ChargeAward, atMs: time, position: charge.position, amount: charge.amount });
  }

  const lastFall = falls[falls.length - 1];
  const lastReward = rewards.length > 0 ? Math.max(...rewards.map((r) => at(r.timelineMs))) : 0;
  const finaleAt = Math.max(Math.max(lastFall.atMs + Math.round(scaledFall * 0.5), lastReward) + Math.round(120 * speed), lastCombo);
  const finaleDuration = Math.round(timing.finaleMs * speed);
  add({ kind: CueKind.Finale, atMs: finaleAt, durationMs: finaleDuration, totals, charge: base.charge });
  add({ kind: CueKind.Summary, atMs: finaleAt + finaleDuration });

  const order = (cue) => KIND_ORDER.indexOf(cue.kind);
  const sorted = cues
    .map((cue, index) => ({ cue, index }))
    .sort((a, b) => a.cue.atMs - b.cue.atMs || order(a.cue) - order(b.cue) || (a.cue.position ?? 0) - (b.cue.position ?? 0) || a.index - b.index)
    .map((x) => x.cue);

  const durationMs = finaleAt + finaleDuration;
  const maxMs = options.mode === PresentationMode.Fast ? MAX_FAST_PRESENTATION_MS : MAX_NORMAL_PRESENTATION_MS;
  const script = { ...base, durationMs, fallDurationMs: scaledFall, falls, cues: sorted };
  // Scale every cue, fall and duration by the same factor, so order and shared times are preserved.
  if (durationMs > maxMs) {
    const factor = maxMs / durationMs;
    const time = (ms) => Math.round(ms * factor);
    const span = (ms) => Math.max(1, Math.round(ms * factor));
    return deepFreeze({
      ...script,
      speed: script.speed * factor,
      durationMs: Math.max(1, time(durationMs)),
      fallDurationMs: span(script.fallDurationMs),
      falls: falls.map((fall) => ({ ...fall, atMs: time(fall.atMs), durationMs: span(fall.durationMs) })),
      cues: sorted.map((cue) => ({
        ...cue,
        atMs: time(cue.atMs),
        ...(cue.durationMs === undefined ? {} : { durationMs: span(cue.durationMs) }),
      })),
    });
  }

  return deepFreeze(script);
}

/** PLACE: the stone is already drawn and persisted by the server; this only times its entrance. */
export function buildPlaceCue(stone, options) {
  ensure(stone && typeof stone.instanceId === 'string', 'A placed stone is required.');
  const speed = speedFor(options.mode, options.fastSpeedFactor);
  return deepFreeze({
    kind: CueKind.StoneEnter,
    instanceId: stone.instanceId,
    position: stone.position,
    durationMs: Math.round(options.timing.placeEntryMs * speed),
  });
}

