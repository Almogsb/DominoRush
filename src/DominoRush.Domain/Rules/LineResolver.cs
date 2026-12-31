using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DominoRush.Domain;

/// <summary>The committed answer of one knock: the new player state and the immutable record of the knock.</summary>
public sealed record LineKnockOutcome(PlayerState State, LineKnock Knock);

/// <summary>
/// Resolves one STRIKE (Domino Rush 2.0): draws exactly one tile from the seeded stream, then resolves reactions (Fire,
/// Chain) in the same unit of work. The line is endless; a break ends the run and keeps everything already granted.
/// </summary>
public static class LineResolver
{
    private sealed record Work(LineTile Tile, int ShareBp, bool IsReplay, bool FromReaction, bool ForcedMatch = false);

    /// <summary>
    /// One knock. The caller has already checked the bet, the turns, the revision and idempotency; the result is applied
    /// through <see cref="Economy"/> so the wallet always equals the ledger. <paramref name="bet"/> multiplies every
    /// currency payout of this knock by the exact integer bet; tokens, shields and run state are never multiplied.
    /// </summary>
    public static LineKnockOutcome Resolve(
        PlayerState state,
        GameConfig config,
        string knockId,
        string chargeId,
        string idempotencyKey,
        DateTimeOffset now,
        int bet = 1)
    {
        if (bet < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(bet), "bet must be at least 1.");
        }

        var line = state.Line ?? throw new InvalidOperationException("The player has no line state.");
        var rules = config.Line ?? throw new InvalidOperationException("The active config has no line rules.");
        var battle = config.Battle;
        int maxRewardEvents = rules.Safety.MaxRewardEvents;
        int maxCascadeTiles = rules.Safety.MaxCascadeTiles;

        long position = line.Position;
        int? openPip = line.OpenPip;
        int streak = line.Streak;
        bool keyArmed = line.KeyArmed;
        bool skipArmed = line.SkipArmed;
        bool fireArmed = line.FireArmed;
        int graceLeft = line.GraceSavesLeft >= 0 ? line.GraceSavesLeft : rules.Effects?.GraceSaves ?? 0;
        bool armedAttack = line.ArmedAttack;
        bool armedBonus = line.ArmedBonus;
        var mysteries = line.PendingMysteries.ToList();
        var families = line.RecentFamilies.ToList();
        var reveals = new List<LineReveal>();
        var patterns = new List<string>();
        var changes = new List<CurrencyChange>();
        bool broke = false;
        bool safety = false;
        int rewardEvents = 0;
        int revealsThisKnock = 0;
        int shieldsGranted = 0;
        int tokensGranted = 0;
        bool sawFire = false;
        bool sawChain = false;
        var paidValueRuns = new HashSet<int>();
        int multiplier = LineMath.MultiplierBp(streak, rules.Multiplier);
        int initialStreak = streak;
        int bestStreak = streak;

        var queue = new Queue<Work>();
        queue.Enqueue(new Work(LineMath.TileAt(line.StreamSeed, position++, config), LineMath.BasisPoints, false, false));

