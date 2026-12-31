namespace DominoRush.Domain;

/// <summary>
/// One change of a wallet balance (continuation spec 5). Every Coin and Gem change is one of these, committed in the
/// same state as the wallet change, so the wallet can always be explained by the ledger.
/// </summary>
/// <param name="Seq">1-based position in the player's ledger; never reused.</param>
/// <param name="Reason">The transaction type, one of <see cref="LedgerReasons"/>.</param>
/// <param name="Source">What caused it: a run id, an attack session id, a quest id, a pack id.</param>
/// <param name="IdempotencyKey">The key of the intent that committed it; one intent never applies twice.</param>
/// <param name="BalanceAfter">The balance of <paramref name="Currency"/> right after this transaction.</param>
public sealed record CurrencyTransaction(
    long Seq,
    string Currency,
    long Amount,
    string Reason,
    string Source,
    string IdempotencyKey,
    DateTimeOffset At,
    long BalanceAfter);

/// <summary>
/// The player's currency ledger. <see cref="Net"/> sums every transaction by currency, so the audit can check that each
/// commit moved the wallet by exactly its transactions; <see cref="Recent"/> keeps the newest for display.
/// </summary>
public sealed record CurrencyLedger
{
    public long Count { get; init; }

    public IReadOnlyList<RewardAmount> Net { get; init; } = [];

    public IReadOnlyList<CurrencyTransaction> Recent { get; init; } = [];
}

/// <param name="Amount">Positive credits, negative debits; never zero.</param>
public sealed record CurrencyChange(string Currency, long Amount, string Reason, string Source);

/// <summary>Transaction types. The policy in <see cref="Economy"/> decides which may move which currency.</summary>
public static class LedgerReasons
{
    public const string Topple = "Topple";
    public const string AttackReward = "AttackReward";
    public const string AttackLoss = "AttackLoss";
    public const string DailyGift = "DailyGift";
    public const string LoginCollection = "LoginCollection";
    public const string MachineUpgrade = "MachineUpgrade";
    public const string EmpireBuild = "EmpireBuild";
    public const string QuestReward = "QuestReward";
    public const string SeasonReward = "SeasonReward";
    public const string Achievement = "Achievement";

    /// <summary>Gems exchanged for a configured pack of Coins (the only way Gems become Coins).</summary>
    public const string GemPackCoins = "GemPackCoins";

    /// <summary>Gems spent on a pack (Coins or turns).</summary>
    public const string GemPackSpend = "GemPackSpend";

    /// <summary>Reserved for a future, approved purchase integration; no code path uses it.</summary>
    public const string Purchase = "Purchase";

    /// <summary>A reward revealed by a line knock (Domino Rush 2.0 core).</summary>
    public const string Line = "Line";

    /// <summary>A line pattern bonus (Value Run, Reaction Duo, Perfect Line).</summary>
    public const string LinePattern = "LinePattern";

    /// <summary>A delayed Mystery reward resolved at the end of a line run.</summary>
    public const string LineMystery = "LineMystery";

    /// <summary>Tower tribute collected by its owner.</summary>
    public const string Tower = "Tower";

    /// <summary>Tower upgrade or repair paid from the wallet.</summary>
    public const string TowerSpend = "TowerSpend";
}

public static class Currencies
{
    public const string Coins = "Coins";
    public const string Gems = "Gems";
}

/// <summary>
/// The single entry point of every Coin and Gem change (continuation spec 5). Coins and Gems stay strictly separate: no
/// reason ever turns Coins into Gems, Gems become Coins only through configured packs, and money (a future purchase)
/// can only ever credit Gems.
/// </summary>
public static class Economy
{
    /// <summary>Newest transactions kept in the state for display when the config does not say otherwise.</summary>
    public const int DefaultRecentLimit = 100;

    private static readonly Dictionary<string, (string[] Credit, string[] Debit)> Policy = new(StringComparer.Ordinal)
    {
        [Currencies.Coins] = (
            [LedgerReasons.Topple, LedgerReasons.AttackReward, LedgerReasons.DailyGift, LedgerReasons.LoginCollection, LedgerReasons.QuestReward,
                LedgerReasons.SeasonReward, LedgerReasons.Achievement, LedgerReasons.GemPackCoins, LedgerReasons.Line, LedgerReasons.LinePattern,
                LedgerReasons.LineMystery, LedgerReasons.Tower],
            [LedgerReasons.AttackLoss, LedgerReasons.MachineUpgrade, LedgerReasons.EmpireBuild, LedgerReasons.TowerSpend]),
        [Currencies.Gems] = (
            [LedgerReasons.Topple, LedgerReasons.DailyGift, LedgerReasons.LoginCollection, LedgerReasons.QuestReward, LedgerReasons.SeasonReward,
                LedgerReasons.Achievement, LedgerReasons.Purchase, LedgerReasons.Line, LedgerReasons.LinePattern, LedgerReasons.LineMystery],
            [LedgerReasons.GemPackSpend, LedgerReasons.TowerSpend]),
    };

