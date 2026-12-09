using System.Globalization;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Endless progression (ADR-0015): levels never end, and the Topple Multiplier cap rises with the level.</summary>
internal static class EndlessProgressionSpecs
{
    private static readonly HmacRandomStreamFactory Random = new(TestWorld.DefaultKey);

    private static GameConfig V5 => ConfigCases.Repo.Find("v5")!;

    [Spec("LVL-02", "Levels never end: after the listed thresholds the level curve adds a level for every step, each step costing more, solved exactly without a top level")]
    public static void LevelsNeverEnd()
    {
        var rules = V5.Progression;
        Check.Equal("300 100", Text(rules.LevelCurve!.StepCharge, rules.LevelCurve.StepIncrease), "v5 curve");
        Check.Equal(int.MaxValue, ChargeMath.MaxLevel(rules), "no highest level");

        // Listed: 2 at 40, 3 at 150, 4 at 350; then 350 + 300 = 650, + 400 = 1050, + 500 = 1550.
        Check.Equal("40 150 350 650 1050 1550", string.Join(" ", Enumerable.Range(2, 6).Select(l => ChargeMath.ThresholdOf(rules, l))), "thresholds of levels 2-7");
        foreach (var (charge, level) in new[] { (0L, 1), (39L, 1), (349L, 3), (350L, 4), (649L, 4), (650L, 5), (1049L, 5), (1050L, 6), (1550L, 7) })
        {
            Check.Equal(level, ChargeMath.LevelFor(rules, charge), string.Create(CultureInfo.InvariantCulture, $"level at {charge} lifetime Charge"));
        }

        int previousLevel = 1;
        long previousStep = 0;
        for (int level = 2; level <= 2_000; level++)
        {
            long threshold = ChargeMath.ThresholdOf(rules, level)!.Value;
            long step = threshold - ChargeMath.ThresholdOf(rules, level - 1)!.Value;
            Check.True(step > 0 && (level <= 5 || step >= previousStep), $"level {level}: every level costs Charge, and curve levels never get cheaper");
            Check.Equal(level, ChargeMath.LevelFor(rules, threshold), $"level {level} is reached exactly at its threshold");
            Check.Equal(level - 1, ChargeMath.LevelFor(rules, threshold - 1), $"one Charge short of level {level}");
            Check.Equal(level, ChargeMath.NextLevel(rules, level - 1)!.Level, $"the next level after {level - 1}");
            previousStep = step;
            previousLevel = level;
        }

        Check.Equal(2_000, previousLevel, "2,000 levels checked");
        int huge = ChargeMath.LevelFor(rules, long.MaxValue);
        Check.True(huge > 1_000_000 && huge < int.MaxValue, "the largest lifetime Charge reaches a finite level, without overflow");
        Check.Equal(huge, ChargeMath.LevelFor(rules, ChargeMath.ThresholdOf(rules, huge)!.Value), "that level's threshold is exact");
        Check.True(ChargeMath.NextLevel(rules, 1_000_000) is not null, "a millionth level still has a next level");

        var listedOnly = rules with { LevelCurve = null };
        Check.Equal(4, ChargeMath.LevelFor(listedOnly, 1_000_000), "without a curve the last listed level is the top (v4 behaviour)");
        Check.True(ChargeMath.NextLevel(listedOnly, 4) is null, "and has no next level");

        Check.Empty(GameConfigValidator.Validate(V5).Select(i => $"{i.Path} {i.Message}"), "v5 is valid");
        var magnetLate = V5 with { Stones = [.. V5.Stones.Select(s => s.Id == "Magnet" ? s with { UnlockLevel = 9 } : s)] };
        Check.Empty(GameConfigValidator.Validate(magnetLate).Select(i => i.Path).Where(p => p.EndsWith(".unlockLevel", StringComparison.Ordinal)), "with a curve a stone may unlock above the listed levels");
        ConfigCases.ExpectSemanticIssue(
            GameConfigValidator.Validate(V5 with { Progression = rules with { LevelCurve = rules.LevelCurve with { StepCharge = 0 } } }),
            "progression.levelCurve.stepCharge", "a free level");
    }

