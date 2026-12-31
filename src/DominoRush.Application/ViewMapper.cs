using DominoRush.Domain;

namespace DominoRush.Application;

public static class ViewMapper
{
    /// <summary>Implemented feature set; Combos is switched on per config, by the rules it defines.</summary>
    public static readonly FeatureFlagsView Features = new(
        Combos: false,
        ChainReactions: false,
        ToppleCharge: false,
        PerfectTopple: false,
        Legacy: false,
        FastAnimationUi: true,
        DevTools: false);

    /// <summary>The UI offers every mode; all three present the same committed outcome.</summary>
    public static readonly IReadOnlyList<string> UiAnimationModes = AnimationModes.All;

    public static BootstrapResponse ToBootstrap(PlayerState state, GameConfig active, GameConfig sequenceConfig, DateTimeOffset now, bool devTools = false)
    {
        var last = state.ToppleHistory.Count == 0 ? null : state.ToppleHistory[^1];
        var core = CoreModeResolver.View(state, active);
        var response = new BootstrapResponse(
            now,
            state.Revision,
            active.ConfigVersion,
            ToView(TurnMath.Regenerate(state.TurnWallet, now)),
            state.Wallet,
            active.RewardTypes.Select(r => new RewardTypeView(r.Id, r.DisplayName)).ToList(),
            ToView(state.ActiveSequence, sequenceConfig, ProgressSnapshot.Of(state, sequenceConfig), state.Stoke?.Heat ?? 0),
            ToProgressionView(state, active),
            PlaceRules.EligibleStones(MetaTuning.For(state, active), state.Progression.Level)
                .Select(s => new StoneCatalogView(
                    s.Id, s.DisplayName, s.Rarity, s.VisualToken, s.MysteryPoolId is not null, s.BaseRewards, s.AbilityId, active.FindAbility(s.AbilityId)?.Description ?? s.AbilityId))
                .ToList(),
            last is null ? null : new RunSummaryView(last.RunId, last.SequenceId, last.CreatedAt, last.StoneCount, last.Totals, last.OutcomeHash),
            Features with
            {
                Combos = active.Combos.Count > 0,
                ChainReactions = HasReactions(active),
                ToppleCharge = active.Progression.Charge is not null,
                PerfectTopple = active.PerfectTopple is not null,
                Legacy = active.Legacy is not null,
                CapacityUpgrades = active.Progression.CapacityUpgrade is not null,
                ToppleMultiplier = active.Progression.Multiplier is not null,
                DevTools = devTools,
            },
            new AnimationSettingsView(AnimationModes.All, UiAnimationModes, active.Animation.FastSpeedFactor),
            EventRules.ActiveAt(active.Events, now) is { } eventView
                ? new EventView(eventView.Id, eventView.Title, eventView.StartsAt, eventView.EndsAt, eventView.Theme)
                : null);
        return response with
        {
            Core = core,
            Line = string.Equals(core.Mode, CoreRules.Line, StringComparison.Ordinal) ? LineViews.Build(state, active) : null,
        };
    }

