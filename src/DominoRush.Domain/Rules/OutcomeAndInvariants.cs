using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DominoRush.Domain;

/// <summary>
/// SHA-256 over a canonical, length-prefixed text form of the gameplay outcome. Timestamps and the
/// requested animation mode are presentation/audit data and are deliberately excluded. Older runs keep
/// their original canonical form, so their stored hashes still verify: version 2 adds the config
/// fingerprint, the Wild assignments and the combo achievements; version 3 adds the reaction firings and
/// the reaction fields of timeline events; version 4 adds the progression results (Charge, level,
/// multiplier, Legacy, Freeze bank, Perfect target).
/// </summary>
public static class OutcomeHasher
{
    public static string Compute(
        string runId,
        string playerId,
        string sequenceId,
        string configVersion,
        string randomContextId,
        IReadOnlyList<PlacedStone> stones,
        IReadOnlyList<MysteryResolution> mysteries,
        IReadOnlyList<AbilityEvent> abilityEvents,
        IReadOnlyList<RewardLedgerEntry> ledger,
        IReadOnlyList<RewardAmount> totals,
        AnimationTimeline timeline,
        bool safetyLimitReached,
        bool isQualifying,
        int schemaVersion = 1,
        string? configFingerprint = null,
        IReadOnlyList<WildAssignment>? wilds = null,
        IReadOnlyList<ComboAchievement>? combos = null,
        IReadOnlyList<ReactionBurst>? reactions = null,
        ToppleProgress? progress = null,
        ToppleBattle? battle = null)
    {
        bool phase2 = schemaVersion >= 2;
        bool phase3 = schemaVersion >= 3;
        bool phase4 = schemaVersion >= 4;
        bool phase5 = schemaVersion >= 5;
        var w = new CanonicalWriter();
        w.Record(phase5 ? "outcome-v5" : phase4 ? "outcome-v4" : phase3 ? "outcome-v3" : phase2 ? "outcome-v2" : "outcome-v1", runId, playerId, sequenceId, configVersion, randomContextId, safetyLimitReached, isQualifying);

        foreach (var s in stones)
        {
            w.Record("stone", s.Position, s.InstanceId, s.DefinitionId);
        }

        foreach (var m in mysteries)
        {
            w.Record("mystery", m.StoneInstanceId, m.PoolId, m.OutcomeId, m.RewardType, m.Amount);
        }

        foreach (var a in abilityEvents)
        {
            w.Record("ability", a.Sequence, a.AbilityId, a.SourceStoneId, a.TargetStoneId, a.Depth, a.RuleId);
        }

        foreach (var e in ledger)
        {
            w.Record("ledger", e.EntryId, e.RewardType, e.Amount, e.SourceType, e.SourceId, e.RuleId, e.IsGuaranteed);
        }

        foreach (var t in totals)
        {
            w.Record("total", t.RewardType, t.Amount);
        }

        w.Record("timeline", timeline.TimelineVersion, timeline.NormalDurationMs, timeline.StoneIntervalMs, timeline.FallDurationMs);
        foreach (var e in timeline.Events)
        {
            if (phase3)
            {
                w.Record("event", e.Sequence, e.AtMs, e.Kind, e.StoneInstanceId, e.Position, e.EntryId, e.RewardType, e.Amount, e.OutcomeId, e.Depth, e.AbilityId, Join(e.TargetPositions));
            }
            else
            {
                w.Record("event", e.Sequence, e.AtMs, e.Kind, e.StoneInstanceId, e.Position, e.EntryId, e.RewardType, e.Amount, e.OutcomeId);
            }
        }

        if (phase2)
        {
            w.Record("config", configFingerprint);
            foreach (var wild in wilds ?? [])
            {
                w.Record("wild", wild.Position, wild.StoneInstanceId, wild.StoneId);
            }

            foreach (var combo in combos ?? [])
            {
                string positions = string.Join(",", combo.Positions.Select(p => p.ToString(CultureInfo.InvariantCulture)));
                w.Record("combo", combo.AchievementId, combo.ComboId, combo.DisplayName, combo.Family, combo.Tier, combo.Count, combo.AnchorPosition, combo.AnchorStoneId, positions);
                foreach (var reward in combo.Rewards)
                {
                    w.Record("combo-reward", combo.AchievementId, reward.RewardType, reward.Amount);
                }
            }
        }

        if (phase3)
        {
            foreach (var r in reactions ?? [])
            {
                w.Record("reaction", r.Index, r.AbilityId, r.SourceStoneId, r.SourcePosition, r.Depth, r.TriggerEvent, Join(r.Events), Join(r.TargetPositions), r.StrengthPercent);
            }
        }

        if (phase4)
        {
            WriteProgress(w, progress);
        }

        if (phase5)
        {
            if (battle is null)
            {
                w.Record("battle", (object?)null);
            }
            else
            {
                w.Record("battle", battle.AttackStones, battle.BestConsecutive, battle.Retriggers, battle.Multiplier, battle.ChargeId, battle.ChargeOverflowCoins,
                    battle.ShieldStones, battle.ShieldsGranted, battle.ShieldsBefore, battle.ShieldsAfter, battle.MaxShields, battle.ShieldOverflowCoins);
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(w.ToString())));
    }

