using System.Globalization;

namespace DominoRush.Domain;

/// <summary>Values that are only known at TOPPLE (spec 5.2): Mystery outcomes and Fire strengths.</summary>
public interface IToppleVariations
{
    /// <returns>The outcome of a Mystery stone; null when it has none.</returns>
    MysteryResolution? Mystery(PlacedStone stone);

    /// <param name="firing">Index of the firing in the run; every firing draws its own strength.</param>
    /// <returns>A strength between <see cref="ReactionRule.MinPercent"/> and <see cref="ReactionRule.MaxPercent"/>.</returns>
    int FireStrength(PlacedStone source, int firing, ReactionRule rule);
}

public sealed record ToppleEngineResult(
    IReadOnlyList<RewardLedgerEntry> Ledger,
    IReadOnlyList<AbilityEvent> AbilityEvents,
    IReadOnlyList<MysteryResolution> Mysteries,
    ComboEvaluation Combos,
    IReadOnlyList<ComboAchievement> PaidCombos,
    IReadOnlyList<ReactionBurst> Reactions,
    bool SafetyLimitReached);

/// <summary>
/// Steps 4-8 of the resolution order (spec 4.3) with the caps of step 10, shared by TOPPLE and the preview:
/// every stone's own activation left to right (base rewards, its Mystery outcome, and for a reaction stone
/// its firing), then Collection, Streak and Interaction combos, then the FIFO queue of reaction effects.
/// <para>
/// A firing plans one effect per target: FireBurst burns its neighbours for a share of their base rewards,
/// LightningStrike multiplies the nearest eligible stones, ChainReplay re-activates the previous stones, MagnetPull
/// copies a share of what its neighbours granted on their own fall (base rewards and a revealed Mystery outcome). A
/// replayed reaction stone fires again one level deeper; nothing else re-fires, so each ability instance runs
/// once unless a Chain replays it (spec 3.4). Reaching a cap stops new events and keeps every grant already
/// made; a firing deeper than the depth cap is skipped. The number and order of events and ledger entries
/// never depend on the variations, only amounts do, so caps cut at the same place in a TOPPLE and its preview.
/// </para>
/// </summary>
public static class ToppleEngine
{
    public const string BurnRule = "reaction:burn";
    public const string StrikeRule = "reaction:strike";
    public const string ReplayRule = "reaction:replay";

    /// <summary>MagnetPull (Phase 4): copies a share of what the target granted on its own fall.</summary>
    public const string PullRule = "reaction:pull";

    /// <summary>Splitter (v9 MVP): pushes a share of the source's own base rewards forward.</summary>
    public const string SplitRule = "reaction:split";

    /// <summary>Ledger rule id of a reaction grant: the sequence of the ability event that granted it.</summary>
    public static string ReactionRuleId(int eventSequence) =>
        string.Create(CultureInfo.InvariantCulture, $"reaction:{eventSequence:D4}");

    public static bool TryParseReactionRuleId(string ruleId, out int eventSequence)
    {
        eventSequence = -1;
        return ruleId.StartsWith("reaction:", StringComparison.Ordinal)
            && int.TryParse(ruleId.AsSpan("reaction:".Length), NumberStyles.None, CultureInfo.InvariantCulture, out eventSequence);
    }

    /// <summary>Base amount scaled by a percentage, rounded down but never below 1: a reaction always grants something.</summary>
    public static long Scale(long amount, int percent)
    {
        Int128 scaled = (Int128)amount * percent / 100;
        return scaled < 1 ? 1 : checked((long)scaled);
    }

    public static ToppleEngineResult Run(IReadOnlyList<PlacedStone> stones, GameConfig config, string runId, IToppleVariations variations)
    {
        var builder = new Builder(stones, config, runId, variations);
        builder.Execute();
        return builder.Result();
    }

