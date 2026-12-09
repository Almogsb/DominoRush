using System.Globalization;

namespace DominoRush.Domain;

/// <summary>The battle state a TOPPLE freezes: shields held, how many fit, and the charges already stored.</summary>
public sealed record BattleSnapshot(int Shields, int MaxShields, int Charges)
{
    public static BattleSnapshot Of(PlayerState state, GameConfig config) =>
        new(state.Battle.Shields, BattleMath.MaxShields(state, config), state.Battle.Charges.Count);

    /// <summary>A new player's battle state, for resolutions outside a player (specs, simulations).</summary>
    public static BattleSnapshot Start(GameConfig config) => new(0, config.Battle?.Shield.StartMax ?? 0, 0);
}

public sealed record BattleStageResult(ToppleBattle? Battle, IReadOnlyList<RewardLedgerEntry> Entries);

/// <summary>
/// Continuation spec 2 at TOPPLE, after the progression stage. Only stones that actually activated count (a safety stop
/// leaves later stones out), and a Chain replay of an ATTACK or SHIELD stone counts again when the config says so. One
/// charge per TOPPLE; a charge or shields with no room become Coins, as ordinary ledger entries of the run.
/// </summary>
public static class BattleStage
{
    public const string ChargeOverflowSource = "attack-charge";
    public const string ShieldOverflowSource = "shield";

    /// <summary>The most ledger entries the stage adds (charge overflow, shield overflow); reserved below the reward cap.</summary>
    public static int MaxEntries(GameConfig config) => config.Battle is null ? 0 : 2;

    /// <summary>Run ids are unique per player, so the charge a run grants is too.</summary>
    public static string ChargeIdOf(string runId) => "charge_" + runId;

    public static BattleStageResult Run(
        IReadOnlyList<PlacedStone> stones,
        GameConfig config,
        ToppleEngineResult engine,
        BattleSnapshot snapshot,
        string runId,
        int firstEntryIndex)
    {
        if (config.Battle is not { } rules)
        {
            return new BattleStageResult(null, []);
        }

        bool qualifying = stones.Count >= config.Sequence.MinimumQualifyingLength;
        var activated = engine.AbilityEvents
            .Where(e => e.Depth == 0 && e.RuleId.StartsWith("ability:", StringComparison.Ordinal))
            .Select(e => e.SourceStoneId)
            .ToHashSet(StringComparer.Ordinal);
        var replays = engine.AbilityEvents
            .Where(e => e.RuleId == ToppleEngine.ReplayRule)
            .GroupBy(e => e.TargetStoneId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        bool eligible = qualifying || !rules.RequiresQualifyingTopple;

        bool IsActiveAttack(PlacedStone s) => eligible && activated.Contains(s.InstanceId) && BattleMath.IsAttack(s);
        bool IsActiveShield(PlacedStone s) => eligible && activated.Contains(s.InstanceId) && BattleMath.IsShield(s);

        int attackStones = stones.Count(IsActiveAttack);
        int bestConsecutive = BattleMath.LongestRun(stones, IsActiveAttack);
        int attackReplays = stones.Where(IsActiveAttack).Sum(s => replays.GetValueOrDefault(s.InstanceId));
        int multiplier = BattleMath.AttackMultiplier(attackStones, bestConsecutive, attackReplays, rules.Attack);

        string? chargeId = null;
        long chargeOverflow = 0;
        if (multiplier > 0)
        {
            if (snapshot.Charges < rules.MaxAttackCharges)
            {
                chargeId = ChargeIdOf(runId);
            }
            else
            {
                chargeOverflow = rules.Attack.ChargeOverflowCoins;
            }
        }

        int shieldStones = stones.Count(IsActiveShield);
        int shieldReplays = rules.Shield.ReplaysGrant ? stones.Where(IsActiveShield).Sum(s => replays.GetValueOrDefault(s.InstanceId)) : 0;
        int granted = checked((shieldStones + shieldReplays) * rules.Shield.PerStone);
        int before = Math.Max(0, snapshot.Shields);
        int added = Math.Clamp(snapshot.MaxShields - before, 0, granted);
        long shieldOverflow = checked((granted - added) * rules.Shield.OverflowCoins);

        var entries = new List<RewardLedgerEntry>();
        int next = firstEntryIndex;
        void Add(long amount, string sourceId, string ruleId)
        {
            if (amount > 0)
            {
                entries.Add(new RewardLedgerEntry(
                    string.Create(CultureInfo.InvariantCulture, $"{runId}:{next++:D4}"), Currencies.Coins, amount, LedgerSourceTypes.Battle, sourceId, ruleId,

                    // Not guaranteed: it depends on the shields and charges held at TOPPLE, which the preview does not know.
                    IsGuaranteed: false));
            }
        }

        Add(chargeOverflow, ChargeOverflowSource, "battle:charge-overflow");
        Add(shieldOverflow, ShieldOverflowSource, "battle:shield-overflow");

        var battle = new ToppleBattle(
            attackStones, bestConsecutive, attackReplays, multiplier, chargeId, chargeOverflow,
            shieldStones, granted, before, before + added, snapshot.MaxShields, shieldOverflow);
        return new BattleStageResult(battle, entries);
    }
}
