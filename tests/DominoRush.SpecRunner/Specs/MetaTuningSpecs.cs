using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Machine and Empire bonuses reach the game (continuation spec 8): PLACE, TOPPLE, the preview and Legacy slots.</summary>
internal static class MetaTuningSpecs
{
    private static readonly HmacRandomStreamFactory Random = new(TestWorld.DefaultKey);

    private static GameConfig V5 => ConfigCases.Repo.Find("v5")!;

    [Spec("MCH-10", "Bonuses tune the game within caps: earlier unlocks, extra Legacy slots and Chain replays, stronger reactions; the Reward Engine pays its share of the sequence's own Coins once, never in the guaranteed preview")]
    public static void BonusesReachTheGame()
    {
        var bonuses = new MetaBonuses
        {
            DiscoveryLevels = 2,
            ExtraLegacySlots = 1,
            ExtraChainReplays = 9,
            RewardBonusBasisPoints = 2_000,
            ReactionBonuses = [new AbilityBonus(KnownAbilities.LightningStrike, 5)],
        };
        var tuned = MetaTuning.Apply(V5, bonuses);
        Check.True(V5.Stones.Zip(tuned.Stones).All(p => p.Second.UnlockLevel == Math.Max(1, p.First.UnlockLevel - 2)), "stones unlock 2 levels earlier, never below 1");
        Check.Equal(V5.Legacy!.Slots + 1, tuned.Legacy!.Slots, "one more Legacy slot");
        int chain = V5.FindAbility(KnownAbilities.ChainReplay)!.Reaction!.Targets!.Value;
        Check.Equal(Math.Min(chain + MetaEffects.MaxExtraChainReplays, GameConfigValidator.MaxChainReplay), tuned.FindAbility(KnownAbilities.ChainReplay)!.Reaction!.Targets, "extra Chain replays are clamped");
        int lightning = V5.FindAbility(KnownAbilities.LightningStrike)!.Reaction!.Percent!.Value;
        Check.Equal(lightning + 5, tuned.FindAbility(KnownAbilities.LightningStrike)!.Reaction!.Percent, "Lightning +5%");
        Check.True(ReferenceEquals(V5, MetaTuning.Apply(V5, MetaBonuses.None)), "no bonus, no change");

        string[] ids = ["Gold", "Gold", "Gem", "Gold", "Gold"];
        var plain = ProgressionSpecs.Snapshot(V5, ids);
        var boosted = plain with { Progress = plain.Progress! with { Bonuses = bonuses } };
        var before = ToppleResolver.Resolve(plain, V5, "run_mch10", Random);
        var after = ToppleResolver.Resolve(boosted, V5, "run_mch10", Random);
        long own = before.RewardLedger.Where(e => e.RewardType == Currencies.Coins && e.SourceType is LedgerSourceTypes.Stone or LedgerSourceTypes.Mystery or LedgerSourceTypes.Combo or LedgerSourceTypes.Reaction).Sum(e => e.Amount);
        var engine = after.RewardLedger.Single(e => e.SourceType == LedgerSourceTypes.Machine);
        Check.Equal($"{own * 2_000 / 10_000} False", $"{engine.Amount} {engine.IsGuaranteed}", "20% of the sequence's own Coins, not guaranteed");
        Check.False(before.RewardLedger.Any(e => e.SourceType == LedgerSourceTypes.Machine), "no Reward Engine without the bonus");
        Check.Empty(StateInvariants.Check(ProgressionSpecs.Commit(V5, boosted, after).Run), "run invariants");
        Check.Equal(
            string.Join(",", SequencePreviewRules.Build(plain.Sequence, V5, plain.Progress).Guaranteed),
            string.Join(",", SequencePreviewRules.Build(boosted.Sequence, V5, boosted.Progress).Guaranteed),
            "the preview never promises the Reward Engine share");
    }
}
