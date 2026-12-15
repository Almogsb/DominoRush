using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>
/// Continuation spec 2-5 and 13: ATTACK and SHIELD grants at TOPPLE, attack sessions, the timing game and its anti-cheat,
/// defender losses and shields under concurrency, revenge, and the currency ledger.
/// </summary>
internal static class BattleSpecs
{
    private static readonly HmacRandomStreamFactory Random = new(TestWorld.DefaultKey);

    private static GameConfig V5 => ConfigCases.Repo.Find("v5")!;

    private static BattleRules Rules => V5.Battle!;

    [Spec("BAT-01", "One charge per TOPPLE with ATTACK stones: the multiplier is the larger of the count step (Chain replays included) and the consecutive step, capped; Wilds and other stones never count")]
    public static void AttackMultiplier()
    {
        ToppleBattle Battle(params string[] ids) => Resolve(ids).Battle!;

        Check.True(Battle("Gold", "Gem", "Gold", "Wild", "Gold") is { Multiplier: 0, ChargeId: null, AttackStones: 0 }, "no ATTACK stone: no charge");
        Check.Equal(1, Battle("Attack", "Gold", "Gold", "Gold", "Gold").Multiplier, "1 ATTACK stone: x1");
        Check.Equal(2, Battle("Attack", "Gold", "Attack", "Gold", "Gold").Multiplier, "2 ATTACK stones apart: x2");
        Check.Equal(3, Battle("Attack", "Gold", "Attack", "Gold", "Attack").Multiplier, "3 apart: x3 by count");
        Check.Equal(4, Battle("Attack", "Attack", "Attack", "Gold", "Gold").Multiplier, "3 adjacent: x4 by the consecutive step");
        Check.Equal(6, Battle("Attack", "Attack", "Attack", "Attack", "Attack").Multiplier, "5 adjacent: x6");
        Check.Equal(6, Battle([.. Enumerable.Repeat("Attack", 12)]).Multiplier, "12 adjacent: capped at maxAttackMultiplier 6");

        var replayed = Battle("Gold", "Attack", "Chain", "Gold", "Gold");
        Check.True(replayed.Retriggers >= 1 && replayed.Multiplier == 2, $"a Chain replay of an ATTACK stone counts again: {replayed.Retriggers} replays, x{replayed.Multiplier}");
        Check.Equal(BattleStage.ChargeIdOf("run_bat"), Battle("Attack", "Gold", "Gold", "Gold", "Gold").ChargeId, "the charge id comes from the run id");
    }

    [Spec("BAT-02", "SHIELD stones add shields up to capacity and pay Coins beyond it; a charge with no room pays Coins; the timeline shows exactly the committed battle record")]
    public static void ShieldsAndOverflow()
    {
        var outcome = Resolve(["Shield", "Shield", "Shield", "Shield", "Shield"], new BattleSnapshot(1, 3, 0));
        var battle = outcome.Battle!;
        Check.Equal("5 1 3 30", $"{battle.ShieldsGranted} {battle.ShieldsBefore} {battle.ShieldsAfter} {battle.ShieldOverflowCoins}", "5 granted, 2 fit, 3 overflow at 10 Coins each");
        var shieldCoins = outcome.RewardLedger.Single(e => e.SourceType == LedgerSourceTypes.Battle);
        Check.Equal("Coins 30 shield False", $"{shieldCoins.RewardType} {shieldCoins.Amount} {shieldCoins.SourceId} {shieldCoins.IsGuaranteed}", "the overflow is one ledger entry of the run");
        Check.Equal(2L, outcome.AnimationTimeline.Events.Single(e => e.Kind == TimelineEventKinds.ShieldGain).Amount, "ShieldGain shows the shields added");

        var full = Resolve(["Attack", "Gold", "Gold", "Gold", "Gold"], new BattleSnapshot(0, 3, Rules.MaxAttackCharges)).Battle!;
        Check.True(full is { ChargeId: null, ChargeOverflowCoins: 25 }, "a charge with no room becomes chargeOverflowCoins");
        var commit = Commit(["Attack", "Shield", "Gold", "Gold", "Gold"]);
        Check.Empty(StateInvariants.Check(commit.Run), "run invariants");
        Check.Equal("1 1", $"{commit.State.Battle.Charges.Count} {commit.State.Battle.Shields}", "the commit adds the charge and the shield");
        Check.Equal(1, commit.Run.AnimationTimeline.Events.Count(e => e.Kind == TimelineEventKinds.AttackCharge), "one AttackCharge event");
    }

