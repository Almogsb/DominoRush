using System.Globalization;

namespace DominoRush.Domain;

/// <summary>Immutable input of a resolution: the frozen sequence and the revision it was taken at.</summary>
public sealed record ToppleSnapshot(string PlayerId, long StateRevision, ActiveSequence Sequence)
{
    /// <summary>The player's progression frozen with the sequence (Phase 4); null resolves as a new player.</summary>
    public ProgressSnapshot? Progress { get; init; }

    /// <summary>The player's shields and stored charges (continuation spec 2); null resolves as a new player.</summary>
    public BattleSnapshot? Battle { get; init; }

    /// <summary>The Stoke Heat at resolution (WP2.1); zero for configs and players without Stoke.</summary>
    public int StokeHeat { get; init; }

    /// <summary>The Blueprint chosen for this run (WP2.1); null when none is chosen.</summary>
    public string? BlueprintId { get; init; }
}

public sealed record ToppleOutcome(
    string RunId,
    string RandomContextId,
    string ConfigVersion,
    IReadOnlyList<MysteryResolution> MysteryResolutions,
    IReadOnlyList<AbilityEvent> AbilityEvents,
    IReadOnlyList<RewardLedgerEntry> RewardLedger,
    IReadOnlyList<RewardAmount> Totals,
    AnimationTimeline AnimationTimeline,
    bool SafetyLimitReached,
    bool IsQualifying,
    string OutcomeHash,
    string? ConfigFingerprint,
    IReadOnlyList<WildAssignment> WildAssignments,
    IReadOnlyList<ComboAchievement> ComboAchievements,
    IReadOnlyList<ReactionBurst> Reactions)
{
    /// <summary>Phase 4 progression results; null when the config has no progression.</summary>
    public ToppleProgress? Progress { get; init; }

    /// <summary>Attack charge and shields granted (continuation spec 2); null when the config has no battles.</summary>
    public ToppleBattle? Battle { get; init; }

    /// <summary>The Blueprint completed by this run (WP2.1); null when none completed.</summary>
    public string? CompletedBlueprintId { get; init; }

    /// <summary>Bonus Spark and Heat granted by the completed Blueprint (WP2.1).</summary>
    public int BlueprintSparkDelta { get; init; }

    public int BlueprintHeatDelta { get; init; }
}

/// <summary>
/// Pure TOPPLE resolution in the mandatory order of section 4.3: Mystery resolution, then
/// <see cref="ToppleEngine"/> (base rewards left to right, Collection, Streak and Interaction combos, the FIFO
/// queue of reactions, caps and ledger), then the progression stage (Legacy drops, Perfect Topple, Freeze bank,
/// multiplier, Charge), then the timeline built from the ledger. Animation mode is not an input, so every mode
/// yields the same outcome and the same random draws.
/// </summary>
public static class ToppleResolver
{
    public const string MysteryPurpose = "topple-mystery";

    /// <summary>Stream purpose of Fire strengths; each firing has its own context.</summary>
    public const string ReactionPurpose = "topple-reaction";

    public static string RandomContextId(string runId) => "topple|" + runId;