    [Spec("MUL-02", "The Topple Multiplier cap rises by its step per level above the start: a TOPPLE raises the multiplier up to the cap of the level it reaches, and never lowers it")]
    public static void MultiplierCapRisesWithLevel()
    {
        var config = V5;
        var rules = config.Progression;
        Check.Equal("5000 100", Text(rules.Multiplier!.MaxBonusBasisPoints, rules.Multiplier.MaxBonusPerLevelBasisPoints), "v5: x1.5 at level 1, +1% per level");
        Check.Equal("5000 5300 14900", Text(ChargeMath.MultiplierCap(rules, 1), ChargeMath.MultiplierCap(rules, 4), ChargeMath.MultiplierCap(rules, 100)), "caps at levels 1, 4 and 100");
        Check.Equal(ChargeMath.MultiplierSafetyCapBasisPoints, ChargeMath.MultiplierCap(rules, int.MaxValue), "a technical ceiling, far above play, keeps the math exact");

        string[] combo = ["Gold", "Gold", "Gold", "Gem", "Gem"];
        int After(int level, long lifetime, int before) =>
            ToppleResolver.Resolve(
                ProgressionSpecs.Snapshot(config, combo, ProgressSnapshot.Start(config) with { Level = level, LifetimeCharge = lifetime, MultiplierBonusBasisPoints = before }),
                config,
                "run_mul2",
                Random).Progress!.MultiplierAfterBasisPoints;

        Check.Equal(5000, After(1, 0, 4900), "level 1: capped at x1.5");
        Check.Equal(5200, After(4, 349, 5000), "level 4: a step above x1.5");
        Check.Equal(5300, After(4, 349, 5250), "capped at the level 4 cap");
        Check.Equal(5400, After(4, 640, 5300), "the TOPPLE that reaches level 5 may use the level 5 cap");
        Check.Equal(9000, After(1, 0, 9000), "a multiplier above the cap is never lowered");
        ConfigCases.ExpectSemanticIssue(
            GameConfigValidator.Validate(config with { Progression = rules with { Multiplier = rules.Multiplier with { MaxBonusPerLevelBasisPoints = -1 } } }),
            "progression.multiplier.maxBonusPerLevelBasisPoints", "a cap that falls with the level");
    }