    /// <summary>Recomputes the hash from a saved run, so altered contents can be detected on read.</summary>
    public static string Compute(ToppleRun run) =>
        Compute(
            run.RunId, run.PlayerId, run.SequenceId, run.ConfigVersion, run.RandomContextId,
            run.Stones, run.MysteryResolutions, run.AbilityEvents, run.RewardLedger, run.Totals,
            run.AnimationTimeline, run.SafetyLimitReached, run.IsQualifying,
            run.RunSchemaVersion, run.ConfigFingerprint, run.WildAssignments, run.ComboAchievements, run.Reactions, run.Progress, run.Battle);

    private static void WriteProgress(CanonicalWriter w, ToppleProgress? progress)
    {
        if (progress is null)
        {
            w.Record("progress", (object?)null);
            return;
        }

        var c = progress.Charge;
        w.Record("progress", c.Qualifying, c.Completion, c.LengthScore, c.ComboTierPoints, c.ChainDepth, c.Formula, c.Cap, c.Base, c.Perfect, c.Legacy, c.Total,
            progress.LevelBefore, progress.LevelAfter, progress.MultiplierBasisPoints, progress.MultiplierAfterBasisPoints);
        foreach (var slot in progress.Loadout)
        {
            w.Record("loadout", slot.ItemId, slot.Rank, slot.DisplayName);
        }

        foreach (var drop in progress.LegacyDrops)
        {
            w.Record("legacy-drop", drop.StoneInstanceId, drop.Position, drop.ItemId, drop.DisplayName, drop.RankBefore, drop.RankAfter, drop.SurplusCharge);
            // Legacy cards only: runs without card copies keep their earlier hash form.
            if (drop.CopiesBefore != 0 || drop.CopiesAfter != 0)
            {
                w.Record("legacy-copies", drop.StoneInstanceId, drop.CopiesBefore, drop.CopiesAfter);
            }
        }

        foreach (var roll in progress.LuckyRolls)
        {
            w.Record("lucky", roll.ItemId, roll.ChancePercent, roll.Roll, roll.Won, roll.OutcomeId);
        }

        w.Record("loadout-after", string.Join(",", progress.LoadoutAfter));
        var f = progress.Frozen;
        w.Record("frozen", Amounts(f.BankBefore), Amounts(f.Paid), Amounts(f.Banked), Amounts(f.BankAfter));
        if (progress.Perfect is { } perfect)
        {
            WriteTarget(w, "perfect", perfect.Target);
            w.Record("perfect-result", perfect.Satisfied, perfect.Claimed, perfect.Current, perfect.Needed);
        }

        if (progress.NextPerfectTarget is { } next)
        {
            WriteTarget(w, "perfect-next", next);
        }

        // ADR-0019 only: runs without a tier bonus or a level-up reward keep their earlier hash form.
        if (progress.TierBonusBasisPoints != 0 || progress.LevelUpRewards.Count > 0 || progress.RefillTurns)
        {
            w.Record("level-up", progress.TierBonusBasisPoints, Amounts(progress.LevelUpRewards), progress.RefillTurns);
        }
    }