    /// <param name="nextConfig">The config the next sequence starts with (the active one); a new Perfect target is
    /// drawn from it so it is feasible for the sequence that will claim it. Defaults to <paramref name="config"/>.</param>
    public static ToppleOutcome Resolve(ToppleSnapshot snapshot, GameConfig config, string runId, IRandomStreamFactory random, GameConfig? nextConfig = null)
    {
        var stones = snapshot.Sequence.Stones;
        if (stones.Count == 0)
        {
            throw new ArgumentException("An empty sequence cannot be resolved.", nameof(snapshot));
        }

        if (!string.Equals(snapshot.Sequence.ConfigVersion, config.ConfigVersion, StringComparison.Ordinal))
        {
            throw new ArgumentException("A sequence must be resolved with the configuration version it was started with.", nameof(config));
        }

        string contextId = RandomContextId(runId);
        var progress = snapshot.Progress ?? ProgressSnapshot.Start(config);

        // Machine and Empire bonuses tune reactions, Chain replays and Legacy slots for this resolution only.
        config = MetaTuning.Apply(config, progress.Bonuses);
        var loadout = snapshot.Sequence.LockedLegacyLoadout ?? [];
        var resolutions = ResolveMysteries(stones, config, contextId, random);
        var result = ToppleEngine.Run(stones, ProgressionStage.EngineConfig(config, loadout), runId, new RunVariations(resolutions, random, contextId));

        IReadOnlyList<RewardLedgerEntry> ledger = result.Ledger;
        ToppleProgress? toppleProgress = null;
        if (ProgressionStage.IsActive(config))
        {
            var stage = ProgressionStage.Run(stones, config, result, progress, loadout, runId, new StageVariations(random, contextId));
            ledger = [.. result.Ledger, .. stage.Entries];
            toppleProgress = stage.Progress with
            {
                NextPerfectTarget = NextTarget(stage.Progress, progress, nextConfig ?? config, snapshot.PlayerId, random),
            };
        }

        // Battle grants follow progression; their overflow Coins are ordinary entries of the run's ledger.
        var battle = BattleStage.Run(stones, config, result, snapshot.Battle ?? BattleSnapshot.Start(config), runId, ledger.Count);
        ledger = [.. ledger, .. battle.Entries];
        ledger = [.. ledger, .. RewardEngineStage.Run(result.Ledger, progress.Bonuses.RewardBonusBasisPoints, runId, ledger.Count)];

        // Stoke Heat raises the Coins payout as one transparent ledger entry (WP2.1); heat 0 leaves every v1-v12
        // outcome untouched, and the same entry is added to the preview so a TOPPLE never surprises the player.
        if (config.Stoke is { } stoke && snapshot.StokeHeat > 0)
        {
            long coins = ledger.Where(e => string.Equals(e.RewardType, "Coins", StringComparison.Ordinal)).Sum(e => e.Amount);
            long bonus = coins * (StokeMath.PayoutBasisPoints(snapshot.StokeHeat, stoke) - StokeMath.BasisPoints) / StokeMath.BasisPoints;
            if (bonus > 0)
            {
                ledger = [.. ledger, new RewardLedgerEntry($"{runId}:heat", "Coins", bonus, "Heat", "stoke-heat", "stoke-heat", true)];
            }
        }

        // The chosen Blueprint pays when its trigger is met by this run (WP2.1). Coins and Gems join the ledger; Sparks
        // and Heat are applied to the wallet by the commit, so a retry cannot grant them twice.
        string? completedBlueprint = null;
        int blueprintSparks = 0;
        int blueprintHeat = 0;
        if (config.Blueprints is { } blueprints && snapshot.BlueprintId is { } chosen
            && blueprints.Cards.FirstOrDefault(card => string.Equals(card.Id, chosen, StringComparison.Ordinal)) is { } blueprint
            && BlueprintMath.IsMet(blueprint, stones, result.Reactions))
        {
            long coins = ledger.Where(e => string.Equals(e.RewardType, "Coins", StringComparison.Ordinal)).Sum(e => e.Amount);
            long coinBonus = coins * blueprint.CoinsBonusBasisPoints / StokeMath.BasisPoints;
            if (coinBonus > 0)
            {
                ledger = [.. ledger, new RewardLedgerEntry($"{runId}:blueprint", "Coins", coinBonus, "Blueprint", blueprint.Id, blueprint.Id, true)];
            }

            if (blueprint.Gems > 0)
            {
                ledger = [.. ledger, new RewardLedgerEntry($"{runId}:blueprint-gem", "Gems", blueprint.Gems, "Blueprint", blueprint.Id, blueprint.Id, true)];
            }

            completedBlueprint = blueprint.Id;
            blueprintSparks = blueprint.Sparks;
            blueprintHeat = blueprint.Heat;
        }

        var totals = WalletMath.Sum(ledger.Select(e => new RewardAmount(e.RewardType, e.Amount)));
        var timeline = TimelineBuilder.Build(stones, ledger, result.Mysteries, result.PaidCombos, result.Reactions, config.Animation, toppleProgress, battle.Battle);
        bool isQualifying = stones.Count >= config.Sequence.MinimumQualifyingLength;
        string? fingerprint = snapshot.Sequence.ConfigFingerprint;

        string hash = OutcomeHasher.Compute(
            runId, snapshot.PlayerId, snapshot.Sequence.SequenceId, config.ConfigVersion, contextId,
            stones, result.Mysteries, result.AbilityEvents, ledger, totals, timeline, result.SafetyLimitReached, isQualifying,
            ToppleRun.CurrentSchemaVersion, fingerprint, result.Combos.Wilds, result.PaidCombos, result.Reactions, toppleProgress, battle.Battle);

        return new ToppleOutcome(
            runId, contextId, config.ConfigVersion, result.Mysteries, result.AbilityEvents, ledger, totals, timeline,
            result.SafetyLimitReached, isQualifying, hash, fingerprint, result.Combos.Wilds, result.PaidCombos, result.Reactions)
        {
            Progress = toppleProgress,
            Battle = battle.Battle,
            CompletedBlueprintId = completedBlueprint,
            BlueprintSparkDelta = blueprintSparks,
            BlueprintHeatDelta = blueprintHeat,
        };
    }