    /// <summary>Targets of one firing, nearest first and left before right at equal distance.</summary>
    public static IReadOnlyList<PlacedStone> Targets(IReadOnlyList<PlacedStone> stones, PlacedStone source, ReactionRule rule)
    {
        int position = source.Position;
        var targets = new List<PlacedStone>();
        if (string.Equals(source.VisibleAttributes.AbilityId, KnownAbilities.Splitter, StringComparison.Ordinal))
        {
            for (int distance = 1; distance <= (rule.Targets ?? 0) && position + distance < stones.Count; distance++)
            {
                targets.Add(stones[position + distance]);
            }
            return targets;
        }
        if (string.Equals(source.VisibleAttributes.AbilityId, KnownAbilities.ChainReplay, StringComparison.Ordinal))
        {
            for (int distance = 1; distance <= (rule.Targets ?? 0) && position - distance >= 0; distance++)
            {
                targets.Add(stones[position - distance]);
            }

            return targets;
        }

        int limit = string.Equals(source.VisibleAttributes.AbilityId, KnownAbilities.LightningStrike, StringComparison.Ordinal)
            ? rule.Targets ?? 0
            : int.MaxValue;
        bool magnet = string.Equals(source.VisibleAttributes.AbilityId, KnownAbilities.MagnetPull, StringComparison.Ordinal);
        for (int distance = 1; distance <= (rule.Radius ?? 0) && targets.Count < limit; distance++)
        {
            foreach (int candidate in new[] { position - distance, position + distance })
            {
                if (candidate >= 0 && candidate < stones.Count && targets.Count < limit && IsEligible(stones[candidate], rule, magnet))
                {
                    targets.Add(stones[candidate]);
                }
            }
        }

        return targets;
    }

    /// <summary>Fire and Lightning scale base rewards; a Magnet also copies a neighbour's revealed Mystery outcome.</summary>
    private static bool IsEligible(PlacedStone stone, ReactionRule rule, bool magnet) =>
        (stone.VisibleAttributes.BaseRewards.Count > 0 || (magnet && stone.VisibleAttributes.MysteryPoolId is not null))
        && (rule.EligibleStoneIds is not { } ids || ids.Contains(stone.DefinitionId, StringComparer.Ordinal));

    private sealed class Firing(int index, string abilityId, PlacedStone source, int depth, int? triggerEvent, int? percent, bool guaranteed)
    {
        public int Index { get; } = index;

        public string AbilityId { get; } = abilityId;

        public PlacedStone Source { get; } = source;

        public int Depth { get; } = depth;

        public int? TriggerEvent { get; } = triggerEvent;

        public int? Percent { get; } = percent;

        /// <summary>Whether its grants are known before TOPPLE (Fire only when its strength range is a single value).</summary>
        public bool Guaranteed { get; } = guaranteed;

        public List<int> Events { get; } = [];

        public List<int> TargetPositions { get; } = [];
    }

    private sealed record Effect(Firing Firing, string Kind, PlacedStone Target);

    private sealed class Builder(IReadOnlyList<PlacedStone> stones, GameConfig config, string runId, IToppleVariations variations)
    {
        private readonly List<RewardLedgerEntry> _ledger = [];
        private readonly List<AbilityEvent> _events = [];
        private readonly List<MysteryResolution> _mysteries = [];
        private readonly Dictionary<string, MysteryResolution> _mysteryByStone = new(StringComparer.Ordinal);
        private readonly Queue<Effect> _queue = new();
        private readonly List<Firing> _firings = [];
        private readonly List<ComboAchievement> _paidCombos = [];
        private ComboEvaluation _combos = new([], [], []);

        // _stopped: the execution or reward cap ended the run; _safety: any cap was reached.
        private bool _stopped;
        private bool _safety;

        public void Execute()
        {
            foreach (var stone in stones)
            {
                if (!ActivateOwn(stone))
                {
                    break;
                }
            }

            // Combos depend only on stone types fixed at PLACE, so they are guaranteed grants.
            _combos = ComboRules.Evaluate(stones, config);
            if (_stopped)
            {
                return;
            }

            PayCombos();
            if (_stopped)
            {
                return;
            }

            while (_queue.Count > 0)
            {
                // An effect runs only while both caps leave room, so a firing never lists an effect that granted nothing.
                if (_events.Count >= config.Caps.MaxAbilityExecutions || _ledger.Count >= config.Caps.MaxRewardEvents)
                {
                    Stop();
                    return;
                }

                var effect = _queue.Dequeue();
                var firing = effect.Firing;
                int sequence = AddEvent(firing.AbilityId, firing.Source.InstanceId, effect.Target.InstanceId, firing.Depth, effect.Kind);
                firing.Events.Add(sequence);
                firing.TargetPositions.Add(effect.Target.Position);
                string ruleId = ReactionRuleId(sequence);
                bool granted = effect.Kind switch
                {
                    ReplayRule => Replay(effect.Target, ruleId, sequence, firing.Depth),
                    PullRule => Pull(effect.Target, firing.Percent!.Value, ruleId),
                    SplitRule => Split(firing.Source, effect.Target, firing.Percent!.Value, ruleId),
                    _ => GrantScaled(effect.Target, firing.Percent!.Value, ruleId, firing.Guaranteed),
                };
                if (!granted)
                {
                    return;
                }
            }
        }