    private static void WriteTarget(CanonicalWriter w, string tag, PerfectTarget t) =>
        w.Record(tag, t.TargetId, t.Generation, t.TemplateId, t.DisplayName, t.Kind, t.StoneId, t.Count, t.MinLength, Amounts(t.Rewards), t.Charge);

    private static string Amounts(IReadOnlyList<RewardAmount> amounts) =>
        string.Join(",", amounts.Select(a => a.RewardType + "=" + a.Amount.ToString(CultureInfo.InvariantCulture)));

    private static string? Join(IReadOnlyList<int>? values) =>
        values is null ? null : string.Join(",", values.Select(v => v.ToString(CultureInfo.InvariantCulture)));

    private sealed class CanonicalWriter
    {
        private readonly StringBuilder _builder = new();

        public void Record(string tag, params object?[] values)
        {
            _builder.Append(tag);
            foreach (var value in values)
            {
                if (value is null)
                {
                    _builder.Append("|-");
                    continue;
                }

                string text = value switch
                {
                    string s => s,
                    bool b => b ? "1" : "0",
                    IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                    _ => throw new ArgumentException($"Unsupported canonical value type {value.GetType().Name}."),
                };
                _builder.Append('|').Append(text.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(text);
            }

            _builder.Append('\n');
        }

        public override string ToString() => _builder.ToString();
    }
}

/// <summary>Section 9.2 invariants. Checked before every save and by the spec runner.</summary>
public static class StateInvariants
{
    public static IReadOnlyList<string> Check(PlayerState state)
    {
        var violations = new List<string>();
        var turns = state.TurnWallet;
        if (turns.Capacity <= 0 || turns.RegenerationIntervalSeconds <= 0)
        {
            violations.Add("Turn capacity and regeneration interval must be positive.");
        }

        if (turns.Current < 0)
        {
            violations.Add($"Turns {turns.Current} must not be negative.");
        }

        if (state.Revision < PlayerFactory.InitialRevision)
        {
            violations.Add("Revision must be at least 1.");
        }

        if (state.SideGames.Runs.Select(r => r.EventId).Distinct(StringComparer.Ordinal).Count() != state.SideGames.Runs.Count)
        {
            violations.Add("Side-game event ids must be unique.");
        }

        foreach (var run in state.SideGames.Runs)
        {
            if (run.SideTurns < 0 || run.SideTurnsEarned < 0 || run.DominoTurnsEarned < 0 || run.Merges < 0)
            {
                violations.Add($"Side-game run {run.EventId} has a negative balance.");
            }

            if (run.Cells.Any(cell => cell < 0))
            {
                violations.Add($"Side-game run {run.EventId} has a negative board tier.");
            }
        }

        if (state.Wallet.Any(b => b.Amount < 0))
        {
            violations.Add("Balances must not be negative.");
        }

        if (state.Wallet.Select(b => b.RewardType).Distinct(StringComparer.Ordinal).Count() != state.Wallet.Count)
        {
            violations.Add("Wallet reward types must be unique.");
        }

        var sequence = state.ActiveSequence;
        if (sequence.Status != SequenceStatus.Building)
        {
            violations.Add("The active sequence must be Building.");
        }

        for (int i = 0; i < sequence.Stones.Count; i++)
        {
            if (sequence.Stones[i].Position != i)
            {
                violations.Add("Stone positions must be unique and contiguous from 0.");
                break;
            }
        }

        if (sequence.Stones.Select(s => s.InstanceId).Distinct(StringComparer.Ordinal).Count() != sequence.Stones.Count)
        {
            violations.Add("Stone instance ids must be unique.");
        }

        if (sequence.Stones.Count > 0 && sequence.ConfigVersion is null)
        {
            violations.Add("A non-empty sequence must record its config version.");
        }

        var history = state.ToppleHistory;
        if (history.Select(h => h.RunId).Distinct(StringComparer.Ordinal).Count() != history.Count)
        {
            violations.Add("Topple run ids must be unique.");
        }

        if (history.Any(h => string.Equals(h.SequenceId, sequence.SequenceId, StringComparison.Ordinal)))
        {
            violations.Add("A consumed sequence cannot be active again.");
        }

        for (int i = 0; i < history.Count; i++)
        {
            long previous = i == 0 ? 0 : history[i - 1].RevisionAfter;
            if (history[i].RevisionAfter <= previous || history[i].RevisionAfter > state.Revision)
            {
                violations.Add("Topple history revisions must increase and not exceed the state revision.");
                break;
            }
        }

        violations.AddRange(CheckProgression(state));
        return violations;
    }