    /// <summary>
    /// The current target stays until a TOPPLE claims it (spec 6.3); it is replaced early only when the next config can
    /// no longer draw its stones. A new target is drawn from the next config at the level the player has reached.
    /// </summary>
    private static PerfectTarget? NextTarget(ToppleProgress result, ProgressSnapshot progress, GameConfig next, string playerId, IRandomStreamFactory random)
    {
        var current = progress.PerfectTarget;
        bool claimed = result.Perfect is { Claimed: true };
        if (current is not null && !claimed && (next.PerfectTopple is null || PerfectTargets.IsFeasible(current, next, result.LevelAfter)))
        {
            return current;
        }

        return PerfectTargets.Generate(next, result.LevelAfter, playerId, progress.PerfectGeneration, random) ?? (claimed ? null : current);
    }

    /// <summary>Legacy drops and LuckyBonus rolls, each from its own stream bound to the run context.</summary>
    private sealed class StageVariations(IRandomStreamFactory random, string contextId) : IProgressionVariations
    {
        public LegacyPoolEntry? LegacyDraw(PlacedStone stone, LegacyRules rules)
        {
            var pool = rules.Pool.OrderBy(p => p.ItemId, StringComparer.Ordinal).ToList();
            var stream = random.Create(LegacyItems.RandomPurpose, $"{contextId}|{stone.InstanceId}|{stone.HiddenResolutionToken}");
            return WeightedDraw.Pick(pool, p => p.Weight, stream);
        }

        public LuckyDraw? Lucky(string itemId, int chancePercent, MysteryPool pool)
        {
            var stream = random.Create(LegacyItems.RandomPurpose, $"{contextId}|lucky|{itemId}");
            int roll = (int)stream.NextInt64(100);
            if (roll >= chancePercent)
            {
                return new LuckyDraw(roll, null, 0);
            }

            var outcome = WeightedDraw.Pick(pool.Outcomes.OrderBy(o => o.Id, StringComparer.Ordinal).ToList(), o => o.Weight, stream);
            long amount = stream.NextInt64Inclusive(outcome.MinimumValue, outcome.MaximumValue);
            if (amount <= 0)
            {
                throw new InvalidOperationException("Lucky outcomes must be strictly positive.");
            }

            return new LuckyDraw(roll, outcome, amount);
        }
    }

    /// <summary>The run's own draws: Mystery outcomes resolved up front, a Fire strength per firing from its own stream.</summary>
    private sealed class RunVariations(
        IReadOnlyDictionary<string, MysteryResolution> mysteries,
        IRandomStreamFactory random,
        string contextId) : IToppleVariations
    {
        public MysteryResolution? Mystery(PlacedStone stone) => mysteries.GetValueOrDefault(stone.InstanceId);

        public int FireStrength(PlacedStone source, int firing, ReactionRule rule)
        {
            int minimum = rule.MinPercent!.Value;
            int maximum = rule.MaxPercent!.Value;
            if (minimum == maximum)
            {
                return minimum;
            }

            var stream = random.Create(ReactionPurpose, string.Create(CultureInfo.InvariantCulture, $"{contextId}|{source.InstanceId}|fire|{firing}"));
            return (int)stream.NextInt64Inclusive(minimum, maximum);
        }
    }
    /// <summary>
    /// Each Mystery stone draws from its own sub-stream bound to the run context and its hidden token,
    /// so one stone's result never depends on how many other stones drew before it.
    /// </summary>
    private static Dictionary<string, MysteryResolution> ResolveMysteries(
        IReadOnlyList<PlacedStone> stones,
        GameConfig config,
        string contextId,
        IRandomStreamFactory random)
    {
        var resolutions = new Dictionary<string, MysteryResolution>(StringComparer.Ordinal);
        foreach (var stone in stones)
        {
            if (stone.VisibleAttributes.MysteryPoolId is not { } poolId)
            {
                continue;
            }

            var pool = config.FindPool(poolId)
                ?? throw new InvalidOperationException($"Mystery pool '{poolId}' is missing from config '{config.ConfigVersion}'.");
            var outcomes = pool.Outcomes.OrderBy(o => o.Id, StringComparer.Ordinal).ToList();
            var stream = random.Create(MysteryPurpose, $"{contextId}|{stone.InstanceId}|{stone.HiddenResolutionToken}");
            var outcome = WeightedDraw.Pick(outcomes, o => o.Weight, stream);
            long amount = stream.NextInt64Inclusive(outcome.MinimumValue, outcome.MaximumValue);

            // Defense in depth: the validator already rejects non-positive pools.
            if (amount <= 0)
            {
                throw new InvalidOperationException("Mystery outcomes must be strictly positive.");
            }

            resolutions[stone.InstanceId] = new MysteryResolution(stone.InstanceId, pool.Id, outcome.Id, outcome.RewardType, amount);
        }

        return resolutions;
    }
}

