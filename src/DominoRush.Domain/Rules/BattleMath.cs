using System.Globalization;

namespace DominoRush.Domain;

/// <summary>
/// The pure battle rules of continuation spec 2-4. Every number comes from <see cref="BattleRules"/>; all arithmetic is
/// integer (basis points), so the server and the browser compute the same marker position from the same inputs.
/// </summary>
public static class BattleMath
{
    public const int OneX = 10_000;

    /// <summary>No armed-attack damage bonus (Domino Rush 2.0 armed runs add to this).</summary>
    public const int NoBonusBasisPoints = 10_000;

    /// <summary>The bar of the timing game, in basis points (0-10000); the centre is <see cref="BarCentre"/>.</summary>
    public const int BarWidth = 10_000;

    public const int BarCentre = 5_000;

    /// <summary>Stream purpose of a session's timing seed; the context is the session id.</summary>
    public const string SeedPurpose = "battle-seed";

    /// <summary>Stream purpose of the daily practice rivals; the context is player, day and rival.</summary>
    public const string RivalPurpose = "battle-rival";

    public static bool IsAttack(PlacedStone stone) =>
        string.Equals(stone.VisibleAttributes.AbilityId, KnownAbilities.AttackCharge, StringComparison.Ordinal);

    public static bool IsShield(PlacedStone stone) =>
        string.Equals(stone.VisibleAttributes.AbilityId, KnownAbilities.ShieldGrant, StringComparison.Ordinal);

    /// <summary>The longest run of adjacent stones that satisfy <paramref name="match"/>.</summary>
    public static int LongestRun(IReadOnlyList<PlacedStone> stones, Func<PlacedStone, bool> match)
    {
        int best = 0;
        int run = 0;
        foreach (var stone in stones.OrderBy(s => s.Position))
        {
            run = match(stone) ? run + 1 : 0;
            best = Math.Max(best, run);
        }

        return best;
    }

    /// <summary>
    /// The attack multiplier of a toppled sequence: the larger of the count step (ATTACK stones plus Chain re-triggers of
    /// them) and the consecutive step (the longest adjacent run), capped by maxAttackMultiplier; 0 without ATTACK stones.
    /// </summary>
    public static int AttackMultiplier(int attackStones, int bestConsecutive, int retriggers, AttackRules rules)
    {
        if (attackStones <= 0)
        {
            return 0;
        }

        int count = attackStones + (rules.ReplaysCount ? Math.Max(0, retriggers) : 0);
        int byCount = Step(rules.ByCount, count);
        int byConsecutive = Step(rules.ByConsecutive, bestConsecutive);
        return Math.Clamp(Math.Max(Math.Max(byCount, byConsecutive), 1), 1, rules.MaxAttackMultiplier);
    }

    /// <summary>The multiplier of the highest step reached; 0 when none is.</summary>
    public static int Step(IReadOnlyList<AttackMultiplierStep> steps, int value)
    {
        int multiplier = 0;
        foreach (var step in steps)
        {
            if (value >= step.AtLeast)
            {
                multiplier = Math.Max(multiplier, step.Multiplier);
            }
        }

        return multiplier;
    }

    /// <summary>Shields a player can hold: the start value plus the Machine's Shield Capacity bonus, never above the cap.</summary>
    public static int MaxShields(PlayerState state, GameConfig config) =>
        state.Tower is { } tower && config.Tower is not null
            ? Math.Max(0, tower.MaxShields)
            : config.Battle is not { } rules
                ? 0
                : Math.Clamp(rules.Shield.StartMax + Math.Max(0, MetaEffects.Compute(state, config).ExtraShieldCapacity), 0, rules.Shield.Cap);

    /// <summary><c>shieldFactor = max(minShieldFactor, 1 - reductionPerShield x shields)</c>, in basis points.</summary>
    public static int ShieldFactor(int targetShields, ShieldRules rules)
    {
        long factor = OneX - ((long)rules.ReductionPerShieldBasisPoints * Math.Max(0, targetShields));
        return (int)Math.Clamp(Math.Max(factor, rules.MinFactorBasisPoints), 0, OneX);
    }

    /// <summary><c>effectiveMultiplier = max(1, attackMultiplier x shieldFactor)</c>, in basis points.</summary>
    public static int EffectiveMultiplier(int attackMultiplier, int shieldFactorBasisPoints) =>
        (int)Math.Max(OneX, (long)attackMultiplier * shieldFactorBasisPoints);

    /// <summary>The base attack reward of the attacker's level: the table step, then a fixed amount per level above it.</summary>
    public static long BaseReward(int level, AttackRules rules)
    {
        var steps = rules.BaseRewardByLevel.OrderBy(s => s.Level).ToList();
        var step = steps.LastOrDefault(s => s.Level <= level) ?? steps[0];
        long above = level > steps[^1].Level ? checked((level - steps[^1].Level) * rules.BaseRewardPerLevelAbove) : 0;
        return checked(step.Coins + above);
    }