    [Spec("BAT-03", "The outcome hash seals the battle record; NORMAL, FAST and SKIP resolve identically; a battle-free config keeps no battle record")]
    public static void BattleHashAndModes()
    {
        var run = Commit(["Attack", "Attack", "Shield", "Gold", "Chain"]).Run;
        Check.Equal(run.OutcomeHash, OutcomeHasher.Compute(run), "the hash recomputes");
        Check.NotEqual(run.OutcomeHash, OutcomeHasher.Compute(run with { Battle = run.Battle! with { Multiplier = run.Battle.Multiplier + 1 } }), "the hash seals the multiplier");
        Check.NotEqual(run.OutcomeHash, OutcomeHasher.Compute(run with { Battle = run.Battle! with { ShieldsAfter = run.Battle.ShieldsAfter + 1 } }), "the hash seals the shields");
        Check.True(StateInvariants.Check(run with { Battle = run.Battle! with { ShieldsAfter = 9, MaxShields = 3 } }).Count > 0, "shields above capacity break the run invariants");

        var snapshot = Snapshot(["Attack", "Shield", "Gold", "Attack", "Gold"]);
        string first = JsonSerializer.Serialize(ToppleResolver.Resolve(snapshot, V5, "run_modes", Random));
        Check.Equal(first, JsonSerializer.Serialize(ToppleResolver.Resolve(snapshot, V5, "run_modes", Random)), "resolution is deterministic and has no animation mode input");
        var v4 = ConfigCases.Repo.Find("v4")!;
        Check.True(ToppleResolver.Resolve(SpecData.Snapshot(v4, ["Gold", "Gem", "Gold", "Gold", "Gold"]), v4, "run_v4", Random).Battle is null, "v4 sequences resolve without battles");
    }

