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
  evaluateAcceptance,
} from './tumble-sim-v2.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, '..', '..');
const configPath = path.join(repo, 'config', 'g0', 'tumble-config.v2.json');
const resourcesPath = path.join(repo, 'unity', 'DominoRushTumble', 'Assets', 'Resources', 'tumble-config.v2.json');
const streamingPath = path.join(repo, 'unity', 'DominoRushTumble', 'Assets', 'StreamingAssets', 'tumble-config.v2.json');

function baseConfig() {
  return loadConfig(configPath);
}

function clone(value) {
  return JSON.parse(JSON.stringify(value));
}

test('v2 config is valid, has six worlds, charged weights and Unity copies are byte-identical', () => {
  const config = baseConfig();
  assert.deepEqual(validateConfig(config), []);
  assert.equal(config.schemaVersion, 2);
  assert.equal(config.configVersion, 'g0-tumble-v2');
  assert.equal(config.worlds.length, 6);
  assert.equal(config.lanes.length, 3);
  assert.equal(config.charge.max, 5);
  for (const lane of config.lanes) {
    for (const table of ['weights', 'chargedWeights']) {
      const total = OUTCOMES.reduce((acc, outcome) => acc + lane[table][outcome], 0);
      assert.equal(total, 100, `${lane.id} ${table} totals 100`);
      assert.ok(lane[table].raid > 0 && lane[table].wreck > 0 && lane[table].jackpot > 0, `${lane.id} ${table} keeps raid/wreck/jackpot`);
    }
    const chargedBig = ['coinsLarge', 'raid', 'wreck', 'jackpot'].reduce((acc, outcome) => acc + lane.chargedWeights[outcome], 0);
    assert.ok(chargedBig >= 60, `${lane.id} charged big moments >= 60%`);
  }
  assert.equal(config.raid.targetChoiceCount, 3);
  assert.equal(config.pass.tiers, 30);
  assert.equal(config.ads.interstitials, false);
  const raw = JSON.stringify(config);
  assert.equal(JSON.stringify(loadConfig(resourcesPath)), raw, 'Resources copy matches config/g0');
  assert.equal(JSON.stringify(loadConfig(streamingPath)), raw, 'StreamingAssets copy matches config/g0');
});

test('v2 validation rejects broken charged weights, worlds, charge, pass and interstitial ads', () => {
  const broken = clone(baseConfig());
  broken.lanes[0].chargedWeights.raid += 1;
  assert.ok(validateConfig(broken).some((m) => m.includes('chargedWeights must total 100')));
  const noWorld2 = clone(baseConfig());
  noWorld2.worlds = noWorld2.worlds.slice(0, 1);
  assert.ok(validateConfig(noWorld2).some((m) => m.includes('two worlds')));
  const noCharge = clone(baseConfig());
  noCharge.charge.max = 0;
  assert.ok(validateConfig(noCharge).some((m) => m.includes('charge.max')));
  const badPass = clone(baseConfig());
  badPass.pass.tiers = 20;
  assert.ok(validateConfig(badPass).some((m) => m.includes('pass.tiers')));
  const ads = clone(baseConfig());
  ads.ads.interstitials = true;
  assert.ok(validateConfig(ads).some((m) => m.includes('interstitials')));
});

test('same seed reproduces identical v2 metrics and acceptance', () => {
  const config = baseConfig();
  const first = runSimulation(config, { players: 80, days: 10, seed: 424242 });
  const second = runSimulation(config, { players: 80, days: 10, seed: 424242 });
  assert.deepEqual(first, second);
  assert.equal(first.metrics.reconcileBad, 0);
  assert.ok(first.metrics.minCoins >= 0);
  assert.ok(first.metrics.maxShields <= config.shields.cap);
  assert.ok(first.metrics.maxSteal <= config.rivals.stealCapCoins);
});

test('a different seed changes outcomes while reconciliation still holds', () => {
  const config = baseConfig();
  const a = runSimulation(config, { players: 40, days: 7, seed: 1 });
  const b = runSimulation(config, { players: 40, days: 7, seed: 2 });
  assert.notDeepEqual(a.metrics.faucets, b.metrics.faucets);
  assert.equal(a.metrics.reconcileBad, 0);
  assert.equal(b.metrics.reconcileBad, 0);
});

test('charge meter fires every fifth push after the FTUE and charged pushes are big-moment rich', () => {
  const config = baseConfig();
  const result = runSimulation(config, { players: 150, days: 7, seed: 99 });
  assert.ok(result.metrics.chargedFrequency >= 0.17 && result.metrics.chargedFrequency <= 0.23, 'charged frequency ' + result.metrics.chargedFrequency);
  assert.ok(result.metrics.chargedBigMomentRate >= 0.6, 'charged big moment rate ' + result.metrics.chargedBigMomentRate);
  const ftue = config.ftue.script.map((s) => s.outcome);
  assert.deepEqual(ftue, ['coinsMedium', 'coinsMedium', 'raid', 'relic', 'shield']);
});

test('evaluation fails when a coin band is pushed outside its range', () => {
  const config = baseConfig();
  const result = runSimulation(config, { players: 60, days: 7, seed: 7 });
  const metrics = clone(result.metrics);
  metrics.mixBp.tumble = 9000;
  const checks = evaluateAcceptance(config, metrics);
  const tumble = checks.find((c) => c.id === 'flow-tumble');
  assert.equal(tumble.pass, false);
});

test('v2 acceptance bands pass on the default cohort configuration', () => {
  const config = baseConfig();
  const result = runSimulation(config, { players: 600, days: 14, seed: 20261224 });
  assert.equal(result.acceptancePassed, true, JSON.stringify(result.checks.filter((c) => !c.pass)));
  const m = result.metrics;
  const bands = config.acceptance.coinFlowBandsBp;
  for (const bucket of FLOW_BUCKETS) {
    assert.ok(m.mixBp[bucket] >= bands[bucket][0] && m.mixBp[bucket] <= bands[bucket][1], bucket + ' band ' + m.mixBp[bucket]);
  }
  assert.ok(m.worldCompleteMedianDays >= config.acceptance.worldCompletionMedianDaysMinTenths / 10, 'median min');
  assert.ok(m.worldCompleteMedianDays <= config.acceptance.worldCompletionMedianDaysMaxTenths / 10, 'median max');
  assert.ok(m.p90OverMedian <= config.acceptance.p90MedianBalanceMaxTenths / 10, 'p90/median');
  assert.ok(m.maxMeaningfulGap <= config.acceptance.maxPushesBetweenMeaningfulOutcomes);
  assert.ok(m.maxBigGap <= config.acceptance.maxPushesBetweenBigMoments);
  assert.ok(m.maxVisibleGap <= config.acceptance.maxPushesWithoutVisibleProgress);
  assert.ok(m.raidFlow >= 0.12 && m.raidFlow <= 0.18, 'raid flow');
});