    [Spec("LEG-04", "Legacy cards: a new card is level 1, duplicates are copies and enough copies raise the level without end; every level adds, with diminishing returns after the full-strength level; v4 keeps capped ranks")]
    public static void LegacyCardsNeverEnd()
    {
        var config = V5;
        var rules = config.Legacy!;
        Check.Equal("1 1", Text(rules.Cards!.CopiesBase, rules.Cards.CopiesIncrease), "v5: level L needs L copies for the next level");
        var golden = rules.FindItem("GoldenLegacy")!;

        var path = new List<string>();
        (int Rank, int Copies, int Surplus) card = (0, 0, 0);
        for (int n = 0; n < 11; n++)
        {
            card = LegacyItems.Collect(rules, golden, card.Rank, card.Copies);
            Check.Equal(0, card.Surplus, "a card never turns into surplus Charge");
            path.Add($"{card.Rank}.{card.Copies}");
        }

        Check.Equal("1.0 2.0 2.1 3.0 3.1 3.2 4.0 4.1 4.2 4.3 5.0", string.Join(" ", path), "new, then 1, 2, 3, 4 copies per level");
        var v4 = ConfigCases.Repo.Find("v4")!;
        Check.Equal("3 0 8", Text(LegacyItems.Collect(v4.Legacy!, v4.Legacy!.FindItem("GoldenLegacy")!, 3, 0).Rank, 0, LegacyItems.Collect(v4.Legacy!, v4.Legacy!.FindItem("GoldenLegacy")!, 3, 0).Surplus), "v4: the highest rank still becomes 8 Charge");

        Check.Equal("5 10 15 18 22 29", string.Join(" ", new[] { 1, 2, 3, 4, 6, 100 }.Select(l => LegacyItems.Scaled(golden.Effect.PercentPerRank!.Value, golden, l, config))), "Golden: +5% per level to level 3, then diminishing");
        long previous = 0;
        for (int level = 1; level <= 5_000; level++)
        {
            long value = LegacyItems.Scaled(golden.Effect.PercentPerRank!.Value, golden, level, config);
            Check.True(value >= previous && value < 30, $"level {level}: never weaker than the level below and always under twice the full strength");
            previous = value;
        }

        Check.Equal(15, LegacyItems.Scaled(5, golden, 9, v4), "v4: the full-strength level is the cap");
        Check.True(LegacyItems.Describe(golden, 4, config).Contains("+18%", StringComparison.Ordinal), "the description shows the level's value");

        // Through the TOPPLE: every owned card at level 3 (it needs 3 copies), so the revealed card gains one copy.
        var owned = rules.Items.Select(i => new LegacyItemStack(i.Id, 3)).ToList();
        string[] stones = ["Legacy", "Gold", "Gold", "Gold", "Gold"];
        var snapshot = ProgressionSpecs.Snapshot(config, stones, ProgressSnapshot.Start(config) with { Level = 2, Inventory = owned });
        var outcome = ToppleResolver.Resolve(snapshot, config, "run_leg4", Random);
        var drop = outcome.Progress!.LegacyDrops.Single();
        Check.Equal("3 3 0 0 1", Text(drop.RankBefore, drop.RankAfter, drop.SurplusCharge, drop.CopiesBefore, drop.CopiesAfter), "a duplicate adds one copy and no Charge");
        Check.Equal(0, outcome.Progress.Charge.Legacy, "no surplus Charge");
        var commit = ProgressionSpecs.Commit(config, snapshot, outcome);
        Check.Empty(StateInvariants.Check(commit.Run), "run invariants accept a copy");
        var stack = commit.State.Inventory.Single(i => i.ItemId == drop.ItemId);
        Check.Equal("3 1", Text(stack.Rank, stack.Copies), "the inventory keeps the copy");
        var forged = commit.Run with { Progress = commit.Run.Progress! with { LegacyDrops = [drop with { CopiesAfter = 2 }] } };
        Check.True(StateInvariants.Check(forged).Any(v => v.Contains("card copy", StringComparison.Ordinal)), "two copies from one stone are refused");
    }

