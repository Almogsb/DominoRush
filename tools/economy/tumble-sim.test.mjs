import test from 'node:test';
import assert from 'node:assert/strict';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import {
  FLOW_BUCKETS,
  OUTCOMES,
  loadConfig,
  runSimulation,
  validateConfig,
} from './tumble-sim.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const configPath = path.resolve(here, '..', '..', 'config', 'g0', 'tumble-config.v1.json');

function baseConfig() {
  return loadConfig(configPath);
}

function clone(value) {
  return JSON.parse(JSON.stringify(value));
}

test('G0 Tumble config is valid and every lane keeps raid, wreck and jackpot possible', () => {
  const config = baseConfig();
  assert.deepEqual(validateConfig(config), []);
  assert.equal(config.lanes.length, 3);
  for (const lane of config.lanes) {
    const total = OUTCOMES.reduce((acc, outcome) => acc + lane.weights[outcome], 0);
    assert.equal(total, 100, `${lane.id} weights total 100`);
    assert.ok(lane.weights.raid > 0, `${lane.id} has raid weight`);
    assert.ok(lane.weights.wreck > 0, `${lane.id} has wreck weight`);
    assert.ok(lane.weights.jackpot > 0, `${lane.id} has jackpot weight`);
  }
});

test('config validation rejects broken lane weights, missing lanes and non-rising steps', () => {
  const brokenWeights = clone(baseConfig());
  brokenWeights.lanes[0].weights.raid += 1;
  assert.ok(validateConfig(brokenWeights).some((message) => message.includes('must total 100')));

  const noWreck = clone(baseConfig());
  noWreck.lanes[1].weights.wreck = 0;
  noWreck.lanes[1].weights.coinsSmall += 5;
  assert.ok(validateConfig(noWreck).some((message) => message.includes('wreck outcomes possible')));

  const missingLane = clone(baseConfig());
  missingLane.lanes = missingLane.lanes.slice(0, 2);
  assert.ok(validateConfig(missingLane).some((message) => message.includes('exactly three lanes')));

  const badSteps = clone(baseConfig());
  badSteps.worlds[0].landmarks[0].steps = [150, 100, 800, 1500];
  assert.ok(validateConfig(badSteps).some((message) => message.includes('steps must rise')));
});

test('same seed reproduces identical metrics and acceptance', () => {
  const config = baseConfig();
  const first = runSimulation(config, { players: 120, days: 10, seed: 424242 });
  const second = runSimulation(config, { players: 120, days: 10, seed: 424242 });
  assert.deepEqual(first, second);
  const other = runSimulation(config, { players: 120, days: 10, seed: 424243 });
  assert.notDeepEqual(first.metrics.outcomeCounts, other.metrics.outcomeCounts);
});

test('default G0 economy passes every acceptance check', () => {
  const config = baseConfig();
  const result = runSimulation(config, { players: 500, days: 14, seed: 20261224 });
  const failed = result.acceptance.checks.filter((check) => !check.passed);
  assert.deepEqual(failed, [], `failed checks: ${failed.map((check) => `${check.id} (${check.detail})`).join('; ')}`);
  assert.equal(result.acceptance.passed, true);
});

test('FTUE guarantees first upgrade, raid, relic and shield inside the scripted window', () => {
  const config = baseConfig();
  const { metrics } = runSimulation(config, { players: 200, days: 7, seed: 7 });
  assert.ok(metrics.firstUpgradePushMax <= config.acceptance.minFtueFirstUpgradeWithinPushes);
  assert.ok(metrics.firstUpgradePushMedian <= 2);
  assert.ok(metrics.firstRaidMaxPush <= config.pity.firstRaidWithinPushes);
  assert.ok(metrics.firstShieldMaxPush <= config.pity.firstShieldWithinPushes);
  assert.ok(metrics.firstRelicMaxPush <= config.pushes.ftuePushes);
  assert.equal(metrics.firstUpgradeWithinFtueShareBp, 10000);
});