public static class TimelineBuilder
{
    /// <summary>
    /// 2 adds ComboBonus events, 3 adds ChainReaction events, 4 adds LegacyReveal, BonusStage and ChargeAward events, 5 adds
    /// AttackCharge and ShieldGain events and battle bonus stages; older timelines remain valid and are replayed as saved.
    /// </summary>
    public const int CurrentVersion = 5;

    /// <summary>
    /// Pure function of already computed results; timing is integer milliseconds for Normal speed. A combo
    /// is shown when its anchor stone falls: a ComboBonus event, then a Reward event per grant, both
    /// <see cref="AnimationRules.ComboDelayMs"/> after that stone's own reward. A reaction firing is shown
    /// <see cref="AnimationRules.ReactionStepMs"/> after what set it off (its stone's own reward, or the replay
    /// that re-activated it): a ChainReaction event, then a Reward event per grant at its targets.
    /// </summary>
    public static AnimationTimeline Build(
        IReadOnlyList<PlacedStone> stones,
        IReadOnlyList<RewardLedgerEntry> ledger,
        IReadOnlyList<MysteryResolution> mysteries,
        IReadOnlyList<ComboAchievement> combos,
        IReadOnlyList<ReactionBurst> reactions,
        AnimationRules rules) =>
        Build(stones, ledger, mysteries, combos, reactions, rules, progress: null);