    /// <summary>Phase 4: Charge is conserved, Legacy items are owned at a positive rank, the loadout uses owned items.</summary>
    private static IEnumerable<string> CheckProgression(PlayerState state)
    {
        var p = state.Progression;
        if (p.Level < 1)
        {
            yield return "Level must be at least 1.";
        }

        if (p.Charge < 0 || p.LifetimeCharge < 0 || p.ChargeSpent < 0 || p.Charge != p.LifetimeCharge - p.ChargeSpent)
        {
            yield return "Charge must equal lifetime Charge minus Charge spent, and none may be negative.";
        }

        if (p.CapacityUpgrades < 0 || p.CapacityGained < 0 || p.MultiplierBonusBasisPoints < 0 || p.PerfectClaims < 0 || p.PerfectGeneration < 0)
        {
            yield return "Progression counters must not be negative.";
        }

        if (p.FrozenBank.Any(b => b.Amount <= 0) || p.FrozenBank.Select(b => b.RewardType).Distinct(StringComparer.Ordinal).Count() != p.FrozenBank.Count)
        {
            yield return "The Freeze bank holds strictly positive amounts of distinct reward types.";
        }

        if (state.Inventory.Any(i => i.Rank < 1) || state.Inventory.Select(i => i.ItemId).Distinct(StringComparer.Ordinal).Count() != state.Inventory.Count)
        {
            yield return "Legacy items are unique and have a rank of at least 1.";
        }

        if (state.LegacyLoadout.Distinct(StringComparer.Ordinal).Count() != state.LegacyLoadout.Count || state.LegacyLoadout.Any(id => state.RankOf(id) < 1))
        {
            yield return "The Legacy loadout equips owned items at most once.";
        }

        if (state.ActiveSequence.Stones.Count == 0 && state.ActiveSequence.LockedLegacyLoadout is not null)
        {
            yield return "Only the first PLACE locks a Legacy loadout into a sequence.";
        }

        if (state.PerfectTarget is { } target && (target.Count < 1 || target.Generation < 0 || target.Generation >= p.PerfectGeneration))
        {
            yield return "The Perfect target must have a positive count and a generation the counter already counts.";
        }
    }