test('pity, caps and wallet invariants hold for every simulated player', () => {
  const config = baseConfig();
  const { metrics } = runSimulation(config, { players: 300, days: 14, seed: 99 });
  assert.ok(metrics.maxPushesWithoutVisibleProgress <= config.acceptance.maxPushesWithoutVisibleProgress);
  assert.ok(metrics.maxPushesBetweenMeaningful <= config.pity.meaningfulWithinPushes);
  assert.ok(metrics.maxPushesBetweenBigMoments <= config.acceptance.maxPushesBetweenBigMoments);
  assert.ok(metrics.maxShieldsHeld <= config.shields.cap);
  assert.ok(metrics.maxRaidSteal <= config.rivals.stealCapCoins);
  assert.ok(metrics.minCoinsBalance >= 0);
  assert.equal(metrics.reconciliationError, 0);
});

test('lanes bias outcomes without removing cross-lane possibilities', () => {
  const base = baseConfig();
  const fortune = clone(base);
  fortune.lanePolicyBp = { fortune: 10000, relics: 0, guard: 0 };
  const relics = clone(base);
  relics.lanePolicyBp = { fortune: 0, relics: 10000, guard: 0 };
  const guard = clone(base);
  guard.lanePolicyBp = { fortune: 0, relics: 0, guard: 10000 };

  const f = runSimulation(fortune, { players: 150, days: 4, seed: 11 }).metrics;
  const r = runSimulation(relics, { players: 150, days: 4, seed: 11 }).metrics;
  const g = runSimulation(guard, { players: 150, days: 4, seed: 11 }).metrics;

  const coins = (m) => m.outcomeCounts.coinsSmall + m.outcomeCounts.coinsMedium + m.outcomeCounts.coinsLarge;
  assert.ok(coins(f) > coins(r), 'Fortune gives more coin outcomes than Relics');
  assert.ok(r.outcomeCounts.relic > f.outcomeCounts.relic, 'Relics gives more relic cards than Fortune');
  assert.ok(g.outcomeCounts.shield > f.outcomeCounts.shield, 'Guard gives more shields than Fortune');
  assert.ok(f.outcomeCounts.raid > 0 && f.outcomeCounts.wreck > 0, 'Fortune still rolls raids and wrecks');
  assert.ok(r.outcomeCounts.raid > 0 && r.outcomeCounts.wreck > 0, 'Relics still rolls raids and wrecks');
  assert.ok(g.outcomeCounts.raid > 0 && g.outcomeCounts.wreck > 0, 'Guard still rolls raids and wrecks');
});

test('coin flow mix stays inside the configured target bands', () => {
  const config = baseConfig();
  const { metrics } = runSimulation(config, { players: 400, days: 14, seed: 20261224 });
  for (const bucket of FLOW_BUCKETS) {
    const [low, high] = config.acceptance.coinFlowBandsBp[bucket];
    assert.ok(metrics.coinFlowBp[bucket] >= low && metrics.coinFlowBp[bucket] <= high, `${bucket} share ${metrics.coinFlowBp[bucket]} within [${low}, ${high}]`);
  }
  const shareTotal = Object.values(metrics.coinFlowBp).reduce((acc, value) => acc + value, 0);
  assert.ok(shareTotal >= 9990 && shareTotal <= 10010, `flow shares sum to ${shareTotal}`);
});

test('world one completes in the target window for the simulated engaged player', () => {
  const config = baseConfig();
  const { metrics } = runSimulation(config, { players: 300, days: 14, seed: 20261224 });
  assert.ok(metrics.worldCompletionShareBp >= 5000, `completion share ${metrics.worldCompletionShareBp}`);
  assert.ok(metrics.medianWorldCompleteDay <= config.acceptance.worldCompletionMedianDaysMax, `median day ${metrics.medianWorldCompleteDay}`);
});
