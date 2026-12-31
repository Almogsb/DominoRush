using System.Diagnostics.CodeAnalysis;

namespace DominoRush.Domain;

public enum GameErrorCode
{
    ValidationFailed,
    UnsupportedMediaType,
    NotFound,
    RevisionConflict,
    IdempotencyKeyConflict,
    SequenceConflict,
    NoTurnsAvailable,
    SequenceEmpty,
    SequenceFull,
    NoEligibleStone,
    ConfigVersionUnavailable,

    /// <summary>A capacity upgrade costs more Charge than the player has.</summary>
    NotEnoughCharge,

    /// <summary>Turn capacity is already at the configured maximum.</summary>
    CapacityAtMaximum,

    /// <summary>The Legacy loadout can only change while the active sequence is empty.</summary>
    SequenceNotEmpty,

    /// <summary>The active config does not define the requested progression feature.</summary>
    FeatureUnavailable,

    /// <summary>The wallet holds fewer Coins or Gems than the intent costs.</summary>
    NotEnoughCurrency,

    /// <summary>A once-per-period reward (daily gift, quest, track reward) was already claimed.</summary>
    AlreadyClaimed,

    /// <summary>The reward or action is not available yet (a quest not completed, a gift not due).</summary>
    NotReady,

    /// <summary>A level, count or cap is already at its configured maximum.</summary>
    LimitReached,

    /// <summary>An attack needs a stored attack charge.</summary>
    NoAttackCharge,

    /// <summary>No eligible attack target is available now.</summary>
    NoEligibleTarget,

    /// <summary>Line mode attacks real players only; no real rival is available and the attack stays armed.</summary>
    NoRivals,

    /// <summary>A product-analytics batch needs the player's analytics consent first.</summary>
    ConsentRequired,

    /// <summary>The attack session is already resolved or expired.</summary>
    SessionClosed,

    /// <summary>A timing input that no human tap could produce (too fast, after the timeout, or later than the server saw).</summary>
    InvalidTiming,
}

/// <summary>Expected, client-safe failure. Never carries exception or stack-trace data.</summary>
public sealed record GameError(GameErrorCode Code, string Message, IReadOnlyDictionary<string, object?>? Details = null);

public sealed class GameResult<T>
{
    private GameResult(T? value, GameError? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public GameError? Error { get; }

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static GameResult<T> Ok(T value) => new(value, null);

    public static GameResult<T> Fail(GameError error) => new(default, error);

    public static implicit operator GameResult<T>(GameError error) => Fail(error);
}