        public ToppleEngineResult Result()
        {
            var reactions = _firings
                .Where(f => f.Events.Count > 0)
                .Select((f, index) => new ReactionBurst(
                    index, f.AbilityId, f.Source.InstanceId, f.Source.Position, f.Depth, f.TriggerEvent, f.Events, f.TargetPositions, f.Percent))
                .ToList();
            return new ToppleEngineResult(_ledger, _events, _mysteries, _combos, _paidCombos, reactions, _safety);
        }

        /// <summary>Step 4: the stone's own activation when it falls (depth 0).</summary>
        private bool ActivateOwn(PlacedStone stone)
        {
            string abilityId = stone.VisibleAttributes.AbilityId;
            if (_events.Count >= config.Caps.MaxAbilityExecutions)
            {
                Stop();
                return false;
            }

            AddEvent(abilityId, stone.InstanceId, stone.InstanceId, 0, "ability:" + abilityId);
            if (!GrantBase(stone, LedgerSourceTypes.Stone, "base:" + stone.DefinitionId))
            {
                return false;
            }

            if (stone.VisibleAttributes.MysteryPoolId is not null && variations.Mystery(stone) is { } resolution)
            {
                if (!TryGrant(resolution.RewardType, resolution.Amount, LedgerSourceTypes.Mystery, stone.InstanceId, $"mystery:{resolution.PoolId}:{resolution.OutcomeId}", isGuaranteed: false))
                {
                    return false;
                }

                _mysteries.Add(resolution);
                _mysteryByStone[stone.InstanceId] = resolution;
            }

            if (KnownAbilities.IsReaction(abilityId))
            {
                Fire(stone, depth: 1, triggerEvent: null);
            }

            return true;
        }

        private void PayCombos()
        {
            foreach (var achievement in _combos.Achievements)
            {
                var paid = new List<RewardAmount>();
                foreach (var reward in achievement.Rewards)
                {
                    if (!TryGrant(reward.RewardType, reward.Amount, LedgerSourceTypes.Combo, achievement.AnchorStoneId, ComboRules.RuleId(achievement), isGuaranteed: true))
                    {
                        break;
                    }

                    paid.Add(reward);
                }

                // A cap never removes a grant; a partly paid combo lists exactly what was paid.
                if (paid.Count > 0)
                {
                    _paidCombos.Add(achievement with { Rewards = paid });
                }

                if (_stopped)
                {
                    return;
                }
            }
        }

        /// <summary>Plans the effects of one firing; they run later, in queue order (spec 4.3 step 8).</summary>
        private void Fire(PlacedStone source, int depth, int? triggerEvent)
        {
            string abilityId = source.VisibleAttributes.AbilityId;
            var rule = config.FindAbility(abilityId)?.Reaction
                ?? throw new InvalidOperationException($"Reaction ability '{abilityId}' has no rule in config '{config.ConfigVersion}'.");
            var targets = Targets(stones, source, rule);
            if (targets.Count == 0)
            {
                return;
            }

            // Only a firing that would reach something is cut by the depth cap; skipping an empty one loses nothing.
            if (depth > config.Caps.MaxActivationDepth)
            {
                _safety = true;
                return;
            }

            int index = _firings.Count;
            var (kind, percent, guaranteed) = abilityId switch
            {
                KnownAbilities.FireBurst => (BurnRule, (int?)Strength(source, index, rule), rule.MinPercent == rule.MaxPercent),
                KnownAbilities.LightningStrike => (StrikeRule, rule.Percent, true),
                KnownAbilities.MagnetPull => (PullRule, rule.Percent, true),
                KnownAbilities.Splitter => (SplitRule, rule.Percent, true),
                _ => (ReplayRule, (int?)null, true),
            };

            var firing = new Firing(index, abilityId, source, depth, triggerEvent, percent, guaranteed);
            _firings.Add(firing);
            foreach (var target in targets)
            {
                _queue.Enqueue(new Effect(firing, kind, target));
            }
        }