        while (queue.Count > 0 && !broke)
        {
            if (revealsThisKnock >= maxCascadeTiles || rewardEvents >= maxRewardEvents)
            {
                safety = true;
                break;
            }

            var work = queue.Dequeue();
            var tile = work.Tile;
            int? openBefore = openPip;
            bool wild = LineMath.IsWild(tile);
            bool matched = work.ForcedMatch || LineMath.Matches(openPip, tile);
            bool bridged = false;
            bool fireForced = false;
            bool primary = !work.IsReplay && !work.FromReaction;
            if (primary && fireArmed)
            {
                fireArmed = false;
                if (!matched)
                {
                    matched = true;
                    fireForced = true;
                }
            }

            if (!matched && keyArmed && !work.IsReplay)
            {
                matched = true;
                bridged = true;
                keyArmed = false;
            }

            if (!matched && (skipArmed || graceLeft > 0) && !work.IsReplay)
            {
                // Skip saves exactly one mismatch; Rocco's grace saves catch the first mismatches of a run for no payout.
                bool bySkip = skipArmed;
                if (bySkip)
                {
                    skipArmed = false;
                }
                else
                {
                    graceLeft--;
                }

                reveals.Add(new LineReveal(revealsThisKnock, tile.TypeId, tile.LeftPip, tile.RightPip, openBefore, false, false, wild, multiplier, [], bySkip ? "SkipSave" : "GraceSave"));
                revealsThisKnock++;
                continue;
            }

            if (!matched)
            {
                // The tile is still revealed (it broke the chain) but pays nothing.
                reveals.Add(new LineReveal(revealsThisKnock, tile.TypeId, tile.LeftPip, tile.RightPip, openBefore, false, work.IsReplay, wild, multiplier, [], Strikes(config, tile, null)));
                revealsThisKnock++;
                broke = true;
                break;
            }

            openPip = LineMath.NextOpenPip(openPip, tile, bridged || fireForced, work.ForcedMatch);
            if (!work.IsReplay)
            {
                streak++;
                bestStreak = Math.Max(bestStreak, streak);
            }

            var stone = config.FindStone(tile.TypeId) ?? throw new InvalidOperationException($"Unknown line stone '{tile.TypeId}'.");
            families.Add(stone.Family ?? StoneFamilies.Value);
            if (families.Count > LineState.RecentFamilyLimit)
            {
                families.RemoveRange(0, families.Count - LineState.RecentFamilyLimit);
            }

            multiplier = LineMath.MultiplierBp(streak, rules.Multiplier);
            int share = work.ShareBp;
            if (bridged)
            {
                share = share * (rules.Effects?.KeyBridgeShareBp ?? LineMath.BasisPoints) / LineMath.BasisPoints;
            }

            if (string.Equals(stone.Family, StoneFamilies.Reaction, StringComparison.Ordinal))
            {
                share = share * LineMath.ReactionShareBp / LineMath.BasisPoints;
            }

            var rewards = wild ? [] : ScaleRewards(LineMath.Payout(stone, multiplier, share), bet);
            foreach (var reward in rewards)
            {
                changes.Add(new CurrencyChange(reward.RewardType, reward.Amount, LedgerReasons.Line, knockId));
                rewardEvents++;
            }

            bool isMystery = string.Equals(tile.TypeId, LineMath.MysteryStone, StringComparison.Ordinal);
            if (isMystery && !work.IsReplay)
            {
                var pick = LineMath.MysteryPickFor(config, stone, $"{knockId}:{revealsThisKnock}");
                if (pick.Max > 0)
                {
                    // The bet is baked into the stored range, so the run-end payout scales with this knock's bet.
                    mysteries.Add(new PendingMystery(
                        $"{knockId}:{revealsThisKnock}",
                        stone.Family ?? StoneFamilies.Value,
                        pick.RewardType,
                        checked(pick.Min * bet),
                        checked(pick.Max * bet)));
                }
            }

            if (string.Equals(tile.TypeId, LineMath.FireStone, StringComparison.Ordinal) && !work.IsReplay)
            {
                sawFire = true;
                if (rules.Effects?.FireForcesNext == true)
                {
                    fireArmed = true;
                }
                else
                {
                    for (int i = 0; i < 2; i++)
                    {
                        queue.Enqueue(new Work(LineMath.TileAt(line.StreamSeed, position++, config), LineMath.ReactionShareBp, false, true));
                    }
                }
            }

            if (string.Equals(tile.TypeId, LineMath.ChainStone, StringComparison.Ordinal) && !work.IsReplay)
            {
                sawChain = true;
                int chainTargets = Math.Max(0, rules.Effects?.ChainTargets ?? 3);
                int chainShare = rules.Effects?.ChainShareBp ?? LineMath.ReactionShareBp;
                foreach (var previous in reveals.Where(r => r.Matched && !r.IsReplay).TakeLast(chainTargets).ToList())
                {
                    var previousStone = config.FindStone(previous.TypeId);
                    if (previousStone is not null)
                    {
                        queue.Enqueue(new Work(new LineTile(previous.TypeId, previous.LeftPip, previous.RightPip), chainShare, true, true));
                    }
                }
            }

            if (string.Equals(tile.TypeId, LineMath.AttackStone, StringComparison.Ordinal) && !work.IsReplay)
            {
                if (armedAttack)
                {
                    long overflow = battle?.Attack.ChargeOverflowCoins ?? 25;
                    if (overflow > 0)
                    {
                        changes.Add(new CurrencyChange(Currencies.Coins, checked(overflow * bet), LedgerReasons.Line, knockId));
                    }
                }
                else
                {
                    armedAttack = true;
                    if (streak >= rules.Patterns.ArmedRunStreak)
                    {
                        armedBonus = true;
                        patterns.Add("ArmedRun");
                    }
                }
            }

            if (!work.IsReplay)
            {
                EnqueueLineReactions(queue, tile, config, line.StreamSeed, ref position, ref skipArmed, ref keyArmed);
            }

            if (string.Equals(tile.TypeId, LineMath.ShieldStone, StringComparison.Ordinal) && !work.IsReplay && shieldsGranted == 0)
            {
                shieldsGranted = 1;
            }

            // Value Run: the trailing run of Value-family reveals pays each configured step once per knock.
            int valueRun = TrailingValueRun(families, config);
            if (valueRun > 1 && !paidValueRuns.Contains(valueRun) && rules.Patterns.ValueRunStep(valueRun) is { } step)
            {
                paidValueRuns.Add(valueRun);
                patterns.Add($"ValueRun{valueRun}");
                if (step.Coins > 0)
                {
                    changes.Add(new CurrencyChange(Currencies.Coins, checked(step.Coins * bet), LedgerReasons.LinePattern, knockId));
                    rewardEvents++;
                }

                if (step.Gems > 0)
                {
                    changes.Add(new CurrencyChange(Currencies.Gems, checked(step.Gems * bet), LedgerReasons.LinePattern, knockId));
                    rewardEvents++;
                }
            }

            reveals.Add(new LineReveal(revealsThisKnock, tile.TypeId, tile.LeftPip, tile.RightPip, openBefore, true, work.IsReplay, wild, multiplier, rewards, Strikes(config, tile, bridged ? "KeyBridge" : fireForced ? "FireForced" : null)));
            revealsThisKnock++;
        }

