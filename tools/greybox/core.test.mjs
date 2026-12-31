import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import {
  MEANINGFUL,
  cheapestAffordableIndex,
  createSession,
  dailyCycle,
  grantCard,
  incomingWreck,
  push,
  reconcile,
  upgradeLandmark,
} from '../../prototype/tumble-greybox/core.js';

const here = path.dirname(fileURLToPath(import.meta.url));
const configPath = path.resolve(here, '..', '..', 'config', 'g0', 'tumble-config.v1.json');
const config = JSON.parse(fs.readFileSync(configPath, 'utf8'));

function median(values) {
  if (values.length === 0) return 0;
  const sorted = [...values].sort((a, b) => a - b);
  const mid = Math.floor(sorted.length / 2);
  return sorted.length % 2 === 0 ? (sorted[mid - 1] + sorted[mid]) / 2 : sorted[mid];
}

test('web proxy config lanes, policy and weights match the G0 contract', () => {
  assert.equal(config.configVersion, 'g0-tumble-v1');
  assert.equal(config.lanes.length, 3);
  for (const lane of config.lanes) {
    const total = Object.values(lane.weights).reduce((acc, value) => acc + value, 0);
    assert.equal(total, 100, `${lane.id} totals 100`);
    assert.ok(lane.weights.raid > 0 && lane.weights.wreck > 0 && lane.weights.jackpot > 0, `${lane.id} keeps cross-lane outcomes`);
  }
  assert.equal(config.lanePolicyBp.fortune + config.lanePolicyBp.relics + config.lanePolicyBp.guard, 10000);
});

test('web proxy FTUE script, first upgrade and prompts mirror the Unity/Node model', () => {
  const session = createSession(config, 20261224);
  const outcomes = [];
  let upgradePush = 0;
  for (let i = 1; i <= 5; i += 1) {
    const result = push(session, 'fortune');
    assert.equal(result.ok, true);
    outcomes.push(result.outcome);
    assert.equal(result.timeline[result.timeline.length - 1].kind, 'settled');
    const affordable = cheapestAffordableIndex(session);
    if (affordable >= 0 && upgradePush === 0) {
      const upgrade = upgradeLandmark(session, affordable);
      assert.equal(upgrade.ok, true);
      upgradePush = session.resolver.totalPushes;
    }
  }
  assert.deepEqual(outcomes, ['coinsMedium', 'coinsMedium', 'raid', 'relic', 'shield']);
  assert.equal(upgradePush, 2);
  assert.equal(session.firstRaidPush, 3);
  assert.equal(session.firstRelicPush, 4);
  assert.equal(session.firstShieldPush, 5);
  assert.equal(session.shields, 1);
  assert.ok(session.uniqueCards >= 1);
});

test('web proxy same seed is deterministic and a different seed differs', () => {
  const a = createSession(config, 77);
  const b = createSession(config, 77);
  const c = createSession(config, 78);
  let differs = false;
  for (let i = 0; i < 8; i += 1) {
    const ra = push(a, i % 2 === 0 ? 'fortune' : 'relics');
    const rb = push(b, i % 2 === 0 ? 'fortune' : 'relics');
    const rc = push(c, i % 2 === 0 ? 'fortune' : 'relics');
    assert.equal(ra.outcome, rb.outcome);
    assert.equal(ra.coins, rb.coins);
    assert.equal(ra.outcomeId, rb.outcomeId);
    if (ra.outcome !== rc.outcome || ra.coins !== rc.coins) differs = true;
    if (a.pushes <= 0) a.pushes = config.pushes.start;
    if (b.pushes <= 0) b.pushes = config.pushes.start;
    if (c.pushes <= 0) c.pushes = config.pushes.start;
  }
  assert.ok(differs, 'a different seed produces different results');
});

test('web proxy raid, wreck, incoming damage and repair rules hold', () => {
  const session = createSession(config, 9);
  push(session, 'fortune');
  push(session, 'fortune');
  const raid = push(session, 'fortune');
  assert.equal(raid.outcome, 'raid');
  assert.equal(raid.rewards.raid, true);
  assert.equal(raid.rewards.raidTargetId, 'sparring-1');
  assert.ok(raid.rewards.raidStolen <= config.rivals.stealCapCoins);
  assert.ok(session.rivals.every((rival) => rival.sparring));
  const wreck = incomingWreck(session);
  assert.equal(wreck.ok, true);
  assert.equal(wreck.blocked, false);
  assert.ok(session.landmarks[wreck.landmarkIndex].damaged);
  session.coins = 500;
  const repair = upgradeLandmark(session, wreck.landmarkIndex);
  assert.equal(repair.ok, true);
  assert.equal(repair.repaired, true);
  assert.equal(session.landmarks[wreck.landmarkIndex].damaged, false);
  assert.equal(session.coins, 500 - config.incoming.repairCoins + config.incoming.rebuildRewardCoins);
  session.shields = 1;
  const blocked = incomingWreck(session);
  assert.equal(blocked.blocked, true);
  assert.equal(session.shields, 0);
});

