namespace DominoRush.Domain;

/// <summary>
/// Bounded gameplay bonuses from the Domino Machine and the Empire (continuation spec 8), computed by
/// <see cref="MetaEffects.Compute"/> from permanent progress. Every value is small and capped by the config validator.
/// </summary>
public sealed record MetaBonuses
{
    public static readonly MetaBonuses None = new();

    /// <summary>Reward Engine: extra share of a TOPPLE's own Coins, in basis points.</summary>
    public int RewardBonusBasisPoints { get; init; }

    /// <summary>Chain Mastery: extra stones each Chain replays (never above the Chain cap).</summary>
    public int ExtraChainReplays { get; init; }

    /// <summary>Stone Discovery: stones unlock this many levels earlier.</summary>
    public int DiscoveryLevels { get; init; }

    /// <summary>Legacy Vault: extra active Legacy slots.</summary>
    public int ExtraLegacySlots { get; init; }

    /// <summary>Shield Capacity: extra shields a player can hold (never above the shield cap).</summary>
    public int ExtraShieldCapacity { get; init; }

    /// <summary>Empire unlocks: extra percent for a reaction ability (for example the Lightning Tower for LightningStrike).</summary>
    public IReadOnlyList<AbilityBonus> ReactionBonuses { get; init; } = [];
}

public sealed record AbilityBonus(string AbilityId, int Percent);

/// <summary>
/// Time-based updates that every meta intent applies to the loaded state before its own change, in a fixed order:
/// season rollover first, then notifications. Ticks never change an audited balance (wallet, turns, Charge,
/// progression, Legacy, Freeze bank); rewards are only ever paid by explicit, ledgered intents.
/// </summary>
public static class MetaTick
{
    public static PlayerState Apply(PlayerState state, GameConfig active, SeasonDefinition? season, DateTimeOffset now)
    {
        state = SeasonEngine.Tick(state, active, season, now);
        return NotificationQueue.Tick(state, active, now);
    }
}

/// <summary>
/// What other features learn from a committed action (quests, notifications). Hooks never change an audited balance:
/// they record progress and queue messages, and the player claims rewards with explicit intents.
/// </summary>
public static class MetaEvents
{
    public static PlayerState AfterTopple(PlayerState state, ToppleRun run, GameConfig active, SeasonDefinition? season, DateTimeOffset now) =>
        SideGames.AfterTopple(SeasonEngine.AfterTopple(state, run, active, season, now), run, active, now);

    /// <param name="role">The player's side of the attack (<see cref="AttackRoles"/>).</param>
    public static PlayerState AfterAttack(PlayerState state, AttackResult result, string role, GameConfig active, SeasonDefinition? season, DateTimeOffset now) =>
        SeasonEngine.AfterAttack(state, result, role, active, season, now);

    public static PlayerState AfterDailyClaim(PlayerState state, GameConfig active, SeasonDefinition? season, DateTimeOffset now) =>
        SeasonEngine.AfterDailyClaim(state, active, season, now);
}