    [Spec("BAT-04", "A TOPPLE grants its charge and shields exactly once: a retry with the same key changes nothing, and the audit verifies the battle group and the currency ledger")]
    public static async Task ToppleGrantsOnce()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await SetSequenceAsync(world, ["Attack", "Attack", "Attack", "Shield", "Gold"]);
        string key = world.NextKey("bat04");
        var first = Check.Ok(await world.ToppleAsync(key), "topple");
        var replay = Check.Ok(await world.ToppleAsync(key, expectedRevision: first.Revision - 1, sequenceId: first.SequenceId), "replay");
        Check.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(replay), "the replay is the stored answer");
        var state = world.State();
        Check.Equal("1 4 1", $"{state.Battle.Charges.Count} {state.Battle.Charges[0].Multiplier} {state.Battle.Shields}", "one x4 charge and one shield");
        Check.Equal(first.Battle!.ChargeId, state.Battle.Charges[0].ChargeId, "the stored charge is the run's");
        Check.True(state.Ledger.Recent.Count(t => t.Reason == LedgerReasons.Topple && t.Source == first.RunId) >= 1, "the TOPPLE is in the currency ledger");
        await ExpectAuditIntactAsync(world, world.PlayerId);
    }

    [Spec("BAT-05", "An attack on a practice rival: start locks the charge and freezes target, shields and seed; a PERFECT tap pays base x effective multiplier x 2 once; the session closes")]
    public static async Task AttackRival()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await EarnChargeAsync(world);
        var start = Check.Ok(await StartAsync(world), "start");
        var session = start.Session;
        Check.Equal(AttackTargetKinds.Rival, session.Target.Kind, "the single player attacks a practice rival");
        Check.Equal(0, start.ChargesLeft, "the charge is locked");
        Check.Fails(await StartAsync(world), GameErrorCode.NotReady, "a second session while one is open");

        long tap = PerfectTap(session.Pattern);
        world.Clock.Advance(TimeSpan.FromMilliseconds(tap + 50));
        long coins = world.State().Balance(Currencies.Coins);
        string key = world.NextKey("bat05");
        var result = Check.Ok(await SubmitAsync(world, session.SessionId, tap, key), "submit").Result;
        int factor = BattleMath.ShieldFactor(session.TargetShields, Rules.Shield);
        long expected = BattleMath.AttackReward(result.BaseReward, BattleMath.EffectiveMultiplier(session.Multiplier, factor), 20_000, Rules.Attack.MaxRewardPerAttack);
        Check.Equal($"PERFECT {expected}", $"{result.TimingZone} {result.AttackerReward}", "PERFECT pays x2 on the effective multiplier");
        Check.Equal(coins + expected, world.State().Balance(Currencies.Coins), "the wallet moved by exactly the reward");

        var replay = Check.Ok(await world.Host.Battle.SubmitAsync(world.PlayerId, key, start.Revision, session.SessionId, tap, CancellationToken.None), "replay");
        Check.Equal(expected, replay.Result.AttackerReward, "a retry returns the stored answer");
        Check.Fails(await SubmitAsync(world, session.SessionId, tap), GameErrorCode.SessionClosed, "a resolved session cannot be submitted again");
        Check.Fails(await StartAsync(world), GameErrorCode.NoAttackCharge, "the charge was used");
        Check.Equal(1, world.State().Ledger.Recent.Count(t => t.Reason == LedgerReasons.AttackReward), "one AttackReward transaction");
        Check.Equal(1, world.State().Battle.Cooldowns.Count(c => c.TargetId == session.Target.TargetId), "the rival is on cooldown");
        await ExpectAuditIntactAsync(world, world.PlayerId);
    }

    [Spec("BAT-06", "A real defender loses at most the capped amount and one shield once, even with concurrent submits; the shield snapshot sets the multiplier; revenge targets the attacker")]
    public static async Task RealDefender()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        string bob = await world.Host.EnsurePlayer.ExecuteAsync(new PlayerIdentity("dev", "bob"), CancellationToken.None);
        await SetAsync(world, bob, s => s with { Wallet = [new RewardAmount(Currencies.Coins, 1000)], Battle = s.Battle with { Shields = 2 } });
        await EarnChargeAsync(world);

        var start = Check.Ok(await StartAsync(world), "start");
        var session = start.Session;
        Check.Equal($"{AttackTargetKinds.Player} {bob} 2", $"{session.Target.Kind} {session.Target.TargetId} {session.TargetShields}", "the eligible real player is the target, with its shields frozen");

        // Two submits with different keys race: one resolves, the other finds the session closed or a newer revision.
        var results = await Task.WhenAll(
            SubmitAsync(world, session.SessionId, null, world.NextKey("race-a"), start.Revision),
            SubmitAsync(world, session.SessionId, null, world.NextKey("race-b"), start.Revision));
        Check.Equal(1, results.Count(r => r.IsSuccess), "exactly one submit resolves the session");
        var result = results.Single(r => r.IsSuccess).Value!.Result;
        long baseReward = result.BaseReward;
        Check.Equal($"MISS 1 {baseReward / 2}", $"{result.TimingZone} {result.ShieldsConsumed} {result.DefenderLoss}", "no tap is a MISS; one shield and half the base reward");
        Check.Equal(BattleMath.EffectiveMultiplier(session.Multiplier, 5_000), result.EffectiveMultiplierBasisPoints, "2 shields halve the multiplier (never below x1)");

        var defender = (await world.Host.Repository.LoadAsync(bob, CancellationToken.None))!.State;
        Check.Equal($"1 {1000 - (baseReward / 2)} 1 1", $"{defender.Battle.Shields} {defender.Balance(Currencies.Coins)} {defender.Battle.Incoming.Count} {defender.Battle.AttacksReceived}", "the defender was hit exactly once");
        Check.Equal(1, defender.Ledger.Recent.Count(t => t.Reason == LedgerReasons.AttackLoss && t.Amount == -(baseReward / 2)), "one AttackLoss transaction");
        await ExpectAuditIntactAsync(world, world.PlayerId);
        await ExpectAuditIntactAsync(world, bob);

        var line = defender.Battle.Log.Single();
        Check.True(BattleMath.CanRevenge(line, Rules, world.Clock.UtcNow), "the defender may take revenge");
        await SetAsync(world, bob, s => s with { Battle = s.Battle with { Charges = [new AttackCharge("charge_spec", 2, "run_spec", world.Clock.UtcNow)] } });
        var revenge = Check.Ok(await world.Host.Battle.StartAsync(bob, world.NextKey("revenge"), defender.Revision + 1, line.SessionId, CancellationToken.None), "revenge");
        Check.Equal(world.PlayerId, revenge.Session.Target.TargetId, "revenge targets the attacker, cooldown or not");
        var bobAfter = (await world.Host.Repository.LoadAsync(bob, CancellationToken.None))!.State;
        Check.True(bobAfter.Battle.Log.Single(l => l.SessionId == line.SessionId).RevengeTaken, "revenge is taken once");
    }

    [Spec("BAT-07", "Defender loss: a share of the base reward, at most a share of the balance and the daily cap, never below the protected floor; shield factor and reward floors and caps")]
    public static void LossAndCaps()
    {
        var d = Rules.Defender;
        Check.Equal(50L, BattleMath.DefenderLoss(100, 1000, 0, d), "half the base reward");
        Check.Equal(30L, BattleMath.DefenderLoss(100, 300, 0, d), "at most 10% of the balance");
        Check.Equal(0L, BattleMath.DefenderLoss(100, 200, 0, d), "nothing at or below the protected floor");
        Check.Equal(5L, BattleMath.DefenderLoss(100, 205, 0, d with { MaxLossPercentOfBalance = 100 }), "never below the protected floor");
        Check.Equal(10L, BattleMath.DefenderLoss(100, 100_000, 990, d), "the rest of the daily cap");
        Check.Equal(0L, BattleMath.DefenderLoss(100, 100_000, 0, d with { LossEnabled = false }), "losses can be switched off");

        var s = Rules.Shield;
        Check.Equal("10000 7500 2500 2500", string.Join(" ", new[] { 0, 1, 3, 6 }.Select(n => BattleMath.ShieldFactor(n, s))), "shield factor steps and floor");
        Check.Equal(10_000, BattleMath.EffectiveMultiplier(1, 2_500), "the effective multiplier never falls below x1");
        Check.Equal(Rules.Attack.MaxRewardPerAttack, BattleMath.AttackReward(10_000, 60_000, 20_000, Rules.Attack.MaxRewardPerAttack), "rewards are capped");
        Check.Equal("100 150 220 300 380", string.Join(" ", new[] { 1, 2, 3, 4, 5 }.Select(l => BattleMath.BaseReward(l, Rules.Attack))), "base reward by level, +80 per level above the table");
    }

    [Spec("TIM-01", "The timing marker is a pure integer function of the seed pattern and the elapsed time; zones are exact; impossible, late and expired taps are judged on the server")]
    public static void TimingMath()
    {
        var timing = Rules.Timing;
        for (long seed = 1; seed < 2_000_000_000_000; seed = (seed * 7) + 13)
        {
            var pattern = BattleMath.PatternOf(seed, timing);
            Check.True(pattern.PeriodMs >= timing.MinPeriodMs && pattern.PeriodMs <= timing.MaxPeriodMs && pattern.Direction is 1 or -1, "pattern within the configured bounds");
            for (int t = 0; t <= timing.DurationMs; t += 37)
            {
                int marker = BattleMath.MarkerAt(pattern, t);
                Check.True(marker is >= 0 and <= BattleMath.BarWidth, $"marker {marker} stays on the bar");
            }
        }

        var bounce = new TimingPattern(1000, 9000, 1, 3000);
        Check.Equal("9000 10000 9000 0 1000", string.Join(" ", new[] { 0, 100, 200, 1100, 1200 }.Select(t => BattleMath.MarkerAt(bounce, t))), "the marker bounces at both ends");
        Check.Equal("PERFECT PERFECT GREAT GREAT GOOD MISS", string.Join(" ", new[] { 5000, 5350, 5351, 4100, 6800, 6801 }.Select(m => BattleMath.ZoneOf(m, timing).Zone)), "zone boundaries");

        Check.Equal(GameErrorCode.InvalidTiming, BattleMath.CheckTap(timing.MinReactionMs - 1, 5000, timing)?.Code, "faster than a human");
        Check.Equal(GameErrorCode.InvalidTiming, BattleMath.CheckTap(timing.DurationMs + 1, 9000, timing)?.Code, "after the marker stopped");
        Check.Equal(GameErrorCode.InvalidTiming, BattleMath.CheckTap(1000, 1000 - timing.ClockSlackMs - 1, timing)?.Code, "later than the server observed");
        Check.True(BattleMath.CheckTap(1000, 1000 - timing.ClockSlackMs, timing) is null, "within the clock slack");

        var session = new AttackSession("atk_spec", new AttackCharge("c", 3, "r", TestWorld.Epoch), new AttackTarget(AttackTargetKinds.Rival, "rival-01", "R", 1), 0, 1, bounce,
            TestWorld.Epoch, TestWorld.Epoch.AddMilliseconds(timing.DurationMs + timing.GraceMs), AttackSessionStatus.Open) { BaseReward = 100 };
        var expired = Check.Ok(BattleMath.Judge(session, 500, session.ExpiresAt.AddMilliseconds(1), Rules), "expired");
        Check.True(expired is { TimingZone: TimingZones.Miss, TimedOut: true, TapMs: null } && expired.AttackerReward == 300, "an expired session is a MISS at x1 whatever the tap");
    }

    [Spec("TIM-02", "An impossible tap is refused and changes nothing; the session stays open, and after its timeout it resolves as MISS with the charge used once")]
    public static async Task TimingRefusalsKeepSession()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await EarnChargeAsync(world);
        var start = Check.Ok(await StartAsync(world), "start");
        world.Clock.Advance(TimeSpan.FromMilliseconds(500));
        var before = world.StateBytes();
        Check.Fails(await SubmitAsync(world, start.Session.SessionId, 50), GameErrorCode.InvalidTiming, "too fast");
        Check.Fails(await SubmitAsync(world, start.Session.SessionId, 2500), GameErrorCode.InvalidTiming, "later than the server observed");
        Check.True(before.AsSpan().SequenceEqual(world.StateBytes()), "refused taps change nothing");

        world.Clock.Advance(TimeSpan.FromMilliseconds(Rules.Timing.DurationMs + Rules.Timing.GraceMs));
        var result = Check.Ok(await SubmitAsync(world, start.Session.SessionId, 800), "expired submit").Result;
        Check.True(result is { TimingZone: TimingZones.Miss, TimedOut: true }, "the expired session resolves as MISS");
        Check.True(world.State().Battle is { ActiveSession: null, Charges.Count: 0 }, "the session is closed and the charge used");
        await ExpectAuditIntactAsync(world, world.PlayerId);
    }

    [Spec("ECO-01", "Every Coin and Gem change goes through the ledger: overdrafts are refused, Coins never become Gems, Gem packs apply once per key and the audit checks wallet against ledger")]
    public static async Task CurrencyLedger()
    {
        var state = PlayerFactory.Create(SpecData.PlayerId, "seq_eco", V5, TestWorld.Epoch) with { Wallet = [new RewardAmount(Currencies.Coins, 50)] };
        Check.Fails(Economy.Apply(state, [new CurrencyChange(Currencies.Coins, -60, LedgerReasons.MachineUpgrade, "x")], "eco-key-1", TestWorld.Epoch), GameErrorCode.NotEnoughCurrency, "overdraft");
        bool refused = false;
        try
        {
            Economy.Apply(state, [new CurrencyChange(Currencies.Gems, 5, LedgerReasons.GemPackCoins, "x")], "eco-key-2", TestWorld.Epoch);
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }

        Check.True(refused, "no reason turns Coins into Gems");
        Check.False(Economy.IsAllowed(Currencies.Coins, LedgerReasons.Purchase, 10), "money never buys Coins directly");

        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await SetAsync(world, world.PlayerId, s => s with { Wallet = [new RewardAmount(Currencies.Gems, 25)] });
        string key = world.NextKey("pack");
        long revision = world.State().Revision;
        var bought = Check.Ok(await world.Host.Economy.BuyGemPackAsync(world.PlayerId, key, revision, "coin-pouch", CancellationToken.None), "buy");
        var again = Check.Ok(await world.Host.Economy.BuyGemPackAsync(world.PlayerId, key, revision, "coin-pouch", CancellationToken.None), "retry");
        Check.Equal(JsonSerializer.Serialize(bought), JsonSerializer.Serialize(again), "a retry gets the stored answer");
        var after = world.State();
        Check.Equal("400 15 2", $"{after.Balance(Currencies.Coins)} {after.Balance(Currencies.Gems)} {after.Ledger.Count}", "10 Gems became 400 Coins once, as two transactions");
        Check.Ok(await world.Host.Economy.BuyGemPackAsync(world.PlayerId, world.NextKey("pack"), after.Revision, "coin-pouch", CancellationToken.None), "second pouch");
        Check.Fails(await world.Host.Economy.BuyGemPackAsync(world.PlayerId, world.NextKey("pack"), after.Revision + 1, "coin-pouch", CancellationToken.None), GameErrorCode.NotEnoughCurrency, "5 Gems left");
        var refill = Check.Ok(await world.Host.Economy.BuyGemPackAsync(world.PlayerId, world.NextKey("pack"), world.State().Revision, "turn-refill", CancellationToken.None), "a turn pack at full capacity");
        Check.Equal("10 40 30", $"{refill.TurnsGained} {refill.TurnWallet.Current} {refill.TurnWallet.Capacity}", "bonus turns exceed capacity");
        await ExpectAuditIntactAsync(world, world.PlayerId);
    }

    [Spec("BAT-08", "Attack endpoints: the Idempotency-Key is required, a player without a charge gets 422 NoAttackCharge, the log is readable")]
    public static async Task AttackEndpoints()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5, start: false);
        await using var server = await TestServer.StartAsync(world);
        long revision = (await server.BootstrapAsync())["revision"]!.GetValue<long>();
        string body = $"{{\"expectedRevision\":{revision}}}";
        var (noKey, _, _) = await server.SendAsync(() => server.PostAsync("/api/v1/attack/start", body, null));
        Check.Equal(400, noKey, "missing Idempotency-Key");
        var (noCharge, text, _) = await server.SendAsync(() => server.PostAsync("/api/v1/attack/start", body, "bat08-start-1"));
        Check.True(noCharge == 422 && text.Contains("NoAttackCharge", StringComparison.Ordinal), "no charge: " + text);
        var (extra, _, _) = await server.SendAsync(() => server.PostAsync("/api/v1/attack/submit", $"{{\"expectedRevision\":{revision},\"sessionId\":\"atk_x\",\"reward\":5}}", "bat08-submit-1"));
        Check.Equal(400, extra, "unknown fields (a client-chosen reward) are refused");
        var log = await server.Client.GetAsync("/api/v1/attack/log");
        Check.Equal(200, (int)log.StatusCode, "attack log");
    }

    private static ToppleSnapshot Snapshot(IEnumerable<string> ids, BattleSnapshot? battle = null) =>
        ProgressionSpecs.Snapshot(V5, ids, sequenceId: "seq_bat") with { Battle = battle ?? BattleSnapshot.Start(V5) };

    private static ToppleOutcome Resolve(IEnumerable<string> ids, BattleSnapshot? battle = null) =>
        ToppleResolver.Resolve(Snapshot(ids, battle), V5, "run_bat", Random);

    private static ToppleCommitResult Commit(IEnumerable<string> ids)
    {
        var snapshot = Snapshot(ids);
        return ProgressionSpecs.Commit(V5, snapshot, ToppleResolver.Resolve(snapshot, V5, "run_bat", Random));
    }

    /// <summary>The first tap time whose marker lands in the PERFECT zone.</summary>
    private static long PerfectTap(TimingPattern pattern)
    {
        for (long t = Rules.Timing.MinReactionMs; t <= Rules.Timing.DurationMs; t++)
        {
            if (BattleMath.ZoneOf(BattleMath.MarkerAt(pattern, t), Rules.Timing).Zone == TimingZones.Perfect)
            {
                return t;
            }
        }

        throw new InvalidOperationException("The pattern never crosses the PERFECT zone.");
    }

    private static Task<GameResult<AttackStartResponse>> StartAsync(TestWorld world) =>
        world.Host.Battle.StartAsync(world.PlayerId, world.NextKey("start"), world.State().Revision, null, CancellationToken.None);

    private static Task<GameResult<AttackSubmitResponse>> SubmitAsync(TestWorld world, string sessionId, long? tapMs, string? key = null, long? revision = null) =>
        world.Host.Battle.SubmitAsync(world.PlayerId, key ?? world.NextKey("submit"), revision ?? world.State().Revision, sessionId, tapMs, CancellationToken.None);

    /// <summary>A TOPPLE of three adjacent ATTACK stones: one x4 charge.</summary>
    private static async Task EarnChargeAsync(TestWorld world)
    {
        await SetSequenceAsync(world, ["Attack", "Attack", "Attack", "Gold", "Gold"]);
        Check.Ok(await world.ToppleAsync(), "topple with ATTACK stones");
    }

    /// <summary>Puts known stones into the player's active sequence (PLACE draws them at random).</summary>
    private static Task SetSequenceAsync(TestWorld world, IReadOnlyList<string> ids) =>
        SetAsync(world, world.PlayerId, s =>
        {
            string sequenceId = s.ActiveSequence.SequenceId;
            var stones = ids.Select((id, i) => SpecData.Stone(V5, id, sequenceId, i)).ToList();
            return s with { ActiveSequence = s.ActiveSequence with { ConfigVersion = V5.ConfigVersion, Stones = stones } };
        });

    /// <summary>Test setup outside the intents (no request in the audit, so the ledger check skips it).</summary>
    private static async Task SetAsync(TestWorld world, string playerId, Func<PlayerState, PlayerState> edit)
    {
        var document = (await world.Host.Repository.LoadAsync(playerId, CancellationToken.None))!;
        var state = edit(document.State) with { Revision = document.State.Revision + 1 };
        await world.Host.Repository.SaveAsync(document with { State = state }, document.State.Revision, CancellationToken.None);
    }

    private static async Task ExpectAuditIntactAsync(TestWorld world, string playerId)
    {
        var report = await world.Host.AuditVerifier.VerifyAsync(playerId, CancellationToken.None);
        Check.True(report.IsIntact, $"audit of {playerId}: {string.Join("; ", report.Issues.Select(i => $"{i.Code} {i.Message}"))}");
    }
}