    public static IReadOnlyList<string> Check(ToppleRun run)
    {
        var violations = new List<string>();
        if (run.StateRevisionAfter != run.StateRevisionBefore + 1)
        {
            violations.Add("A topple advances the revision by exactly one.");
        }

        if (run.Stones.Count == 0)
        {
            violations.Add("A topple run must contain stones.");
        }

        if (run.RewardLedger.Any(e => e.Amount <= 0))
        {
            violations.Add("Ledger amounts must be strictly positive.");
        }

        if (run.RewardLedger.Select(e => e.EntryId).Distinct(StringComparer.Ordinal).Count() != run.RewardLedger.Count)
        {
            violations.Add("Ledger entry ids must be unique.");
        }

        if (run.MysteryResolutions.Any(m => m.Amount <= 0))
        {
            violations.Add("Mystery results must be strictly positive.");
        }

        var ledgerTotals = WalletMath.Sum(run.RewardLedger.Select(e => new RewardAmount(e.RewardType, e.Amount)));
        if (!ledgerTotals.SequenceEqual(run.Totals))
        {
            violations.Add("Totals must equal the ledger sum.");
        }

        var events = run.AnimationTimeline.Events;
        if (events.Any(e => !TimelineEventKinds.All.Contains(e.Kind, StringComparer.Ordinal)))
        {
            violations.Add("Timeline contains a kind outside the allowlist.");
        }

        if (events.Any(e => e.Amount is <= 0))
        {
            violations.Add("Timeline amounts must be strictly positive.");
        }

        // Every combo grant belongs to a listed achievement, and every achievement lists exactly its grants.
        var comboEntries = run.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Combo).ToList();
        var achievementKeys = run.ComboAchievements
            .GroupBy(a => (a.AnchorStoneId, ComboRules.RuleId(a)))
            .ToDictionary(g => g.Key, g => g.Count());
        if (achievementKeys.Values.Any(count => count > 1)
            || comboEntries.Any(e => !achievementKeys.ContainsKey((e.SourceId, e.RuleId)))
            || run.ComboAchievements.Any(a => !WalletMath.Sum(a.Rewards).SequenceEqual(WalletMath.Sum(comboEntries
                .Where(e => e.SourceId == a.AnchorStoneId && e.RuleId == ComboRules.RuleId(a))
                .Select(e => new RewardAmount(e.RewardType, e.Amount))))))
        {
            violations.Add("Combo grants must match the combo achievements exactly.");
        }

        if (run.ComboAchievements.Any(a => a.Rewards.Any(r => r.Amount <= 0)))
        {
            violations.Add("Combo rewards must be strictly positive.");
        }

        if (run.WildAssignments.Any(w => w.Position < 0 || w.Position >= run.Stones.Count
            || run.Stones[w.Position].InstanceId != w.StoneInstanceId || !ComboRules.IsWild(run.Stones[w.Position])))
        {
            violations.Add("Wild assignments must refer to Wild stones of the run.");
        }

        violations.AddRange(CheckReactions(run));
        violations.AddRange(CheckProgress(run));
        violations.AddRange(CheckBattle(run));
        if (run.RewardLedger.Count(e => e.SourceType == LedgerSourceTypes.Machine) > 1
            || run.RewardLedger.Any(e => e.SourceType == LedgerSourceTypes.Machine && (e.RewardType != Currencies.Coins || e.SourceId != RewardEngineStage.SourceId)))
        {
            violations.Add("The Reward Engine grants at most one Coins entry per run.");
        }

        return violations;
    }

    /// <summary>
    /// Continuation spec 2: battle Coins and events exist only with a battle record and match it exactly; shields never
    /// exceed the capacity; a charge exists only with ATTACK stones.
    /// </summary>
    private static IEnumerable<string> CheckBattle(ToppleRun run)
    {
        var grants = run.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Battle).ToList();
        var events = run.AnimationTimeline.Events.Where(e => e.Kind is TimelineEventKinds.AttackCharge or TimelineEventKinds.ShieldGain).ToList();
        if (run.Battle is not { } b)
        {
            if (grants.Count > 0 || events.Count > 0)
            {
                yield return "Battle grants and events need a battle record.";
            }

            yield break;
        }

        long chargeCoins = grants.Where(e => e.SourceId == BattleStage.ChargeOverflowSource).Sum(e => e.Amount);
        long shieldCoins = grants.Where(e => e.SourceId == BattleStage.ShieldOverflowSource).Sum(e => e.Amount);
        if (grants.Any(e => e.RewardType != Currencies.Coins) || chargeCoins != b.ChargeOverflowCoins || shieldCoins != b.ShieldOverflowCoins
            || grants.Count != (b.ChargeOverflowCoins > 0 ? 1 : 0) + (b.ShieldOverflowCoins > 0 ? 1 : 0))
        {
            yield return "Battle Coins must match the battle record.";
        }

