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
        int current = wallet.Current;

        // Capacity is the regeneration target, not a hard ceiling: a bonus can leave the wallet above it. Free
        // regeneration adds turns only while below capacity and never reduces a bonus balance.
        if (current < wallet.Capacity)
        {
            long room = wallet.Capacity - current;
            current = (int)Math.Min(wallet.Capacity, current + Math.Min(newTurns, room));
        }

        // Advance by whole intervals, never to `now`, so partial progress toward the next turn is kept (no drift).
        return wallet with
        {
            Current = current,
            LastRegenerationAt = wallet.LastRegenerationAt.AddTicks(newTurns * intervalTicks),
        };
    }

    /// <summary>Adds granted turns (a bonus, gift or purchase) even when the wallet is already full or above capacity.</summary>
    public static TurnWallet Add(TurnWallet wallet, int turns)
    {
        if (turns <= 0)
        {
            return wallet;
        }

        int current = (int)Math.Min(int.MaxValue, (long)wallet.Current + turns);
        return wallet with { Current = current };
    }

    /// <summary>Null when the wallet is full (below capacity is when free regeneration runs).</summary>
    public static DateTimeOffset? NextTurnAt(TurnWallet regenerated) =>
        regenerated.Current >= regenerated.Capacity
            ? null
            : regenerated.LastRegenerationAt.AddSeconds(regenerated.RegenerationIntervalSeconds);
}