    /// <summary>
    /// The player's progression under the active config: Charge and level, unlocks still to come, the next capacity
    /// upgrade, the multiplier, the Perfect target, the Legacy inventory with the loadout, and the Freeze bank.
    /// </summary>
    public static ProgressionView ToProgressionView(PlayerState state, GameConfig active)
    {
        var p = state.Progression;
        var rules = active.Progression;
        var upgrade = active.Progression.CapacityUpgrade is null ? null : CapacityUpgrades.Next(state, active);
        var legacy = active.Legacy;
        return new ProgressionView(p.Level)
        {
            Charge = p.Charge,
            LifetimeCharge = p.LifetimeCharge,
            NextLevel = ChargeMath.NextLevel(rules, p.Level),
            Unlocks = active.Stones
                .Where(s => s.Enabled && s.UnlockLevel > p.Level && KnownAbilities.IsImplemented(s.AbilityId))
                .OrderBy(s => s.UnlockLevel)
                .ThenBy(s => s.Id, StringComparer.Ordinal)
                .Select(s => new UnlockView(s.Id, s.DisplayName, s.VisualToken, s.UnlockLevel))
                .ToList(),
            MultiplierBonusBasisPoints = p.MultiplierBonusBasisPoints,
            MultiplierStepBasisPoints = rules.Multiplier?.StepBasisPoints ?? 0,
            MultiplierMaxBonusBasisPoints = ChargeMath.MultiplierCap(rules, p.Level),
            MultiplierMaxBonusPerLevelBasisPoints = rules.Multiplier?.MaxBonusPerLevelBasisPoints ?? 0,
            MultiplierRewardTypes = rules.Multiplier?.EligibleRewardTypes ?? [],
            CapacityUpgrade = active.Progression.CapacityUpgrade is null
                ? null
                : new CapacityUpgradeView(
                    state.TurnWallet.Capacity,
                    active.Turns.MaxCapacity,
                    p.CapacityUpgrades,
                    upgrade?.Cost,
                    upgrade?.Step,
                    upgrade?.CapacityAfter,
                    upgrade is null,
                    upgrade is not null && p.Charge >= upgrade.Cost),
            PerfectTarget = state.PerfectTarget is { } target ? new PerfectTargetView(target, PerfectTargets.Describe(target)) : null,
            PerfectClaims = p.PerfectClaims,
            Inventory = state.Inventory
                .Select(i => (Stack: i, Item: legacy?.FindItem(i.ItemId)))
                .Where(x => x.Item is not null)
                .Select(x => new LegacyItemView(
                    x.Stack.ItemId,
                    x.Item!.DisplayName,
                    x.Item.Rarity,
                    legacy!.Cards is null ? Math.Min(x.Stack.Rank, x.Item.MaxRank) : x.Stack.Rank,
                    x.Item.MaxRank,
                    LegacyItems.Describe(x.Item, x.Stack.Rank, active),
                    state.LegacyLoadout.Contains(x.Stack.ItemId, StringComparer.Ordinal))
                {
                    Endless = legacy.Cards is not null,
                    Copies = legacy.Cards is null ? 0 : x.Stack.Copies,
                    CopiesNeeded = LegacyItems.CopiesForNextLevel(legacy.Cards, x.Stack.Rank),
                    NextEffect = legacy.Cards is not null || x.Stack.Rank < x.Item.MaxRank
                        ? LegacyItems.Describe(x.Item, x.Stack.Rank + 1, active)
                        : null,
                })
                .ToList(),
            Loadout = state.LegacyLoadout,
            LoadoutSlots = legacy?.Slots ?? 0,
            LoadoutEditable = legacy is not null && state.ActiveSequence.Stones.Count == 0,
            FrozenBank = p.FrozenBank,
            FrozenBankCap = active.FindAbility(KnownAbilities.FreezeBank)?.Freeze?.BankCap ?? [],
            StoneTier = StoneTiers.TierAt(rules.StoneTiers, p.Level),
            TierBonusBasisPoints = StoneTiers.BonusBasisPoints(rules.StoneTiers, p.Level),
            LevelUpRefillsTurns = rules.LevelUp is { RefillTurns: true },
            Road = Road(active, p.Level),
        };
    }

    private const int RoadLength = 6;

    /// <summary>The next <see cref="RoadLength"/> levels: what each costs in lifetime Charge and what it brings.</summary>
    private static List<LevelRoadStep> Road(GameConfig active, int level)
    {
        var rules = active.Progression;
        var road = new List<LevelRoadStep>();
        for (int next = level + 1; road.Count < RoadLength && next > level; next++)
        {
            if (ChargeMath.ThresholdOf(rules, next) is not { } charge || (next > ChargeMath.HighestListedLevel(rules) && rules.LevelCurve is null))
            {
                break;
            }

            int tier = StoneTiers.TierAt(rules.StoneTiers, next);
            road.Add(new LevelRoadStep(
                next,
                charge,
                LevelUps.Rewards(rules.LevelUp, next - 1, next),
                tier,
                rules.StoneTiers is not null && tier > StoneTiers.TierAt(rules.StoneTiers, next - 1),
                active.Stones
                    .Where(s => s.Enabled && s.UnlockLevel == next && KnownAbilities.IsImplemented(s.AbilityId))
                    .OrderBy(s => s.Id, StringComparer.Ordinal)
                    .Select(s => s.DisplayName)
                    .ToList()));
        }

        return road;
    }