    /// <summary>Whether <paramref name="reason"/> may credit (positive) or debit (negative) <paramref name="currency"/>.</summary>
    public static bool IsAllowed(string currency, string reason, long amount)
    {
        if (!Policy.TryGetValue(currency, out var rules))
        {
            // Reward types other than Coins and Gems (configured by later versions) are only ever granted by TOPPLE.
            return amount > 0 && reason == LedgerReasons.Topple;
        }

        return amount > 0 ? rules.Credit.Contains(reason) : amount < 0 && rules.Debit.Contains(reason);
    }

    /// <summary>
    /// Applies <paramref name="changes"/> to the wallet and records each as one transaction. A debit larger than the
    /// balance refuses the whole intent and changes nothing. A change the policy forbids is a defect and throws.
    /// </summary>
    public static GameResult<PlayerState> Apply(PlayerState state, IReadOnlyList<CurrencyChange> changes, string idempotencyKey, DateTimeOffset now, int recentLimit = DefaultRecentLimit)
    {
        var balances = state.Wallet.ToDictionary(b => b.RewardType, b => b.Amount, StringComparer.Ordinal);
        foreach (var change in changes)
        {
            CheckPolicy(change);
            long after = checked(balances.GetValueOrDefault(change.Currency) + change.Amount);
            if (after < 0)
            {
                return new GameError(GameErrorCode.NotEnoughCurrency, $"Not enough {change.Currency}.", new Dictionary<string, object?>
                {
                    ["currency"] = change.Currency,
                    ["balance"] = balances.GetValueOrDefault(change.Currency),
                    ["required"] = -change.Amount,
                });
            }

            balances[change.Currency] = after;
        }

        return GameResult<PlayerState>.Ok(Commit(state, changes, idempotencyKey, now, recentLimit, creditWallet: true));
    }

    /// <summary>
    /// Records the transactions of a wallet change that was already applied (TOPPLE credits its totals with the run), so
    /// TOPPLE goes through the same ledger as every other intent.
    /// </summary>
    public static PlayerState RecordApplied(PlayerState state, IReadOnlyList<CurrencyChange> changes, string idempotencyKey, DateTimeOffset now, int recentLimit = DefaultRecentLimit)
    {
        foreach (var change in changes)
        {
            CheckPolicy(change);
        }

        return Commit(state, changes, idempotencyKey, now, recentLimit, creditWallet: false);
    }

    /// <summary>The transactions of a TOPPLE: one credit per currency of the run's totals.</summary>
    public static IReadOnlyList<CurrencyChange> ForTopple(IReadOnlyList<RewardAmount> totals, string runId) =>
        totals.Where(t => t.Amount > 0)
            .OrderBy(t => t.RewardType, StringComparer.Ordinal)
            .Select(t => new CurrencyChange(t.RewardType, t.Amount, LedgerReasons.Topple, runId))
            .ToList();

    private static void CheckPolicy(CurrencyChange change)
    {
        if (change.Amount == 0 || !IsAllowed(change.Currency, change.Reason, change.Amount))
        {
            throw new InvalidOperationException($"The ledger policy forbids {change.Reason} {change.Amount} {change.Currency}.");
        }
    }

    private static PlayerState Commit(PlayerState state, IReadOnlyList<CurrencyChange> changes, string idempotencyKey, DateTimeOffset now, int recentLimit, bool creditWallet)
    {
        if (changes.Count == 0)
        {
            return state;
        }

        // Same shape as WalletMath: ordinal order, zero balances kept.
        var balances = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var balance in state.Wallet)
        {
            balances[balance.RewardType] = checked(balances.GetValueOrDefault(balance.RewardType) + balance.Amount);
        }

        var net = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var amount in state.Ledger.Net)
        {
            net[amount.RewardType] = amount.Amount;
        }

        var recent = new List<CurrencyTransaction>(state.Ledger.Recent);
        long seq = state.Ledger.Count;
        foreach (var change in changes)
        {
            if (creditWallet)
            {
                balances[change.Currency] = checked(balances.GetValueOrDefault(change.Currency) + change.Amount);
            }

            net[change.Currency] = checked(net.GetValueOrDefault(change.Currency) + change.Amount);
            recent.Add(new CurrencyTransaction(++seq, change.Currency, change.Amount, change.Reason, change.Source, idempotencyKey, now, balances.GetValueOrDefault(change.Currency)));
        }

        if (recent.Count > Math.Max(1, recentLimit))
        {
            recent.RemoveRange(0, recent.Count - Math.Max(1, recentLimit));
        }

        return state with
        {
            Wallet = balances.Select(b => new RewardAmount(b.Key, b.Value)).ToList(),
            Ledger = new CurrencyLedger
            {
                Count = seq,
                Net = net.Select(n => new RewardAmount(n.Key, n.Value)).ToList(),
                Recent = recent,
            },
        };
    }
}