    /// <summary>
    /// Version 4 (Phase 4): a Legacy stone's drop is revealed with its own reward (LegacyReveal). After the last stone,
    /// every progression grant group (Freeze bank, each Legacy item, the Perfect target, the multiplier) is one
    /// BonusStage followed by its Reward events without a stone, then the Charge award, each
    /// <see cref="AnimationRules.BonusStageMs"/> after the previous one. The stone interval leaves room for those stages,
    /// so the whole timeline keeps the normal target duration.
    /// </summary>
    public static AnimationTimeline Build(
        IReadOnlyList<PlacedStone> stones,
        IReadOnlyList<RewardLedgerEntry> ledger,
        IReadOnlyList<MysteryResolution> mysteries,
        IReadOnlyList<ComboAchievement> combos,
        IReadOnlyList<ReactionBurst> reactions,
        AnimationRules rules,
        ToppleProgress? progress,
        ToppleBattle? battle = null)
    {
        var stages = ledger
            .Where(e => LedgerSourceTypes.IsStage(e.SourceType))
            .GroupBy(e => (e.SourceType, e.SourceId))
            .ToList();
        int chargeAward = progress?.Charge.Total ?? 0;
        int attackCharge = battle is { ChargeId: not null } ? battle.Multiplier : 0;
        int shieldGain = battle is null ? 0 : battle.ShieldsAfter - battle.ShieldsBefore;
        int stageCount = stages.Count + (chargeAward > 0 ? 1 : 0) + (attackCharge > 0 ? 1 : 0) + (shieldGain > 0 ? 1 : 0);
        int budget = Math.Max(0, rules.NormalTargetDurationMs - (stageCount * rules.BonusStageMs));
        int interval = stones.Count == 0
            ? rules.MaxStoneIntervalMs
            : Math.Clamp(budget / stones.Count, rules.MinStoneIntervalMs, rules.MaxStoneIntervalMs);
        var entriesByStone = ledger
            .Where(e => e.SourceType is LedgerSourceTypes.Stone or LedgerSourceTypes.Mystery)
            .ToLookup(e => e.SourceId, StringComparer.Ordinal);
        var comboEntries = ledger
            .Where(e => e.SourceType == LedgerSourceTypes.Combo)
            .ToLookup(e => (e.SourceId, e.RuleId));
        var reactionEntries = ledger
            .Where(e => e.SourceType == LedgerSourceTypes.Reaction)
            .ToLookup(e => e.RuleId, StringComparer.Ordinal);
        var outcomeByStone = mysteries.ToDictionary(m => m.StoneInstanceId, m => m.OutcomeId, StringComparer.Ordinal);
        var dropByStone = (progress?.LegacyDrops ?? []).ToDictionary(d => d.StoneInstanceId, StringComparer.Ordinal);

        var drafts = new List<TimelineEvent>();
        int lastFallAt = 0;
        int lastEventAt = 0;
        foreach (var stone in stones)
        {
            int fallAt = checked(stone.Position * interval);
            lastFallAt = fallAt;
            drafts.Add(new TimelineEvent(0, fallAt, TimelineEventKinds.StoneFall, stone.InstanceId, stone.Position));

            foreach (var entry in entriesByStone[stone.InstanceId])
            {
                bool isMystery = entry.SourceType == LedgerSourceTypes.Mystery;
                lastEventAt = fallAt + rules.RewardDelayMs;
                drafts.Add(new TimelineEvent(
                    0,
                    lastEventAt,
                    isMystery ? TimelineEventKinds.MysteryReveal : TimelineEventKinds.Reward,
                    stone.InstanceId,
                    stone.Position,
                    entry.EntryId,
                    entry.RewardType,
                    entry.Amount,
                    isMystery ? outcomeByStone.GetValueOrDefault(stone.InstanceId) : null));
            }

            if (dropByStone.TryGetValue(stone.InstanceId, out var drop))
            {
                lastEventAt = fallAt + rules.RewardDelayMs;
                drafts.Add(new TimelineEvent(0, lastEventAt, TimelineEventKinds.LegacyReveal, stone.InstanceId, stone.Position, OutcomeId: drop.ItemId));
            }
        }

        foreach (var combo in combos)
        {
            int at = checked(combo.AnchorPosition * interval + rules.RewardDelayMs + rules.ComboDelayMs);
            lastEventAt = Math.Max(lastEventAt, at);
            drafts.Add(new TimelineEvent(0, at, TimelineEventKinds.ComboBonus, combo.AnchorStoneId, combo.AnchorPosition, OutcomeId: combo.AchievementId));
            foreach (var entry in comboEntries[(combo.AnchorStoneId, ComboRules.RuleId(combo))])
            {
                drafts.Add(new TimelineEvent(0, at, TimelineEventKinds.Reward, combo.AnchorStoneId, combo.AnchorPosition, entry.EntryId, entry.RewardType, entry.Amount));
            }
        }

        // Firings come in queue order, so the replay that re-activated a stone is always timed before its firing.
        var effectAt = new Dictionary<int, int>();
        foreach (var burst in reactions)
        {
            int start = burst.TriggerEvent is { } trigger && effectAt.TryGetValue(trigger, out int triggeredAt)
                ? triggeredAt
                : checked(burst.SourcePosition * interval + rules.RewardDelayMs);
            int at = checked(start + rules.ReactionStepMs);
            lastEventAt = Math.Max(lastEventAt, at);
            drafts.Add(new TimelineEvent(0, at, TimelineEventKinds.ChainReaction, burst.SourceStoneId, burst.SourcePosition)
            {
                TargetPositions = burst.TargetPositions,
                Depth = burst.Depth,
                AbilityId = burst.AbilityId,
            });

            for (int k = 0; k < burst.Events.Count; k++)
            {
                effectAt[burst.Events[k]] = at;
                var target = stones[burst.TargetPositions[k]];
                foreach (var entry in reactionEntries[ToppleEngine.ReactionRuleId(burst.Events[k])])
                {
                    drafts.Add(new TimelineEvent(0, at, TimelineEventKinds.Reward, target.InstanceId, target.Position, entry.EntryId, entry.RewardType, entry.Amount));
                }
            }
        }

        // Progression stages follow the whole sequence, one at a time, in ledger order (Freeze, Legacy, Perfect, multiplier).
        int stageAt = Math.Max(lastFallAt + Math.Max(rules.FallDurationMs, rules.RewardDelayMs), lastEventAt);
        foreach (var stage in stages)
        {
            stageAt = checked(stageAt + rules.BonusStageMs);
            lastEventAt = stageAt;
            drafts.Add(new TimelineEvent(0, stageAt, TimelineEventKinds.BonusStage, OutcomeId: StageId(stage.Key.SourceType, stage.Key.SourceId)));
            foreach (var entry in stage)
            {
                drafts.Add(new TimelineEvent(0, stageAt, TimelineEventKinds.Reward, EntryId: entry.EntryId, RewardType: entry.RewardType, Amount: entry.Amount));
            }
        }

        // Battle grants are not wallet grants: an earned attack (its multiplier), then the shields added.
        if (attackCharge > 0)
        {
            stageAt = checked(stageAt + rules.BonusStageMs);
            lastEventAt = stageAt;
            drafts.Add(new TimelineEvent(0, stageAt, TimelineEventKinds.AttackCharge, Amount: attackCharge, OutcomeId: battle!.ChargeId));
        }

        if (shieldGain > 0)
        {
            stageAt = checked(stageAt + rules.BonusStageMs);
            lastEventAt = stageAt;
            drafts.Add(new TimelineEvent(0, stageAt, TimelineEventKinds.ShieldGain, Amount: shieldGain));
        }

        if (chargeAward > 0)
        {
            stageAt = checked(stageAt + rules.BonusStageMs);
            lastEventAt = stageAt;
            drafts.Add(new TimelineEvent(0, stageAt, TimelineEventKinds.ChargeAward, Amount: chargeAward));
        }

        int duration = checked(Math.Max(lastFallAt + Math.Max(rules.FallDurationMs, rules.RewardDelayMs), lastEventAt) + rules.SummaryDelayMs);
        drafts.Add(new TimelineEvent(0, duration, TimelineEventKinds.Summary));

        // Stable order (time, then creation order) keeps identical inputs byte-identical.
        var ordered = drafts
            .Select((e, index) => (Event: e, Index: index))
            .OrderBy(x => x.Event.AtMs)
            .ThenBy(x => x.Index)
            .Select((x, sequence) => x.Event with { Sequence = sequence })
            .ToList();

        return new AnimationTimeline(CurrentVersion, duration, interval, rules.FallDurationMs, ordered);
    }