    public static ProgressionResponse ToProgressionResponse(PlayerState state, GameConfig active, DateTimeOffset now) =>
        new(state.Revision, ToView(TurnMath.Regenerate(state.TurnWallet, now)), ToProgressionView(state, active));

    /// <summary>Reactions are on when the active config lets the player draw a reaction stone.</summary>
    private static bool HasReactions(GameConfig config) =>
        config.Stones.Any(s => s.Enabled && KnownAbilities.IsReaction(s.AbilityId));

    public static PlaceResponse ToPlaceResponse(PlayerState state, PlacedStone stone, GameConfig config) =>
        new(state.Revision, ToView(state.TurnWallet), ToView(stone), SequencePreviewRules.Build(state.ActiveSequence, config, ProgressSnapshot.Of(state, config), state.Stoke?.Heat ?? 0));

    /// <summary>Pure mapping of the immutable run, so the TOPPLE response and every replay are identical.</summary>
    public static ToppleResponse ToToppleResponse(ToppleRun run) =>
        new(
            run.RunId,
            run.StateRevisionAfter,
            run.SequenceId,
            run.ConfigVersion,
            run.OutcomeHash,
            run.CreatedAt,
            run.RequestedAnimationMode,
            run.Stones.Count,
            run.IsQualifying,
            run.SafetyLimitReached,
            new LedgerSummaryView(
                run.RewardLedger.Count,
                run.Totals,
                SumOf(run.RewardLedger.Where(e => e.IsGuaranteed)),
                SumOf(run.RewardLedger.Where(e => !e.IsGuaranteed)),
                SumOf(run.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Stone)),
                SumOf(run.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Combo)),
                SumOf(run.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Reaction)))
            {
                ProgressionTotals = SumOf(run.RewardLedger.Where(e => LedgerSourceTypes.IsProgression(e.SourceType))),
            },
            run.RewardLedger,
            run.MysteryResolutions,
            run.ComboAchievements,
            run.WildAssignments,
            run.Reactions,
            run.Stones.Select(ToView).ToList(),
            run.AnimationTimeline,
            run.WalletAfter,
            new NewSequenceView(run.NextSequenceId, 0))
        {
            Progress = run.Progress,
            Battle = run.Battle,
        };

    private static IReadOnlyList<RewardAmount> SumOf(IEnumerable<RewardLedgerEntry> entries) =>
        WalletMath.Sum(entries.Select(e => new RewardAmount(e.RewardType, e.Amount)));

    public static TurnWalletView ToView(TurnWallet regenerated) =>
        new(regenerated.Current, regenerated.Capacity, regenerated.RegenerationIntervalSeconds, TurnMath.NextTurnAt(regenerated));

    public static StoneView ToView(PlacedStone stone) =>
        new(
            stone.InstanceId,
            stone.DefinitionId,
            stone.Position,
            stone.PlacedAt,
            stone.VisibleAttributes.Rarity,
            stone.VisibleAttributes.VisualToken,
            stone.VisibleAttributes.IsMystery,
            stone.VisibleAttributes.BaseRewards);

    public static SequenceView ToView(ActiveSequence sequence, GameConfig config, ProgressSnapshot? progress = null, int heat = 0) =>
        new(
            sequence.SequenceId,
            sequence.Status.ToString(),
            sequence.ConfigVersion,
            sequence.Stones.Select(ToView).ToList(),
            SequencePreviewRules.Build(sequence, config, progress, heat));
}