    /// <summary><c>round(base x effectiveMultiplier x timingBonus)</c>, clamped to maxRewardPerAttack (at least 1 Coin).</summary>
    public static long AttackReward(long baseReward, int effectiveMultiplierBasisPoints, int timingBonusBasisPoints, long maxReward)
    {
        decimal value = baseReward * (decimal)effectiveMultiplierBasisPoints / OneX * timingBonusBasisPoints / OneX;
        long rounded = (long)Math.Round(value, MidpointRounding.AwayFromZero);
        return Math.Clamp(rounded, 1, maxReward);
    }

    /// <summary>
    /// What a real defender loses (spec 3.4): a share of the attacker's base reward, at most a share of the balance, at
    /// most what is left of the daily cap, and never below the protected floor; 0 when losses are off.
    /// </summary>
    public static long DefenderLoss(long baseReward, long defenderCoins, long lossToday, DefenderRules rules)
    {
        if (!rules.LossEnabled || defenderCoins <= rules.ProtectedCoinFloor)
        {
            return 0;
        }

        long wanted = baseReward * rules.LossPercentOfBase / 100;
        long byBalance = defenderCoins * rules.MaxLossPercentOfBalance / 100;
        long byDay = Math.Max(0, rules.DailyLossCap - lossToday);
        long byFloor = defenderCoins - rules.ProtectedCoinFloor;
        return Math.Max(0, Math.Min(Math.Min(wanted, byBalance), Math.Min(byDay, byFloor)));
    }