        if (b.ShieldsAfter < b.ShieldsBefore || b.ShieldsAfter - b.ShieldsBefore > b.ShieldsGranted || (b.ShieldsAfter > b.MaxShields && b.ShieldsAfter > b.ShieldsBefore)
            || (b.Multiplier > 0) != (b.AttackStones > 0) || (b.ChargeId is not null && b.ChargeOverflowCoins > 0))
        {
            yield return "Shields must respect capacity and a charge needs ATTACK stones.";
        }

        int attack = events.Count(e => e.Kind == TimelineEventKinds.AttackCharge && e.Amount == b.Multiplier && e.OutcomeId == b.ChargeId);
        int shield = events.Count(e => e.Kind == TimelineEventKinds.ShieldGain && e.Amount == b.ShieldsAfter - b.ShieldsBefore);
        if (attack != (b.ChargeId is null ? 0 : 1) || shield != (b.ShieldsAfter > b.ShieldsBefore ? 1 : 0) || events.Count != attack + shield)
        {
            yield return "AttackCharge and ShieldGain events must show exactly the battle record.";
        }
    }

    /// <summary>
    /// Phase 4: progression grants exist only with a progress record and a qualifying TOPPLE, and each matches what the
    /// record says (Freeze bank paid, claimed Perfect reward, the multiplier's share of the sequence's own entries);
    /// the Charge award follows its formula; level and multiplier never decrease; drops respect the rank cap.
    /// </summary>
    private static IEnumerable<string> CheckProgress(ToppleRun run)
    {
        var grants = run.RewardLedger.Where(e => LedgerSourceTypes.IsProgression(e.SourceType)).ToList();
        var tierGrants = run.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Tier).ToList();
        var events = run.AnimationTimeline.Events;
        var p = run.Progress;
        if (p is null)
        {
            if (grants.Count > 0 || tierGrants.Count > 0 || events.Any(e => e.Kind is TimelineEventKinds.LegacyReveal or TimelineEventKinds.BonusStage or TimelineEventKinds.ChargeAward))
            {
                yield return "Progression grants and stages need a progress record.";
            }

            yield break;
        }

        var c = p.Charge;
        int perfectCharge = p.Perfect is { Claimed: true } claim ? claim.Target.Charge : 0;
        bool chargeOk = c.Qualifying == run.IsQualifying
            && new[] { c.Completion, c.LengthScore, c.ComboTierPoints, c.ChainDepth, c.Formula, c.Cap, c.Base, c.Perfect, c.Legacy, c.Total }.All(v => v >= 0)
            && c.Formula == c.Completion + c.LengthScore + c.ComboTierPoints + c.ChainDepth
            && c.Base == Math.Min(c.Cap, c.Formula)
            && c.Perfect == perfectCharge
            && c.Legacy == p.LegacyDrops.Sum(d => d.SurplusCharge)
            && c.Total == c.Base + c.Perfect + c.Legacy
            && (run.IsQualifying || (c.Total == 0 && grants.Count == 0 && p.LegacyDrops.Count == 0));
        if (!chargeOk)
        {
            yield return "The Charge award must follow its formula and its parts; only a qualifying TOPPLE earns progression.";
        }

        if (p.LevelAfter < p.LevelBefore || p.MultiplierAfterBasisPoints < p.MultiplierBasisPoints)
        {
            yield return "Level and multiplier never decrease.";
        }

        if (p.Perfect is { Claimed: true } perfect && !perfect.Satisfied)
        {
            yield return "Only a satisfied Perfect target can be claimed.";
        }

        static IReadOnlyList<RewardAmount> SumOf(IEnumerable<RewardLedgerEntry> entries) =>
            WalletMath.Sum(entries.Select(e => new RewardAmount(e.RewardType, e.Amount)));

        var claimedTarget = p.Perfect is { Claimed: true } claimed ? claimed.Target : null;
        IReadOnlyList<RewardAmount> perfectRewards = claimedTarget is null ? [] : WalletMath.Sum(claimedTarget.Rewards);
        bool sourcesOk =
            SumOf(grants.Where(e => e.SourceType == LedgerSourceTypes.Frozen)).SequenceEqual(WalletMath.Sum(p.Frozen.Paid))
            && SumOf(grants.Where(e => e.SourceType == LedgerSourceTypes.Perfect)).SequenceEqual(perfectRewards)
            && grants.Where(e => e.SourceType == LedgerSourceTypes.Perfect).All(e => e.SourceId == claimedTarget?.TargetId)
            && grants.Where(e => e.SourceType == LedgerSourceTypes.Legacy).All(e => p.Loadout.Any(s => s.ItemId == e.SourceId));
        if (!sourcesOk)
        {
            yield return "Freeze, Perfect and Legacy grants must match the progress record.";
        }

        // The multiplier never multiplies itself or another bonus: its share comes from the sequence's own entries.
        foreach (var group in grants.Where(e => e.SourceType == LedgerSourceTypes.Multiplier).GroupBy(e => e.RewardType, StringComparer.Ordinal))
        {
            var own = run.RewardLedger
                .Where(e => e.RewardType == group.Key && e.SourceType is LedgerSourceTypes.Stone or LedgerSourceTypes.Mystery or LedgerSourceTypes.Combo or LedgerSourceTypes.Reaction)
                .ToList();
            long guaranteed = group.Where(e => e.IsGuaranteed).Sum(e => e.Amount);
            if (group.Sum(e => e.Amount) != ProgressionStage.Share(own.Sum(e => e.Amount), p.MultiplierBasisPoints)
                || guaranteed != ProgressionStage.Share(own.Where(e => e.IsGuaranteed).Sum(e => e.Amount), p.MultiplierBasisPoints))
            {
                yield return "Multiplier grants must be exactly the multiplier's share of the sequence's own rewards.";
                break;
            }
        }

        // ADR-0019: the tier bonus is exactly its share of the sequence's own rewards, like the multiplier.
        if (p.TierBonusBasisPoints is < 0 or > StoneTiers.MaxBonusBasisPoints || (p.TierBonusBasisPoints == 0 && tierGrants.Count > 0))
        {
            yield return "The stone tier bonus must be within its bounds and grant nothing at tier 1.";
        }

        foreach (var group in tierGrants.GroupBy(e => e.RewardType, StringComparer.Ordinal))
        {
            var own = run.RewardLedger
                .Where(e => e.RewardType == group.Key && e.SourceType is LedgerSourceTypes.Stone or LedgerSourceTypes.Mystery or LedgerSourceTypes.Combo or LedgerSourceTypes.Reaction)
                .ToList();
            if (group.Sum(e => e.Amount) != ProgressionStage.Share(own.Sum(e => e.Amount), p.TierBonusBasisPoints)
                || group.Where(e => e.IsGuaranteed).Sum(e => e.Amount) != ProgressionStage.Share(own.Where(e => e.IsGuaranteed).Sum(e => e.Amount), p.TierBonusBasisPoints))
            {
                yield return "Tier grants must be exactly the tier's share of the sequence's own rewards.";
                break;
            }
        }

        // ADR-0019: level-up rewards and the turn refill come only with a level gained, and the grants match the record.
        bool levelGained = p.LevelAfter > p.LevelBefore;
        if ((!levelGained && (p.LevelUpRewards.Count > 0 || p.RefillTurns))
            || p.LevelUpRewards.Any(r => r.Amount <= 0)
            || !SumOf(grants.Where(e => e.SourceType == LedgerSourceTypes.LevelUp)).SequenceEqual(WalletMath.Sum(p.LevelUpRewards)))
        {
            yield return "Level-up grants must match the progress record and need a level gained.";
        }

        foreach (var drop in p.LegacyDrops)
        {
            bool stoneOk = drop.Position >= 0 && drop.Position < run.Stones.Count
                && run.Stones[drop.Position].InstanceId == drop.StoneInstanceId
                && LegacyItems.IsLegacy(run.Stones[drop.Position]);
            bool rankOk = (drop.RankAfter == drop.RankBefore + 1 && drop.SurplusCharge == 0 && drop.CopiesAfter == 0)
                || (drop.RankAfter == drop.RankBefore && drop.RankBefore >= 1 && drop.SurplusCharge > 0 && drop.CopiesAfter == drop.CopiesBefore)
                // Legacy cards: a duplicate adds one copy to a card it does not level up yet.
                || (drop.RankAfter == drop.RankBefore && drop.RankBefore >= 1 && drop.SurplusCharge == 0 && drop.CopiesAfter == drop.CopiesBefore + 1);
            if (!stoneOk || !rankOk)
            {
                yield return "Legacy drops come from Legacy stones and either raise a rank by one, add one card copy or convert into surplus Charge.";
                break;
            }
        }

        if (p.LuckyRolls.Any(r => r.Won != (r.Roll < r.ChancePercent) || r.Roll is < 0 or > 99 || r.ChancePercent is < 0 or > 100))
        {
            yield return "A LuckyBonus wins exactly when its roll is below its chance.";
        }

        var charges = events.Where(e => e.Kind == TimelineEventKinds.ChargeAward).ToList();
        var reveals = events.Where(e => e.Kind == TimelineEventKinds.LegacyReveal).Select(e => (e.StoneInstanceId, e.OutcomeId)).ToList();
        if ((c.Total > 0 ? charges.Count != 1 || charges[0].Amount != c.Total : charges.Count != 0)
            || !reveals.Order().SequenceEqual(p.LegacyDrops.Select(d => ((string?)d.StoneInstanceId, (string?)d.ItemId)).Order()))
        {
            yield return "The timeline must show the Charge award and every Legacy drop exactly once.";
        }
    }

    /// <summary>
    /// Every reaction grant belongs to an executed reaction effect on its target, and every firing lists exactly the
    /// effects it executed, from its own source, at its own depth, set off by a replay of that source.
    /// </summary>
    private static IEnumerable<string> CheckReactions(ToppleRun run)
    {
        var events = run.AbilityEvents.GroupBy(a => a.Sequence).ToDictionary(g => g.Key, g => g.First());
        if (events.Count != run.AbilityEvents.Count)
        {
            yield return "Ability event sequences must be unique.";
            yield break;
        }

        foreach (var entry in run.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Reaction))
        {
            if (!ToppleEngine.TryParseReactionRuleId(entry.RuleId, out int sequence)
                || !events.TryGetValue(sequence, out var effect)
                || effect.Depth < 1
                || effect.TargetStoneId != entry.SourceId)
            {
                yield return "Reaction grants must belong to an executed reaction effect on their target stone.";
                yield break;
            }
        }

        var claimed = new HashSet<int>();
        foreach (var burst in run.Reactions)
        {
            bool sourceOk = burst.SourcePosition >= 0 && burst.SourcePosition < run.Stones.Count
                && run.Stones[burst.SourcePosition].InstanceId == burst.SourceStoneId;
            bool effectsOk = burst.Depth >= 1 && burst.Events.Count > 0 && burst.Events.Count == burst.TargetPositions.Count
                && burst.Events.Select((sequence, k) => (sequence, k)).All(x =>
                    claimed.Add(x.sequence)
                    && events.TryGetValue(x.sequence, out var effect)
                    && effect.SourceStoneId == burst.SourceStoneId
                    && effect.Depth == burst.Depth
                    && burst.TargetPositions[x.k] >= 0 && burst.TargetPositions[x.k] < run.Stones.Count
                    && run.Stones[burst.TargetPositions[x.k]].InstanceId == effect.TargetStoneId);
            bool triggerOk = burst.TriggerEvent is not { } trigger
                || (events.TryGetValue(trigger, out var replay)
                    && replay.RuleId == ToppleEngine.ReplayRule
                    && replay.TargetStoneId == burst.SourceStoneId
                    && replay.Depth == burst.Depth - 1);
            if (!sourceOk || !effectsOk || !triggerOk)
            {
                yield return "Reaction firings must match their executed effects.";
                yield break;
            }
        }

        if (run.AbilityEvents.Any(a => a.Depth >= 1 && !claimed.Contains(a.Sequence)))
        {
            yield return "Every reaction effect must belong to a firing.";
        }
    }
}