    private static string Text(params object?[] values) =>
        string.Join(" ", values.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)));

    private static GameConfig V6 => ConfigCases.Repo.Find("v6")!;

    private static string Amounts(IEnumerable<RewardAmount> amounts) =>
        string.Join(" ", WalletMath.Sum(amounts).Select(a => string.Create(CultureInfo.InvariantCulture, $"{a.RewardType}={a.Amount}")));

    private static string Granted(ToppleOutcome outcome, string sourceType) =>
        Amounts(outcome.RewardLedger.Where(e => e.SourceType == sourceType).Select(e => new RewardAmount(e.RewardType, e.Amount)));

    /// <summary>Commits like <see cref="ProgressionSpecs.Commit"/>, but from a turn wallet that is not full.</summary>
    private static ToppleCommitResult CommitWithTurns(GameConfig config, ToppleSnapshot snapshot, ToppleOutcome outcome, int turns)
    {
        var p = snapshot.Progress!;
        var state = PlayerFactory.Create(SpecData.PlayerId, snapshot.Sequence.SequenceId, config, TestWorld.Epoch);
        state = state with
        {
            ActiveSequence = snapshot.Sequence,
            TurnWallet = state.TurnWallet with { Current = turns },
            Progression = state.Progression with { Level = p.Level, Charge = p.LifetimeCharge, LifetimeCharge = p.LifetimeCharge },
        };
        return ToppleCommit.Apply(state, outcome, snapshot.Sequence.SequenceId + "_next", TestWorld.Epoch, AnimationModes.Normal);
    }

    [Spec("LVL-03", "Every level reached pays its level-up reward exactly once in the TOPPLE that reaches it, a multi-level jump pays every level, and a level-up refills the turns; no level gained pays nothing")]
    public static void LevelUpRewards()
    {
        var config = V6;
        var levelUp = config.Progression.LevelUp!;
        Check.Equal("Coins=150 Gems=2", Amounts(LevelUps.Rewards(levelUp, 1, 2)), "level 2: 100 + 50 Coins and 2 Gems");
        Check.Equal("Coins=600 Gems=6", Amounts(LevelUps.Rewards(levelUp, 1, 4)), "levels 2, 3 and 4 at once");
        Check.Equal("Coins=5050 Gems=2", Amounts(LevelUps.Rewards(levelUp, 99, 100)), "level 100 pays more than level 2");
        Check.Empty(LevelUps.Rewards(levelUp, 5, 5), "no level gained, nothing paid");
        for (int from = 1; from < 80; from += 7)
        {
            for (int to = from + 1; to <= from + 6; to++)
            {
                var stepwise = Enumerable.Range(from + 1, to - from).SelectMany(l => LevelUps.Rewards(levelUp, l - 1, l));
                Check.Equal(Amounts(stepwise), Amounts(LevelUps.Rewards(levelUp, from, to)), $"levels {from}->{to}: the closed form equals level by level");
            }
        }

        Check.True(LevelUps.Rewards(levelUp, 1, int.MaxValue).All(r => r.Amount > 0), "the largest possible jump stays positive and never overflows");

        string[] stones = ["Gold", "Gold", "Gold", "Gold", "Gold"];
        var snapshot = ProgressionSpecs.Snapshot(config, stones, ProgressSnapshot.Start(config) with { LifetimeCharge = 39 });
        var outcome = ToppleResolver.Resolve(snapshot, config, "run_lvl3", Random);
        var p = outcome.Progress!;
        Check.Equal("1 2 True", Text(p.LevelBefore, p.LevelAfter, p.RefillTurns), "39 + this TOPPLE's Charge reaches level 2");
        Check.Equal("Coins=150 Gems=2", Amounts(p.LevelUpRewards), "the progress record holds the reward");
        Check.Equal("Coins=150 Gems=2", Granted(outcome, LedgerSourceTypes.LevelUp), "and the ledger grants exactly it");
        Check.True(outcome.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.LevelUp).All(e => e.IsGuaranteed), "a level-up is guaranteed");
        Check.True(outcome.AnimationTimeline.Events.Count(e => e.Kind == TimelineEventKinds.BonusStage && e.OutcomeId == "LevelUp:level-up") == 1, "one bonus stage shows it");

        var commit = CommitWithTurns(config, snapshot, outcome, turns: 3);
        Check.Empty(StateInvariants.Check(commit.Run), "run invariants");
        Check.Equal("2 30 30", Text(commit.State.Progression.Level, commit.State.TurnWallet.Current, commit.State.TurnWallet.Capacity), "level 2 and the turns refilled");
        var forged = commit.Run with { Progress = p with { LevelUpRewards = [new RewardAmount("Coins", 999), new RewardAmount("Gems", 2)] } };
        Check.True(StateInvariants.Check(forged).Any(v => v.Contains("Level-up", StringComparison.Ordinal)), "a reward the ledger does not grant is refused");
        var refillWithoutLevel = commit.Run with { Progress = p with { LevelAfter = 1, LevelUpRewards = [] } };
        Check.True(StateInvariants.Check(refillWithoutLevel).Any(v => v.Contains("Level-up", StringComparison.Ordinal)), "a refill without a level gained is refused");

        var stay = ToppleResolver.Resolve(ProgressionSpecs.Snapshot(config, stones), config, "run_lvl3b", Random);
        Check.Equal("1 False", Text(stay.Progress!.LevelAfter, stay.Progress.RefillTurns), "no level gained");
        Check.Equal(string.Empty, Granted(stay, LedgerSourceTypes.LevelUp), "and no level-up grant");
        Check.Equal(3, CommitWithTurns(config, ProgressionSpecs.Snapshot(config, stones), stay, turns: 3).State.TurnWallet.Current, "and no refill");

        var v5 = ConfigCases.Repo.Find("v5")!;
        var old = ToppleResolver.Resolve(ProgressionSpecs.Snapshot(v5, stones, ProgressSnapshot.Start(v5) with { LifetimeCharge = 39 }), v5, "run_lvl3c", Random);
        Check.Equal("2 0 False", Text(old.Progress!.LevelAfter, old.Progress.LevelUpRewards.Count, old.Progress.RefillTurns), "v5 levels up without a reward (unchanged)");

        var badReward = levelUp with { Rewards = [new LevelUpReward("Stars", 0, 0)] };
        var issues = GameConfigValidator.Validate(config with { Progression = config.Progression with { LevelUp = badReward } });
        ConfigCases.ExpectSemanticIssue(issues, "progression.levelUp.rewards[0].rewardType", "an unknown reward type");
        ConfigCases.ExpectSemanticIssue(issues, "progression.levelUp.rewards[0]", "a level-up that pays nothing");
    }

    [Spec("TIER-01", "Stone tiers rise every few levels without end: each tier above 1 adds its share of the sequence's own Coins at every TOPPLE, qualifying or not, never of a bonus; tier 1 adds nothing")]
    public static void StoneTiersRise()
    {
        var config = V6;
        var tiers = config.Progression.StoneTiers!;
        Check.Equal("1 1 2 2 3 20", Text(StoneTiers.TierAt(tiers, 1), StoneTiers.TierAt(tiers, 5), StoneTiers.TierAt(tiers, 6), StoneTiers.TierAt(tiers, 10), StoneTiers.TierAt(tiers, 11), StoneTiers.TierAt(tiers, 100)), "v6: a tier every 5 levels");
        Check.Equal("0 1000 19000", Text(StoneTiers.BonusBasisPoints(tiers, 1), StoneTiers.BonusBasisPoints(tiers, 6), StoneTiers.BonusBasisPoints(tiers, 100)), "+10% per tier");
        Check.Equal("6 11", Text(StoneTiers.NextTierLevel(tiers, 1), StoneTiers.NextTierLevel(tiers, 6)), "the next tier's first level");
        Check.Equal(StoneTiers.MaxBonusBasisPoints, StoneTiers.BonusBasisPoints(tiers, int.MaxValue), "a technical ceiling keeps the math exact");

        // Three stones: not qualifying, so the tier is the only bonus.
        string[] stones = ["Gold", "Gem", "Gold"];
        var low = ToppleResolver.Resolve(ProgressionSpecs.Snapshot(config, stones), config, "run_tier", Random);
        var snapshot = ProgressionSpecs.Snapshot(config, stones, ProgressSnapshot.Start(config) with { Level = 6, LifetimeCharge = 1100 });
        var high = ToppleResolver.Resolve(snapshot, config, "run_tier", Random);
        Check.False(high.IsQualifying, "a short TOPPLE");
        Check.Equal(string.Empty, Granted(low, LedgerSourceTypes.Tier), "tier 1 adds nothing");
        Check.Equal(1000, high.Progress!.TierBonusBasisPoints, "tier 2 at level 6");
        long own = high.RewardLedger
            .Where(e => e.RewardType == "Coins" && e.SourceType is LedgerSourceTypes.Stone or LedgerSourceTypes.Mystery or LedgerSourceTypes.Combo or LedgerSourceTypes.Reaction)
            .Sum(e => e.Amount);
        Check.True(own > 0, "the sequence earns its own Coins");
        Check.Equal(string.Create(CultureInfo.InvariantCulture, $"Coins={own / 10}"), Granted(high, LedgerSourceTypes.Tier), "10% of the sequence's own Coins");
        Check.True(high.AnimationTimeline.Events.Any(e => e.Kind == TimelineEventKinds.BonusStage && e.OutcomeId == "Tier:tier"), "shown as a bonus stage");

        var commit = ProgressionSpecs.Commit(config, snapshot, high);
        Check.Empty(StateInvariants.Check(commit.Run), "run invariants");
        var entry = commit.Run.RewardLedger.First(e => e.SourceType == LedgerSourceTypes.Tier);
        var forged = commit.Run with { RewardLedger = [.. commit.Run.RewardLedger.Select(e => e == entry ? e with { Amount = e.Amount + 1 } : e)] };
        Check.True(StateInvariants.Check(forged).Any(v => v.Contains("Tier grants", StringComparison.Ordinal)), "a tier grant above its share is refused");
        ConfigCases.ExpectSemanticIssue(
            GameConfigValidator.Validate(config with { Progression = config.Progression with { StoneTiers = tiers with { EligibleRewardTypes = ["Stars"] } } }),
            "progression.stoneTiers.eligibleRewardTypes[0]", "an unknown reward type");
    }
}