    /// <summary>Id of a progression bonus stage: the source type and source id its grants share.</summary>
    public static string StageId(string sourceType, string sourceId) => sourceType + ":" + sourceId;
}

public sealed record ToppleCommitResult(PlayerState State, ToppleRun Run);

public static class ToppleCommit
{
    /// <summary>
    /// Credits the ledger totals, consumes the sequence and opens a new empty one in a single new state.
    /// The caller persists this state in one atomic write, so the reset can never happen without the grant.
    /// TOPPLE is free: the turn wallet is left untouched.
    /// </summary>
    public static ToppleCommitResult Apply(
        PlayerState state,
        ToppleOutcome outcome,
        string nextSequenceId,
        DateTimeOffset now,
        string requestedAnimationMode,
        string idempotencyKey = "")
    {
        var consumed = state.ActiveSequence;
        long revisionAfter = state.Revision + 1;
        var walletAfter = WalletMath.Credit(state.Wallet, outcome.Totals);

        var run = new ToppleRun(
            ToppleRun.CurrentSchemaVersion,
            outcome.RunId,
            state.PlayerId,
            consumed.SequenceId,
            state.Revision,
            revisionAfter,
            outcome.ConfigVersion,
            outcome.RandomContextId,
            outcome.OutcomeHash,
            consumed.Stones,
            outcome.MysteryResolutions,
            outcome.AbilityEvents,
            outcome.RewardLedger,
            outcome.Totals,
            outcome.AnimationTimeline,
            outcome.SafetyLimitReached,
            outcome.IsQualifying,
            now,
            requestedAnimationMode,
            nextSequenceId,
            walletAfter)
        {
            ConfigFingerprint = outcome.ConfigFingerprint,
            WildAssignments = outcome.WildAssignments,
            ComboAchievements = outcome.ComboAchievements,
            Reactions = outcome.Reactions,
            Progress = outcome.Progress,
            Battle = outcome.Battle,
        };

        var historyEntry = new ToppleHistoryEntry(outcome.RunId, consumed.SequenceId, revisionAfter, now, consumed.Stones.Count, outcome.Totals, outcome.OutcomeHash);
        var newState = state with
        {
            Revision = revisionAfter,
            ConfigVersion = outcome.ConfigVersion,
            Wallet = walletAfter,
            ActiveSequence = PlayerFactory.NewSequence(nextSequenceId, now),
            ToppleHistory = [.. state.ToppleHistory, historyEntry],
        };

        // The run's totals go through the currency ledger like every other wallet change (continuation spec 5).
        newState = Economy.RecordApplied(newState, Economy.ForTopple(outcome.Totals, outcome.RunId), idempotencyKey, now);

        newState = outcome.Progress is { } progress ? ApplyProgress(newState, progress) : newState;
        newState = ApplyBlueprint(newState, outcome);
        return new ToppleCommitResult(outcome.Battle is { } battle ? ApplyBattle(newState, battle, outcome.RunId, now) : newState, run);
    }

