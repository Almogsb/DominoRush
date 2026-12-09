using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>Wallet history and Gem packs (continuation spec 5).</summary>
/// <param name="Recent">Newest currency transactions first.</param>
public sealed record EconomyView(IReadOnlyList<CurrencyTransactionView> Recent, IReadOnlyList<GemPackView> GemPacks);

public sealed record CurrencyTransactionView(long Seq, string Currency, long Amount, string Reason, string Source, DateTimeOffset At, long BalanceAfter);

/// <param name="Affordable">The player has the Gems and, for turns, room in the turn wallet.</param>
public sealed record GemPackView(string Id, string DisplayName, long Gems, long Coins, int Turns, bool Affordable);

/// <summary>The answer of a Gem pack: the new revision, wallet and turns, and what the pack gave.</summary>
public sealed record GemPackResponse(long Revision, string PackId, long GemsSpent, long CoinsGained, int TurnsGained, IReadOnlyList<RewardAmount> Wallet, TurnWalletView TurnWallet);

public static class EconomyViews
{
    public const int RecentShown = 20;

    public static EconomyView Build(PlayerState state, GameConfig active)
    {
        var recent = state.Ledger.Recent
            .Reverse()
            .Take(RecentShown)
            .Select(t => new CurrencyTransactionView(t.Seq, t.Currency, t.Amount, t.Reason, t.Source, t.At, t.BalanceAfter))
            .ToList();
        var packs = (active.Economy?.GemPacks ?? [])
            .Select(p => new GemPackView(p.Id, p.DisplayName, p.Gems, p.Coins, p.Turns, CanBuy(state, p)))
            .ToList();
        return new EconomyView(recent, packs);
    }

    private static bool CanBuy(PlayerState state, GemPack pack) =>
        state.Balance(Currencies.Gems) >= pack.Gems && (pack.Turns == 0 || state.TurnWallet.Current < state.TurnWallet.Capacity);
}

/// <summary>Gem packs: the only way Gems become Coins, and Gems for turns (never above the turn capacity).</summary>
public sealed class EconomyFeature(GameContext context)
{
    public const string GemPackOperation = "gem-pack";

    public Task<GameResult<GemPackResponse>> BuyGemPackAsync(string playerId, string idempotencyKey, long expectedRevision, string packId, CancellationToken cancellationToken) =>
        MetaMutation.ExecuteAsync(
            context,
            playerId,
            idempotencyKey,
            expectedRevision,
            GemPackOperation,
            MetaFingerprint.Of(GemPackOperation, expectedRevision, packId),
            input => Buy(input, packId),
            cancellationToken);

    public static GameResult<MetaChange<GemPackResponse>> Buy(MetaInput input, string packId)
    {
        if (input.Active.Economy?.GemPacks.FirstOrDefault(p => string.Equals(p.Id, packId, StringComparison.Ordinal)) is not { } pack)
        {
            return GameErrors.Validation("Unknown Gem pack.");
        }

        var state = input.State;
        var wallet = TurnMath.Regenerate(state.TurnWallet, input.Now);
        int turns = Math.Min(pack.Turns, Math.Max(0, wallet.Capacity - wallet.Current));
        if (pack.Turns > 0 && turns == 0 && pack.Coins == 0)
        {
            return new GameError(GameErrorCode.LimitReached, "The turn wallet is full.");
        }

        var changes = new List<CurrencyChange> { new(Currencies.Gems, -pack.Gems, LedgerReasons.GemPackSpend, pack.Id) };
        if (pack.Coins > 0)
        {
            changes.Add(new CurrencyChange(Currencies.Coins, pack.Coins, LedgerReasons.GemPackCoins, pack.Id));
        }

        var paid = Economy.Apply(state, changes, input.IdempotencyKey, input.Now, input.Active.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
        if (!paid.IsSuccess)
        {
            return paid.Error;
        }

        // Regeneration is settled before the turns are added, like a capacity upgrade; the new turns never exceed capacity.
        var next = paid.Value with { TurnWallet = wallet with { Current = wallet.Current + turns } };
        var response = new GemPackResponse(input.NextRevision, pack.Id, pack.Gems, pack.Coins, turns, next.Wallet, ViewMapper.ToView(next.TurnWallet));
        return GameResult<MetaChange<GemPackResponse>>.Ok(new MetaChange<GemPackResponse>(next, response));
    }
}
