using System.Collections.Concurrent;

namespace DominoRush.Application;

/// <summary>What the client error beacon recorded: only the allow-listed kind and page label.</summary>
public sealed record ClientErrorReceipt(string Kind, string Route, bool Recorded);

/// <summary>
/// In-process diagnostic counters (R0-09): committed build runs split into toppled and stalled (stuck runs) per
/// level, plus bounded client error beacons. Exposed on <c>/metrics</c> only; no player, subject, message or stack
/// trace is ever stored, and every label is allow-listed so cardinality stays bounded.
/// </summary>
public sealed class BuildDiagnostics
{
    /// <summary>The only client error kinds the beacon accepts; anything else is a validation error.</summary>
    public static readonly IReadOnlyList<string> ClientErrorKinds = ["js-error", "unhandled-rejection", "fetch-error", "stuck-run"];

    /// <summary>The only page labels the beacon accepts.</summary>
    public static readonly IReadOnlyList<string> ClientErrorRoutes = ["preview", "game", "dev", "other"];

    private readonly ConcurrentDictionary<string, Counter> _runs = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Counter> _clientErrors = new(StringComparer.Ordinal);
    private long _toppled;
    private long _stalled;

    public long Toppled => Interlocked.Read(ref _toppled);

    public long Stalled => Interlocked.Read(ref _stalled);

    public void RecordRun(string levelId, bool allToppled)
    {
        if (allToppled)
        {
            Interlocked.Increment(ref _toppled);
        }
        else
        {
            Interlocked.Increment(ref _stalled);
        }

        string key = levelId + "|" + (allToppled ? "toppled" : "stalled");
        _runs.AddOrUpdate(
            key,
            _ => new Counter(1),
            (_, current) =>
            {
                Interlocked.Increment(ref current.Count);
                return current;
            });
    }

    public void RecordClientError(string kind, string route)
    {
        _clientErrors.AddOrUpdate(
            kind + "|" + route,
            _ => new Counter(1),
            (_, current) =>
            {
                Interlocked.Increment(ref current.Count);
                return current;
            });
    }

    /// <summary>Per-level run counters as (levelId, outcome, count), ordered for stable output.</summary>
    public IReadOnlyList<(string LevelId, string Outcome, long Count)> Runs() =>
        _runs
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry =>
            {
                string[] parts = entry.Key.Split('|');
                return (parts[0], parts[1], Interlocked.Read(ref entry.Value.Count));
            })
            .ToList();

    /// <summary>Client error counters as (kind, route, count), ordered for stable output.</summary>
    public IReadOnlyList<(string Kind, string Route, long Count)> ClientErrors() =>
        _clientErrors
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry =>
            {
                string[] parts = entry.Key.Split('|');
                return (parts[0], parts[1], Interlocked.Read(ref entry.Value.Count));
            })
            .ToList();

    private sealed class Counter(long count)
    {
        public long Count = count;
    }
}