    /// <summary>
    /// The chosen Blueprint ends with the run. A completed card records its id and adds its Sparks and Heat in the same
    /// state as the wallet, so the grant is committed exactly once with the run.
    /// </summary>
    private static PlayerState ApplyBlueprint(PlayerState state, ToppleOutcome outcome)
    {
        if (state.Stoke is not { } stoke)
        {
            return state;
        }

        return state with
        {
            Stoke = stoke with
            {
                BlueprintChosen = null,
                BlueprintCompleted = outcome.CompletedBlueprintId ?? stoke.BlueprintCompleted,
                Sparks = Math.Clamp(stoke.Sparks + outcome.BlueprintSparkDelta, 0, 99),
                Heat = Math.Clamp(stoke.Heat + outcome.BlueprintHeatDelta, 0, 10),
            },
        };
    }

    /// <summary>
    /// The charge and the shields are granted in the same new state as the wallet, so they are committed exactly once;
    /// the shield count never exceeds the capacity the run was resolved with.
    /// </summary>
    private static PlayerState ApplyBattle(PlayerState state, ToppleBattle battle, string runId, DateTimeOffset now)
    {
        var current = state.Battle;
        IReadOnlyList<AttackCharge> charges = battle.ChargeId is { } chargeId
            ? [.. current.Charges, new AttackCharge(chargeId, battle.Multiplier, runId, now)]
            : current.Charges;
        return state with
        {
            Battle = current with
            {
                Charges = charges,
                Shields = Math.Max(current.Shields, battle.ShieldsAfter),
                Serial = current.Serial + (battle.ChargeId is null ? 0 : 1),
            },
        };
    }
    /// <summary>
    /// Progression is granted in the same new state as the wallet, so Charge, Legacy items, the Perfect claim and the
    /// multiplier step are committed exactly once, together with the rewards.
    /// </summary>
    private static PlayerState ApplyProgress(PlayerState state, ToppleProgress progress)
    {
        var before = state.Progression;
        long charge = progress.Charge.Total;
        var next = progress.NextPerfectTarget;
        return state with
        {
            // ADR-0019: a level-up refills the turns in the same commit; regeneration simply continues from here.
            TurnWallet = progress.RefillTurns && progress.LevelAfter > before.Level
                ? state.TurnWallet with { Current = Math.Max(state.TurnWallet.Current, state.TurnWallet.Capacity) }
                : state.TurnWallet,
            Progression = before with
            {
                Level = Math.Max(before.Level, progress.LevelAfter),
                Charge = checked(before.Charge + charge),
                LifetimeCharge = checked(before.LifetimeCharge + charge),
                MultiplierBonusBasisPoints = Math.Max(before.MultiplierBonusBasisPoints, progress.MultiplierAfterBasisPoints),
                PerfectClaims = before.PerfectClaims + (progress.Perfect is { Claimed: true } ? 1 : 0),

                // A new target used the next free generation number; keeping the current one leaves the counter as it is.
                PerfectGeneration = next is null ? before.PerfectGeneration : Math.Max(before.PerfectGeneration, next.Generation + 1),
                FrozenBank = progress.Frozen.BankAfter,
            },
            Inventory = LegacyItems.ApplyDrops(state.Inventory, progress.LegacyDrops),
            LegacyLoadout = progress.LoadoutAfter,
            PerfectTarget = next,
        };
    }
}
