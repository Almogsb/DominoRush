namespace DominoRush.Domain;

/// <summary>Pure turn-regeneration math (section 2.3). Integer ticks only, so boundaries are exact.</summary>
public static class TurnMath
{
    public static TurnWallet Regenerate(TurnWallet wallet, DateTimeOffset now)
    {
        long intervalTicks = checked(wallet.RegenerationIntervalSeconds * TimeSpan.TicksPerSecond);
        if (intervalTicks <= 0)
        {
            throw new ArgumentException("Regeneration interval must be positive.", nameof(wallet));
        }

        long elapsedTicks = now.UtcTicks - wallet.LastRegenerationAt.UtcTicks;

        // A clock that moved backwards gives a negative elapsed time: no credit and no state change.
        if (elapsedTicks < intervalTicks)
        {
            return wallet;
        }

        long newTurns = elapsedTicks / intervalTicks;
        int current = (int)Math.Min(wallet.Capacity, wallet.Current + newTurns);

        // Advance by whole intervals, never to `now`, so partial progress toward the next turn is kept (no drift).
        return wallet with
        {
            Current = current,
            LastRegenerationAt = wallet.LastRegenerationAt.AddTicks(newTurns * intervalTicks),
        };
    }

    /// <summary>Null when the wallet is full.</summary>
    public static DateTimeOffset? NextTurnAt(TurnWallet regenerated) =>
        regenerated.Current >= regenerated.Capacity
            ? null
            : regenerated.LastRegenerationAt.AddSeconds(regenerated.RegenerationIntervalSeconds);
}