    /// <summary>The server day (UTC) a daily cap counts.</summary>
    public static string DayOf(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The marker pattern of a session seed: a period between the configured bounds, a start point and a direction.</summary>
    public static TimingPattern PatternOf(long seed, TimingRules rules)
    {
        ulong value = unchecked((ulong)seed);
        int span = rules.MaxPeriodMs - rules.MinPeriodMs + 1;
        int period = rules.MinPeriodMs + (int)(value % (ulong)span);
        int phase = (int)((value >> 20) % (BarWidth + 1));
        int direction = ((value >> 40) & 1) == 0 ? 1 : -1;
        return new TimingPattern(period, phase, direction, rules.DurationMs);
    }

    /// <summary>
    /// The marker position (0-10000) <paramref name="elapsedMs"/> after the start: it moves BarWidth every PeriodMs and
    /// bounces at both ends. Integer arithmetic only; the browser uses the same formula to draw the marker.
    /// </summary>
    public static int MarkerAt(TimingPattern pattern, long elapsedMs)
    {
        long travel = Math.Max(0, elapsedMs) * BarWidth / pattern.PeriodMs;
        long position = pattern.PhaseBasisPoints + (pattern.Direction * travel);
        long cycle = 2L * BarWidth;
        long x = ((position % cycle) + cycle) % cycle;
        return (int)(x > BarWidth ? cycle - x : x);
    }

    /// <summary>The zone of a marker position: the narrowest zone that contains it, or MISS (x1) outside all zones.</summary>
    public static (string Zone, int BonusBasisPoints) ZoneOf(int markerBasisPoints, TimingRules rules)
    {
        int distance = Math.Abs(markerBasisPoints - BarCentre);
        foreach (var zone in rules.Zones.OrderBy(z => z.HalfWidthBasisPoints))
        {
            if (distance <= zone.HalfWidthBasisPoints)
            {
                return (zone.Id, zone.BonusBasisPoints);
            }
        }

        return (TimingZones.Miss, OneX);
    }

    /// <summary>
    /// Anti-cheat of a reported tap (spec 4): not faster than a human reaction, not after the marker stopped, and never
    /// later than the server has itself observed since the session started (plus the clock slack). Null when valid.
    /// </summary>
    public static GameError? CheckTap(long tapMs, long serverElapsedMs, TimingRules rules)
    {
        if (tapMs < rules.MinReactionMs)
        {
            return new GameError(GameErrorCode.InvalidTiming, "The tap came sooner than a human can react.");
        }

        if (tapMs > rules.DurationMs)
        {
            return new GameError(GameErrorCode.InvalidTiming, "The tap came after the marker stopped.");
        }

        if (tapMs > serverElapsedMs + rules.ClockSlackMs)
        {
            return new GameError(GameErrorCode.InvalidTiming, "The tap time is later than the server observed.");
        }

        return null;
    }

    /// <summary>
    /// Judges a submitted session (spec 3.3, 4): an expired session is a MISS whatever the tap; no tap is a MISS; a tap
    /// that fails <see cref="CheckTap"/> is refused and leaves the session open. The reward never depends on the target's
    /// current state: the shield snapshot and the multiplier were frozen at start.
    /// </summary>
    public static GameResult<AttackJudgement> Judge(AttackSession session, long? tapMs, DateTimeOffset now, BattleRules rules)
    {
        int factor = ShieldFactor(session.TargetShieldSnapshot, rules.Shield);
        int effective = EffectiveMultiplier(session.Charge.Multiplier, factor);
        long elapsed = (long)Math.Floor((now - session.CreatedAt).TotalMilliseconds);
        bool expired = now > session.ExpiresAt;
        string zone = TimingZones.Miss;
        int bonus = OneX;
        int? marker = null;
        long? tap = null;
        if (!expired && tapMs is { } reported)
        {
            if (CheckTap(reported, elapsed, rules.Timing) is { } refused)
            {
                return refused;
            }

            tap = reported;
            marker = MarkerAt(session.Pattern, reported);
            (zone, bonus) = ZoneOf(marker.Value, rules.Timing);
        }

        long reward = AttackReward(session.BaseReward, effective, bonus, rules.Attack.MaxRewardPerAttack);
        return GameResult<AttackJudgement>.Ok(new AttackJudgement(zone, bonus, tap, marker, factor, effective, reward, expired));
    }

    /// <summary>
    /// Judges a line-mode attack on the Stoke bar (D11): the same <see cref="StokeMath.ZoneFor"/> the Stoke side game
    /// uses, with PERFECT x2, GREAT x1.5, GOOD x1.2 and MISS x1. No tap or an expired session is a MISS.
    /// </summary>
    public static GameResult<AttackJudgement> JudgeStoke(
        AttackSession session,
        long? tapMs,
        DateTimeOffset now,
        BattleRules rules,
        StokeRules stoke)
    {
        int factor = ShieldFactor(session.TargetShieldSnapshot, rules.Shield);
        int effective = EffectiveMultiplier(session.Charge.Multiplier, factor);
        long elapsed = (long)Math.Floor((now - session.CreatedAt).TotalMilliseconds);
        bool expired = now > session.ExpiresAt;
        string zone = TimingZones.Miss;
        int bonus = OneX;
        long? tap = null;
        if (!expired && tapMs is { } reported)
        {
            if (reported < rules.Timing.MinReactionMs)
            {
                return new GameError(GameErrorCode.InvalidTiming, "The tap came sooner than a human can react.");
            }

            if (reported > stoke.BarMilliseconds)
            {
                return new GameError(GameErrorCode.InvalidTiming, "The tap came after the Stoke bar stopped.");
            }

            if (reported > elapsed + rules.Timing.ClockSlackMs)
            {
                return new GameError(GameErrorCode.InvalidTiming, "The tap time is later than the server observed.");
            }

            tap = reported;
            var stokeZone = StokeMath.ZoneFor(session.StokeSeed ?? 0, (int)reported, stoke);
            (zone, bonus) = stokeZone switch
            {
                StokeZone.Perfect => (TimingZones.Perfect, 20_000),
                StokeZone.Great => (TimingZones.Great, 15_000),
                StokeZone.Good => (TimingZones.Good, 12_000),
                _ => (TimingZones.Miss, OneX),
            };
        }

        long reward = AttackReward(session.BaseReward, effective, bonus, rules.Attack.MaxRewardPerAttack);
        return GameResult<AttackJudgement>.Ok(new AttackJudgement(zone, bonus, tap, null, factor, effective, reward, expired));
    }

    /// <summary>Display name of a real player in another player's log; player ids are never shown in full.</summary>
    public static string PlayerName(string playerId) =>
        "Player " + (playerId.Length > 4 ? playerId[^4..] : playerId).ToUpperInvariant();

    /// <summary>Whether a defender's log line still offers revenge: within the window and not avenged yet.</summary>
    public static bool CanRevenge(AttackLogEntry entry, BattleRules rules, DateTimeOffset now) =>
        entry.Role == AttackRoles.Defender
        && !entry.RevengeTaken
        && now - entry.At <= TimeSpan.FromSeconds(rules.Targeting.RevengeWindowSeconds);

    /// <summary>
    /// The practice rivals of a player for a server day: names from config, shields and Coins drawn per player, day and
    /// rival, so they are stable within a day and fresh the next.
    /// </summary>
    public static IReadOnlyList<RivalState> RivalsFor(string playerId, string day, RivalRules rules, IRandomStreamFactory random)
    {
        var rivals = new List<RivalState>();
        for (int i = 0; i < rules.Names.Count; i++)
        {
            var stream = random.Create(RivalPurpose, string.Create(CultureInfo.InvariantCulture, $"{playerId}|{day}|{i}"));
            int shields = (int)stream.NextInt64(rules.MaxShields + 1L);
            long coins = rules.MinCoins + stream.NextInt64(rules.MaxCoins - rules.MinCoins + 1);
            rivals.Add(new RivalState(RivalId(i), shields, coins, day));
        }

        return rivals;
    }

    public static string RivalId(int index) => string.Create(CultureInfo.InvariantCulture, $"rival-{index + 1:D2}");
}