        private int Strength(PlacedStone source, int firing, ReactionRule rule)
        {
            int strength = variations.FireStrength(source, firing, rule);
            if (strength < rule.MinPercent || strength > rule.MaxPercent)
            {
                throw new InvalidOperationException("A Fire strength must stay inside its configured range.");
            }

            return strength;
        }

        /// <summary>A Chain replay re-activates the target: its base rewards, its revealed Mystery outcome, its own firing.</summary>
        private bool Replay(PlacedStone target, string ruleId, int sequence, int depth)
        {
            if (!GrantBase(target, LedgerSourceTypes.Reaction, ruleId))
            {
                return false;
            }

            if (_mysteryByStone.TryGetValue(target.InstanceId, out var mystery)
                && !TryGrant(mystery.RewardType, mystery.Amount, LedgerSourceTypes.Reaction, target.InstanceId, ruleId, isGuaranteed: false))
            {
                return false;
            }

            if (KnownAbilities.IsReaction(target.VisibleAttributes.AbilityId))
            {
                Fire(target, depth + 1, sequence);
            }

            return true;
        }

        private bool GrantBase(PlacedStone stone, string sourceType, string ruleId)
        {
            foreach (var reward in stone.VisibleAttributes.BaseRewards)
            {
                if (!TryGrant(reward.RewardType, reward.Amount, sourceType, stone.InstanceId, ruleId, isGuaranteed: true))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// A Magnet pull copies a share of the target's own-fall grants: its base rewards (fixed at PLACE, guaranteed)
        /// and its revealed Mystery outcome (known only at TOPPLE, so a bonus). Never a share of another reaction.
        /// </summary>
        private bool Pull(PlacedStone target, int percent, string ruleId)
        {
            if (!GrantScaled(target, percent, ruleId, isGuaranteed: true))
            {
                return false;
            }

            return !_mysteryByStone.TryGetValue(target.InstanceId, out var mystery)
                || TryGrant(mystery.RewardType, Scale(mystery.Amount, percent), LedgerSourceTypes.Reaction, target.InstanceId, ruleId, isGuaranteed: false);
        }

        /// <summary>Splitter: a share of the source's own base rewards at the target stone; deterministic and guaranteed.</summary>
        private bool Split(PlacedStone source, PlacedStone target, int percent, string ruleId)
        {
            foreach (var reward in source.VisibleAttributes.BaseRewards)
            {
                if (!TryGrant(reward.RewardType, Scale(reward.Amount, percent), LedgerSourceTypes.Reaction, target.InstanceId, ruleId, isGuaranteed: true))
                {
                    return false;
                }
            }

            return true;
        }

        private bool GrantScaled(PlacedStone target, int percent, string ruleId, bool isGuaranteed)
        {
            foreach (var reward in target.VisibleAttributes.BaseRewards)
            {
                if (!TryGrant(reward.RewardType, Scale(reward.Amount, percent), LedgerSourceTypes.Reaction, target.InstanceId, ruleId, isGuaranteed))
                {
                    return false;
                }
            }

            return true;
        }

        private bool TryGrant(string rewardType, long amount, string sourceType, string sourceId, string ruleId, bool isGuaranteed)
        {
            if (_ledger.Count >= config.Caps.MaxRewardEvents)
            {
                Stop();
                return false;
            }

            _ledger.Add(new RewardLedgerEntry(
                string.Create(CultureInfo.InvariantCulture, $"{runId}:{_ledger.Count:D4}"), rewardType, amount, sourceType, sourceId, ruleId, isGuaranteed));
            return true;
        }

        private int AddEvent(string abilityId, string sourceId, string targetId, int depth, string ruleId)
        {
            int sequence = _events.Count;
            _events.Add(new AbilityEvent(sequence, abilityId, sourceId, targetId, depth, ruleId));
            return sequence;
        }

        private void Stop()
        {
            _stopped = true;
            _safety = true;
        }
    }
}


