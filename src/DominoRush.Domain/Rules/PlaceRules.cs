using System.Globalization;

namespace DominoRush.Domain;

public sealed record PlaceResult(PlayerState State, PlacedStone Stone);

/// <summary>Pure PLACE reducer (section 2.1): one turn, one stone, fixed properties at placement.</summary>
public static class PlaceRules
{
    public const string RandomPurpose = "place";
    private const int HiddenTokenBytes = 16;

    /// <summary>
    /// Built only from server-held identifiers, so a client cannot steer the draw. A PLACE retried after a
    /// crash before commit has the same context and therefore draws the same stone.
    /// </summary>
    public static string RandomContextId(string playerId, string sequenceId, int position) =>
        string.Create(CultureInfo.InvariantCulture, $"place|{playerId}|{sequenceId}|{position}");

    public static string StoneInstanceId(string sequenceId, int position) =>
        string.Create(CultureInfo.InvariantCulture, $"{sequenceId}.{position}");

    public static IReadOnlyList<StoneDefinition> EligibleStones(GameConfig config, int playerLevel) =>
        config.Stones
            .Where(s => s.Enabled && s.UnlockLevel <= playerLevel && KnownAbilities.IsImplemented(s.AbilityId))
            .OrderBy(s => s.Id, StringComparer.Ordinal)
            .ToList();

    /// <summary>The exact weights a PLACE draws with at a level, the loadout's DrawWeight bonuses included.</summary>
    public static IReadOnlyList<(StoneDefinition Stone, int Weight)> DrawWeights(GameConfig config, int playerLevel, IReadOnlyList<LegacySlot>? loadout = null) =>
        EligibleStones(config, playerLevel).Select(s => (s, LegacyItems.DrawWeight(s, loadout, config))).ToList();

    public static GameResult<PlaceResult> Place(
        PlayerState state,
        GameConfig config,
        DateTimeOffset now,
        string commandId,
        IRandomStreamFactory random)
    {
        var sequence = state.ActiveSequence;
        if (sequence.ConfigVersion is not null && !string.Equals(sequence.ConfigVersion, config.ConfigVersion, StringComparison.Ordinal))
        {
            throw new ArgumentException("PLACE must use the configuration version the sequence was started with.", nameof(config));
        }

        var wallet = TurnMath.Regenerate(state.TurnWallet, now);

        // Stone Discovery and Legacy Vault (Machine) apply to this draw and the loadout it locks.
        config = MetaTuning.For(state, config);
        if (wallet.Current < config.Turns.PlaceCost)
        {
            return new GameError(
                GameErrorCode.NoTurnsAvailable,
                "No turns are available.",
                new Dictionary<string, object?> { ["nextTurnAt"] = TurnMath.NextTurnAt(wallet) });
        }

        if (sequence.Stones.Count >= config.Sequence.MaxTechnicalLength)
        {
            return new GameError(
                GameErrorCode.SequenceFull,
                string.Create(CultureInfo.InvariantCulture, $"The sequence reached the technical maximum of {config.Sequence.MaxTechnicalLength} stones."));
        }

        var eligible = EligibleStones(config, state.Progression.Level);
        if (eligible.Count == 0)
        {
            return new GameError(GameErrorCode.NoEligibleStone, "No stone is unlocked for the current level.");
        }

        // The first PLACE locks the Legacy loadout (spec 6.2); every draw of the sequence uses its effects.
        var loadout = sequence.Stones.Count == 0 && config.Legacy is not null
            ? LegacyItems.Lock(state.LegacyLoadout, state.Inventory, config)
            : sequence.LockedLegacyLoadout;

        int position = sequence.Stones.Count;
        string contextId = RandomContextId(state.PlayerId, sequence.SequenceId, position);
        var stream = random.Create(RandomPurpose, contextId);
        var definition = WeightedDraw.Pick(eligible, s => LegacyItems.DrawWeight(s, loadout, config), stream);

        // Mystery and Legacy stones get a hidden token: their outcome is drawn from it at TOPPLE, never shown before.
        string? hiddenToken = null;
        if (definition.MysteryPoolId is not null || string.Equals(definition.AbilityId, KnownAbilities.LegacyDrop, StringComparison.Ordinal))
        {
            Span<byte> token = stackalloc byte[HiddenTokenBytes];
            stream.NextBytes(token);
            hiddenToken = Convert.ToHexStringLower(token);
        }

        var stone = new PlacedStone(
            StoneInstanceId(sequence.SequenceId, position),
            definition.Id,
            position,
            now,
            commandId,
            contextId,
            new StoneAttributes(
                definition.AbilityId,
                definition.Rarity,
                definition.VisualToken,
                definition.MysteryPoolId is not null,
                definition.BaseRewards.ToList(),
                definition.MysteryPoolId),
            hiddenToken);

        var newState = state with
        {
            Revision = state.Revision + 1,
            ConfigVersion = config.ConfigVersion,
            TurnWallet = wallet with { Current = wallet.Current - config.Turns.PlaceCost },
            ActiveSequence = sequence with
            {
                ConfigVersion = config.ConfigVersion,
                Stones = [.. sequence.Stones, stone],
                LockedLegacyLoadout = loadout,
            },
        };

        return GameResult<PlaceResult>.Ok(new PlaceResult(newState, stone));
    }
}
