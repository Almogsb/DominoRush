namespace DominoRush.Domain;

/// <summary>
/// Applies a player's Machine and Empire bonuses (continuation spec 8) to the config a PLACE, a TOPPLE, the preview or a
/// loadout change runs with, so every consumer sees the same bounded effect: stones unlock DiscoveryLevels earlier,
/// Legacy slots grow by ExtraLegacySlots, Chain replays more stones and reactions hit harder. The config version is
/// unchanged; bonuses are live (an upgrade affects the next PLACE and the next TOPPLE). The Reward Engine share is paid
/// at TOPPLE by <see cref="RewardEngineStage"/>; Shield Capacity by <see cref="BattleMath.MaxShields"/>.
/// </summary>
public static class MetaTuning
{
    public static GameConfig Apply(GameConfig config, MetaBonuses bonuses)
    {
        if (bonuses == MetaBonuses.None || bonuses is { DiscoveryLevels: 0, ExtraLegacySlots: 0, ExtraChainReplays: 0, ReactionBonuses.Count: 0 })
        {
            return config;
        }

        int discovery = Math.Clamp(bonuses.DiscoveryLevels, 0, MetaEffects.MaxDiscoveryLevels);
        var stones = discovery == 0
            ? config.Stones
            : config.Stones.Select(s => s with { UnlockLevel = Math.Max(1, s.UnlockLevel - discovery) }).ToList();

        var legacy = config.Legacy is { } rules && bonuses.ExtraLegacySlots > 0
            ? rules with { Slots = Math.Min(GameConfigValidator.MaxLegacySlots, rules.Slots + Math.Min(bonuses.ExtraLegacySlots, MetaEffects.MaxExtraLegacySlots)) }
            : config.Legacy;

        var abilities = config.Abilities.Select(ability =>
        {
            if (ability.Reaction is not { } rule)
            {
                return ability;
            }

            int percent = Math.Min(MetaEffects.MaxReactionBonusPercent, bonuses.ReactionBonuses.Where(b => b.AbilityId == ability.Id).Sum(b => Math.Max(0, b.Percent)));
            int replays = ability.Id == KnownAbilities.ChainReplay ? Math.Clamp(bonuses.ExtraChainReplays, 0, MetaEffects.MaxExtraChainReplays) : 0;
            if ((percent == 0 || rule.Percent is null) && (replays == 0 || rule.Targets is null))
            {
                return ability;
            }

            return ability with
            {
                Reaction = rule with
                {
                    Percent = rule.Percent is { } p && percent > 0 ? Math.Min(p + percent, GameConfigValidator.MaxReactionPercent) : rule.Percent,
                    Targets = rule.Targets is { } t && replays > 0 ? Math.Min(t + replays, GameConfigValidator.MaxChainReplay) : rule.Targets,
                },
            };
        }).ToList();

        return config with { Stones = stones, Legacy = legacy, Abilities = abilities };
    }

    /// <summary>The config of <paramref name="state"/>'s own bonuses.</summary>
    public static GameConfig For(PlayerState state, GameConfig config) => Apply(config, MetaEffects.Compute(state, config));
}

/// <summary>
/// The Reward Engine (Machine): an extra share of the Coins of the sequence's own entries (stones, Mystery, combos,
/// reactions), never of a bonus. One run ledger entry (source type <c>Machine</c>), shown as a bonus stage; not
/// guaranteed in the preview, so the preview never promises more than a TOPPLE pays.
/// </summary>
public static class RewardEngineStage
{
    public const string SourceId = "reward-engine";

    private static readonly string[] OwnSources = [LedgerSourceTypes.Stone, LedgerSourceTypes.Mystery, LedgerSourceTypes.Combo, LedgerSourceTypes.Reaction];

    public static int MaxEntries(GameConfig config) => config.Machine is null ? 0 : 1;

    public static IReadOnlyList<RewardLedgerEntry> Run(IReadOnlyList<RewardLedgerEntry> ledger, int bonusBasisPoints, string runId, int firstEntryIndex)
    {
        int bonus = Math.Clamp(bonusBasisPoints, 0, MetaEffects.MaxRewardBonusBasisPoints);
        long own = ledger.Where(e => e.RewardType == Currencies.Coins && OwnSources.Contains(e.SourceType)).Sum(e => e.Amount);
        long amount = (long)((Int128)own * bonus / BattleMath.OneX);
        return amount <= 0
            ? []
            : [new RewardLedgerEntry(
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{runId}:{firstEntryIndex:D4}"),
                Currencies.Coins, amount, LedgerSourceTypes.Machine, SourceId,
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"machine:reward-engine:{bonus}"),
                IsGuaranteed: false)];
    }
}