        // Reaction Duo: Fire and Chain in the same knock, once per knock.
        if (sawFire && sawChain)
        {
            patterns.Add("ReactionDuo");
            if (rules.Patterns.ReactionDuo.Amount > 0)
            {
                changes.Add(new CurrencyChange(rules.Patterns.ReactionDuo.RewardType, checked(rules.Patterns.ReactionDuo.Amount * bet), LedgerReasons.LinePattern, knockId));
                rewardEvents++;
            }
        }

        bool attackPending = false;
        if (broke)
        {
            // The run ends: pending Mysteries resolve, then the armed attack fires.
            foreach (var mystery in mysteries)
            {
                long amount = ResolveMystery(mystery, streak, rules);
                if (amount > 0)
                {
                    changes.Add(new CurrencyChange(mystery.RewardType, amount, LedgerReasons.LineMystery, knockId));
                }
            }

            mysteries.Clear();
            attackPending = armedAttack;
            streak = 0;
            openPip = null;
            keyArmed = false;
            skipArmed = false;
            fireArmed = false;
            graceLeft = rules.Effects?.GraceSaves ?? 0;
        }

        int multiplierAfter = LineMath.MultiplierBp(streak, rules.Multiplier);

        // Tokens: a Perfect Line or enough reveals in this knock; at most one per knock.
        bool wantToken = revealsThisKnock >= rules.Tokens.RevealsPerToken
            || (bestStreak > initialStreak && bestStreak >= rules.Tokens.PerfectLineAt && bestStreak % rules.Tokens.PerfectLineAt == 0);
        string? tokenChargeId = null;
        AttackCharge? minted = null;
        if (wantToken && tokensGranted < Math.Max(0, rules.Tokens.MaxPerKnock))
        {
            var (charge, overflow) = MintCharge(state, battle, chargeId, bestStreak, knockId, now);
            if (charge is not null)
            {
                minted = charge;
                tokenChargeId = charge.ChargeId;
                tokensGranted++;
                patterns.Add("PerfectLine");
            }

            if (overflow > 0)
            {
                changes.Add(new CurrencyChange(Currencies.Coins, checked(overflow * bet), LedgerReasons.Line, knockId));
            }
        }

        // A fired Attack brings the token its raid needs, only when the player has none: the armed flag stays until the
        // raid starts, so a token on every break would be free tokens for a player who keeps waiting.
        if (attackPending && minted is null && state.Battle.Charges.Count == 0)
        {
            minted = MintCharge(state, battle, chargeId, bestStreak, knockId, now).Charge;
            tokenChargeId = minted?.ChargeId;
        }

