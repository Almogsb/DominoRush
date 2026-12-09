using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DominoRush.Domain;

namespace DominoRush.Application;

public static class RequestValidation
{
    public static bool IsValidIdempotencyKey(string? key) =>
        key is { Length: >= 8 and <= 128 } && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>Player, sequence and run ids. The charset excludes path separators and dots.</summary>
    public static bool IsValidEntityId(string? id) =>
        id is { Length: >= 1 and <= 80 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}

/// <summary>Stable hash of operation + payload. Same key with a different fingerprint is a conflict.</summary>
public static class RequestFingerprint
{
    public static string ForPlace(long expectedRevision) =>
        Hash(IdempotencyOperations.Place, expectedRevision.ToString(CultureInfo.InvariantCulture));

    public static string ForTopple(long expectedRevision, string sequenceId, string animationMode) =>
        Hash(IdempotencyOperations.Topple, expectedRevision.ToString(CultureInfo.InvariantCulture), sequenceId, animationMode);

    public static string ForCapacityUpgrade(long expectedRevision) =>
        Hash(IdempotencyOperations.CapacityUpgrade, expectedRevision.ToString(CultureInfo.InvariantCulture));

    /// <summary>The item order is part of the payload: slots are shown in the order the player chose.</summary>
    public static string ForLegacyLoadout(long expectedRevision, IReadOnlyList<string> items) =>
        Hash([IdempotencyOperations.LegacyLoadout, expectedRevision.ToString(CultureInfo.InvariantCulture), .. items]);

    /// <summary>A continuation spec intent: the operation, the revision and every payload value in order.</summary>
    public static string ForMeta(string operation, long expectedRevision, IReadOnlyList<string> payload) =>
        Hash([operation, expectedRevision.ToString(CultureInfo.InvariantCulture), .. payload]);

    private static string Hash(params string[] parts)
    {
        var builder = new StringBuilder();
        foreach (string part in parts)
        {
            builder.Append(part.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(part).Append('|');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }
}

public static class IdempotencyLog
{
    public static IdempotencyRecord? Find(PlayerDocument document, string key) =>
        document.Idempotency.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.Ordinal));

    /// <summary>Keeps the newest <paramref name="retention"/> records.</summary>
    public static IReadOnlyList<IdempotencyRecord> Append(IReadOnlyList<IdempotencyRecord> records, IdempotencyRecord record, int retention)
    {
        var list = new List<IdempotencyRecord>(records) { record };
        if (list.Count > retention)
        {
            list.RemoveRange(0, list.Count - retention);
        }

        return list;
    }
}

public static class GameErrors
{
    public static GameError Validation(string message) => new(GameErrorCode.ValidationFailed, message);

    public static GameError InvalidIdempotencyKey() =>
        Validation("The Idempotency-Key header must be 8-128 characters of A-Z, a-z, 0-9, '-' or '_'.");

    public static GameError PlayerNotFound() => new(GameErrorCode.NotFound, "Player not found.");

    public static GameError RunNotFound() => new(GameErrorCode.NotFound, "Topple run not found.");

    public static GameError IdempotencyConflict() =>
        new(GameErrorCode.IdempotencyKeyConflict, "This Idempotency-Key was already used with a different request.");

    public static GameError RevisionConflict(long currentRevision) =>
        new(GameErrorCode.RevisionConflict, "The game state has changed. Refresh and try again.", new Dictionary<string, object?> { ["currentRevision"] = currentRevision });

    public static GameError SequenceConflict(string activeSequenceId) =>
        new(GameErrorCode.SequenceConflict, "The requested sequence is not the active sequence.", new Dictionary<string, object?> { ["activeSequenceId"] = activeSequenceId });

    public static GameError SequenceEmpty() => new(GameErrorCode.SequenceEmpty, "An empty sequence cannot be toppled.");

    public static GameError ConfigVersionUnavailable(string? configVersion) =>
        new(GameErrorCode.ConfigVersionUnavailable, $"Configuration version '{configVersion}' required by the active sequence is not installed.");
}

internal static class InvariantGuard
{
    public static void Ensure(PlayerState state) => ThrowIfAny(StateInvariants.Check(state), "Player state");

    public static void Ensure(ToppleRun run) => ThrowIfAny(StateInvariants.Check(run), "Topple run");

    /// <summary>
    /// The outcome hash is recomputed from the saved contents before a run is served, so an altered
    /// ledger or timeline is refused instead of replayed.
    /// </summary>
    public static ToppleRun EnsureIntact(ToppleRun run)
    {
        if (!string.Equals(OutcomeHasher.Compute(run), run.OutcomeHash, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Topple run {run.RunId} failed its integrity check.");
        }

        Ensure(run);
        return run;
    }

    // An invariant failure is a defect: throwing aborts the unit of work before anything is persisted.
    private static void ThrowIfAny(IReadOnlyList<string> violations, string subject)
    {
        if (violations.Count > 0)
        {
            throw new InvalidOperationException($"{subject} invariant violated: {string.Join("; ", violations)}");
        }
    }
}