test('web proxy album dust, duplicates and crafting reconcile', () => {
  const session = createSession(config, 5);
  for (let i = 0; i < 160; i += 1) grantCard(session);
  assert.ok(session.uniqueCards <= session.cards.length);
  assert.ok(session.uniqueCards === session.cards.length || session.dust < config.album.craftCostDust);
  assert.equal(session.duplicates * config.album.duplicateDust, session.dust + session.crafted * config.album.craftCostDust);
});

test('web proxy 120 players x 14 days satisfy economy, caps, pity and reconciliation', () => {
  const players = 120;
  const days = 14;
  const completeDays = [];
  let maxMeaningful = 0;
  let maxBig = 0;
  let maxVisible = 0;
  let maxShields = 0;
  let maxSteal = 0;
  let minCoins = Infinity;
  let badReconcile = 0;
  let firstUpgradeAll = true;

  for (let p = 0; p < players; p += 1) {
    const session = createSession(config, (20261224 ^ Math.imul(p + 1, 0x9e3779b1)) >>> 0);
    let meaningfulGap = 0;
    let bigGap = 0;
    let visibleGap = 0;
    let completeDay = -1;
    let firstUpgradePush = 0;
    for (let day = 0; day < days; day += 1) {
      const pushesToday = config.sessions.perDay * config.sessions.pushesPerSession;
      for (let s = 0; s < config.sessions.perDay; s += 1) {
        session.pushes = config.pushes.start;
        const count = day === 0 && s === 0 ? config.pushes.ftuePushes : config.sessions.pushesPerSession;
        for (let k = 0; k < count; k += 1) {
          const result = push(session);
          assert.equal(result.ok, true);
          for (let e = 1; e < result.timeline.length; e += 1) assert.ok(result.timeline[e].t >= result.timeline[e - 1].t);
          let upgraded = false;
          for (;;) {
            const index = cheapestAffordableIndex(session);
            if (index < 0) break;
            const upgrade = upgradeLandmark(session, index);
            if (!upgrade.ok || upgrade.repaired) break;
            upgraded = true;
            if (!firstUpgradePush) firstUpgradePush = session.resolver.totalPushes;
            if (upgrade.worldCompleted && completeDay < 0) completeDay = day + ((s * config.sessions.pushesPerSession + k + 1) / pushesToday);
          }
          if (MEANINGFUL.includes(result.outcome)) meaningfulGap = 0; else meaningfulGap += 1;
          if (config.pity.bigMoments.includes(result.outcome)) bigGap = 0; else bigGap += 1;
          if (MEANINGFUL.includes(result.outcome) || upgraded) visibleGap = 0; else visibleGap += 1;
          maxMeaningful = Math.max(maxMeaningful, meaningfulGap);
          maxBig = Math.max(maxBig, bigGap);
          maxVisible = Math.max(maxVisible, visibleGap);
        }
      }
      dailyCycle(session);
    }
    if (completeDay >= 0) completeDays.push(completeDay);
    if (!firstUpgradePush || firstUpgradePush > 2) firstUpgradeAll = false;
    maxShields = Math.max(maxShields, session.maxShields);
    maxSteal = Math.max(maxSteal, session.maxRaidSteal);
    minCoins = Math.min(minCoins, session.minCoins);
    if (reconcile(session) !== 0) badReconcile += 1;
  }

  console.log(`  web core economy: ${players} players x ${days} days; world complete ${(100 * completeDays.length / players).toFixed(1)}%, median day ${median(completeDays).toFixed(1)}; gaps meaningful/big/visible ${maxMeaningful}/${maxBig}/${maxVisible}`);
  assert.ok(firstUpgradeAll, 'all players upgrade within two pushes');
  assert.ok(maxMeaningful <= config.pity.meaningfulWithinPushes - 1, `meaningful gap ${maxMeaningful}`);
  assert.ok(maxBig <= config.acceptance.maxPushesBetweenBigMoments, `big gap ${maxBig}`);
  assert.ok(maxVisible <= config.acceptance.maxPushesWithoutVisibleProgress, `visible gap ${maxVisible}`);
  assert.ok(maxShields <= config.shields.cap);
  assert.ok(maxSteal <= config.rivals.stealCapCoins);
  assert.ok(minCoins >= 0);
  assert.equal(badReconcile, 0);
  assert.ok(completeDays.length * 2 >= players, `completion ${completeDays.length}/${players}`);
  assert.ok(median(completeDays) <= config.acceptance.worldCompletionMedianDaysMax);
});