        // Shields: a Shield tile or enough reveals; at most one per knock.
        bool wantShield = shieldsGranted > 0 || revealsThisKnock >= rules.Shields.RevealsPerShield;
        int shieldsAfter = state.Battle.Shields;
        if (wantShield && shieldsGranted < Math.Max(1, rules.Shields.MaxPerKnock))
        {
            shieldsGranted = 1;
        }
        else if (!wantShield)
        {
            shieldsGranted = 0;
        }

        int shieldCap = ShieldCapacity(state, config);
        shieldsAfter = Math.Min(shieldCap, shieldsAfter + shieldsGranted);

        // Apply the rewards through the single ledger entry point.
        var paid = changes.Count == 0
            ? GameResult<PlayerState>.Ok(state)
            : Economy.Apply(state, changes, idempotencyKey, now, config.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
        if (!paid.IsSuccess)
        {
            throw new InvalidOperationException($"The line payout failed: {paid.Error.Message}");
        }

        var charges = state.Battle.Charges.ToList();
        if (minted is not null)
        {
            charges.Add(minted);
        }

        var nextLine = line with
        {
            Position = position,
            OpenPip = openPip,
            Streak = streak,
            MultiplierBp = multiplierAfter,
            RevealsThisKnock = revealsThisKnock,
            KeyArmed = keyArmed,
            SkipArmed = skipArmed,
            FireArmed = fireArmed,
            GraceSavesLeft = graceLeft,
            ArmedAttack = armedAttack,
            ArmedBonus = armedBonus,
            PendingMysteries = mysteries,
            RecentFamilies = families,
            TotalKnocks = line.TotalKnocks + 1,
            TotalReveals = line.TotalReveals + revealsThisKnock,
            UpdatedAt = now,
        };

        var next = paid.Value with
        {
            Line = nextLine,
            Battle = state.Battle with { Charges = charges, Shields = shieldsAfter },
        };

        var totals = WalletMath.Sum(changes.Select(c => new RewardAmount(c.Currency, c.Amount)));
        var knock = new LineKnock(
            knockId,
            state.Revision + 1,
            now,
            config.ConfigVersion,
            line.LineId,
            line.Position,
            reveals,
            totals,
            patterns,
            broke,
            streak,
            multiplierAfter,
            safety,
            tokenChargeId,
            shieldsGranted,
            armedAttack,
            attackPending,
            string.Empty,
            bet);
        return new LineKnockOutcome(next, knock with { OutcomeHash = LineOutcomeHasher.Compute(knock) });
    }

    private static IReadOnlyList<RewardAmount> ScaleRewards(IReadOnlyList<RewardAmount> rewards, int bet) =>
        bet == 1
            ? rewards
            : rewards.Select(r => new RewardAmount(r.RewardType, checked(r.Amount * bet))).ToList();

    private static void EnqueueLineReactions(
        Queue<Work> queue,
        LineTile tile,
        GameConfig config,
        string seed,
        ref long position,
        ref bool skipArmed,
        ref bool keyArmed)
    {
        var effects = config.Line?.Effects;
        if (string.Equals(tile.TypeId, LineMath.EchoStone, StringComparison.Ordinal))
        {
            int targets = Math.Max(0, effects?.EchoTargets ?? 3);
            int share = effects?.EchoShareBp ?? LineMath.ReactionShareBp;
            for (int i = 0; i < targets; i++)
            {
                queue.Enqueue(new Work(LineMath.TileAt(seed, position++, config), share, false, true));
            }
        }
        else if (string.Equals(tile.TypeId, LineMath.BombStone, StringComparison.Ordinal))
        {
            int targets = Math.Max(0, effects?.BombTargets ?? 2);
            int share = effects?.BombShareBp ?? LineMath.ReactionShareBp;
            for (int i = 0; i < targets; i++)
            {
                queue.Enqueue(new Work(LineMath.TileAt(seed, position++, config), share, false, true, true));
            }
        }
        else if (string.Equals(tile.TypeId, LineMath.SkipStone, StringComparison.Ordinal))
        {
            skipArmed = true;
        }
        else if (string.Equals(tile.TypeId, LineMath.KeyStone, StringComparison.Ordinal))
        {
            keyArmed = true;
        }
    }

