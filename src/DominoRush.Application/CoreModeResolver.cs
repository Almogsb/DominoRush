using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>
/// Pins a player to one core (Domino Rush 2.0). A player with a non-empty v14 sequence stays on the sequence core until
/// it is consumed, so no old run changes core mid-flight; everyone else plays the configured core. The environment
/// variable <c>DOMINORUSH_CORE</c> overrides the choice for rollback and the pilot.
/// </summary>
public static class CoreModeResolver
{
    public const string EnvironmentVariable = "DOMINORUSH_CORE";

    public static string Resolve(PlayerState state, GameConfig active)
    {
        string? forced = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (CoreRules.All.Contains(forced ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            return string.Equals(forced, CoreRules.Sequence, StringComparison.OrdinalIgnoreCase) ? CoreRules.Sequence : CoreRules.Line;
        }

        if (active.Core is not { IsLine: true })
        {
            return CoreRules.Sequence;
        }

        // A sequence that still holds stones was started on the old core: let its owner finish it.
        return state.ActiveSequence.Stones.Count > 0 ? CoreRules.Sequence : CoreRules.Line;
    }

    public static bool IsLine(PlayerState state, GameConfig active) =>
        string.Equals(Resolve(state, active), CoreRules.Line, StringComparison.Ordinal);

    /// <summary>Bootstrap's core block: which core, what a STRIKE costs and how long AUTO waits.</summary>
    public static CoreView View(PlayerState state, GameConfig active) =>
        new(
            Resolve(state, active),
            active.Core?.KnockCostTurns ?? active.Turns.PlaceCost,
            active.Core?.AutoKnockMs ?? 900);
}

/// <param name="Mode">The core the player plays: <c>line</c> or <c>sequence</c>.</param>
public sealed record CoreView(string Mode, int StrikeCost, int AutoKnockMs);