    /// <summary>Base charge multiplier: x1, raised by the streak at the Perfect Line (integer multiplier, capped x2).</summary>
    public static int ChargeMultiplier(int streak) =>
        Math.Clamp(1 + Math.Min(10, Math.Max(0, streak)) / 10, 1, 2);

    private static (AttackCharge? Charge, long Overflow) MintCharge(
        PlayerState state,
        BattleRules? battle,
        string chargeId,
        int streak,
        string knockId,
        DateTimeOffset now)
    {
        int max = battle?.MaxAttackCharges ?? 3;
        if (state.Battle.Charges.Count >= max)
        {
            return (null, battle?.Attack.ChargeOverflowCoins ?? 25);
        }

        return (new AttackCharge(chargeId, ChargeMultiplier(streak), knockId, now), 0);
    }

    private static int ShieldCapacity(PlayerState state, GameConfig config)
    {
        if (state.Tower is { } tower && config.Tower is not null)
        {
            return Math.Max(0, tower.MaxShields);
        }

        return config.Battle?.Shield.Cap ?? 6;
    }

    /// <summary>The trailing count of Value-family entries in the recent family list.</summary>
    private static int TrailingValueRun(IReadOnlyList<string> families, GameConfig config)
    {
        int count = 0;
        for (int i = families.Count - 1; i >= 0 && string.Equals(families[i], StoneFamilies.Value, StringComparison.Ordinal); i--)
        {
            count++;
        }

        return count;
    }

    private static string? Strikes(GameConfig config, LineTile tile, string? overrideAbility)
    {
        if (overrideAbility is not null)
        {
            return overrideAbility;
        }

        return config.FindStone(tile.TypeId)?.AbilityId;
    }

    /// <summary>Mystery: a deterministic value in the stored range, raised by the streak and capped by config.</summary>
    public static long ResolveMystery(PendingMystery mystery, int streak, LineRules rules)
    {
        long span = Math.Max(0, mystery.BaseMax - mystery.BaseMin);
        ulong hash = LineMath.Mix(LineMath.StableHash(mystery.TileId, streak));
        long baseValue = mystery.BaseMin + (span == 0 ? 0 : (long)(hash % (ulong)(span + 1)));
        int factor = LineMath.BasisPoints + rules.Patterns.MysteryStreakBp * Math.Max(0, streak);
        long value = baseValue * factor / LineMath.BasisPoints;
        return Math.Clamp(value, 0, rules.Patterns.MysteryCap == 0 ? value : rules.Patterns.MysteryCap);
    }
}

/// <summary>The outcome hash of a knock: a SHA-256 over its canonical fields, so a stored knock cannot be altered.</summary>
public static class LineOutcomeHasher
{
    public static string Compute(LineKnock knock)
    {
        var builder = new StringBuilder();
        void Add(string value) => builder.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append('|');

        Add(knock.KnockId);
        Add(knock.ConfigVersion);
        Add(knock.LineId);
        Add(knock.FirstPosition.ToString(CultureInfo.InvariantCulture));
        foreach (var reveal in knock.Reveals)
        {
            Add(reveal.TypeId);
            Add(reveal.Matched ? "1" : "0");
            Add(reveal.IsReplay ? "1" : "0");
            Add(string.Join(",", reveal.Rewards.Select(r => $"{r.RewardType}={r.Amount}").OrderBy(s => s, StringComparer.Ordinal)));
        }

        Add(string.Join(",", knock.Totals.Select(t => $"{t.RewardType}={t.Amount}").OrderBy(s => s, StringComparer.Ordinal)));
        Add(string.Join(",", knock.Patterns.OrderBy(s => s, StringComparer.Ordinal)));
        Add(knock.Broke ? "1" : "0");
        Add(knock.StreakAfter.ToString(CultureInfo.InvariantCulture));
        Add(knock.TokenChargeId ?? string.Empty);
        Add(knock.ShieldsGranted.ToString(CultureInfo.InvariantCulture));
        Add(knock.AttackPending ? "1" : "0");
        if (knock.Bet != 1)
        {
            Add("bet:" + knock.Bet.ToString(CultureInfo.InvariantCulture));
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }
}
