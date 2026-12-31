using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

public sealed record AuditRunRef(string RunId, string OutcomeHash);

public sealed record AuditSequenceRef(string Id, int Length);

/// <summary>
/// Economy view of one committed player state. <see cref="Balances"/> is a map of maps ("wallet" by reward
/// type, "turns" with current and capacity, since Phase 4 "charge", "progression", "legacy" and "frozen", and since the
/// v5 Legacy cards "legacyCopies"), so
/// later phases add balances without a new record format. A balance a record does not list counts as zero.
/// </summary>
public sealed record AuditSnapshot(
    long Revision,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, long>> Balances,
    AuditSequenceRef Sequence,
    AuditRunRef? LastRun);

/// <summary>The idempotent intent that produced a commit. Null for player creation and dev tools.</summary>
public sealed record AuditRequest(string Operation, string IdempotencyKey);

/// <summary>
/// One line of <c>players/{playerId}/audit.jsonl</c>, written after the state commit it describes. The line
/// ends with a <c>hash</c> member: the SHA-256 of the line's own bytes without that member, so each record
/// seals its content and, through <see cref="PrevHash"/>, every record before it.
/// </summary>
/// <param name="Before">Null only for <see cref="AuditKinds.Create"/>.</param>
public sealed record AuditRecord(
    int Format,
    long Seq,
    string PlayerId,
    DateTimeOffset At,
    string Kind,
    AuditRequest? Request,
    AuditSnapshot? Before,
    AuditSnapshot After,
    string PrevHash);

public static class AuditKinds
{
    public const string Create = "Create";
    public const string Place = "Place";
    public const string Topple = "Topple";

    /// <summary>A capacity upgrade bought with Charge (Phase 4).</summary>
    public const string Upgrade = "Upgrade";

    /// <summary>A Legacy loadout change (Phase 4); it changes no balance.</summary>
    public const string Loadout = "Loadout";
    public const string Other = "Other";

    /// <summary>
    /// Inferred from the two committed states, not from the caller, so every writer of the player file is
    /// classified the same way. Upgrades and loadout changes are recognised by the intent committed in the same
    /// document (its idempotency record). Other covers dev tools and later intents (their operation is in the request).
    /// </summary>
    public static string Infer(PlayerState? before, PlayerState after, string? operation = null)
    {
        if (before is null)
        {
            return Create;
        }

        var newest = after.ToppleHistory.Count > 0 ? after.ToppleHistory[^1] : null;
        var previous = before.ToppleHistory.Count > 0 ? before.ToppleHistory[^1] : null;
        if (newest is not null && !string.Equals(newest.RunId, previous?.RunId, StringComparison.Ordinal))
        {
            return Topple;
        }

        if (operation == IdempotencyOperations.CapacityUpgrade)
        {
            return Upgrade;
        }

        if (operation == IdempotencyOperations.LegacyLoadout)
        {
            return Loadout;
        }

        return string.Equals(after.ActiveSequence.SequenceId, before.ActiveSequence.SequenceId, StringComparison.Ordinal)
            && after.ActiveSequence.Stones.Count > before.ActiveSequence.Stones.Count
            ? Place
            : Other;
    }
}

public static class AuditBalances
{
    public const string Wallet = "wallet";
    public const string Turns = "turns";
    public const string TurnsCurrent = "current";
    public const string TurnsCapacity = "capacity";

    /// <summary>Topple Charge (Phase 4): balance, lifetime earned and spent on upgrades.</summary>
    public const string Charge = "charge";
    public const string ChargeBalance = "balance";
    public const string ChargeLifetime = "lifetime";
    public const string ChargeSpent = "spent";

    /// <summary>Progression counters (Phase 4); all start at 0, so records written before Phase 4 read as zero.</summary>
    public const string Progression = "progression";
    public const string CapacityUpgrades = "capacityUpgrades";
    public const string CapacityGained = "capacityGained";
    public const string MultiplierBonus = "multiplierBonusBasisPoints";
    public const string PerfectClaims = "perfectClaims";

    /// <summary>Legacy inventory: rank by item id (Phase 4).</summary>
    public const string Legacy = "legacy";

    /// <summary>
    /// Legacy card copies collected towards the next level, by item id (config v5 cards). Added after records already
    /// existed, so the verifier compares it only between snapshots that both carry it (see <see cref="LateGroups"/>).
    /// </summary>
    public const string LegacyCopies = "legacyCopies";

    /// <summary>Balance groups introduced after audit files already existed; an older record that lacks one is not compared on it.</summary>
    public static readonly IReadOnlyList<string> LateGroups = [LegacyCopies];

    /// <summary>The Freeze bank by reward type (Phase 4).</summary>
    public const string Frozen = "frozen";

    /// <summary>
    /// The currency ledger (continuation spec 5): the net of all transactions by currency, plus <see cref="LedgerCount"/>.
    /// Records that have it let the verifier check that each intent moved the wallet by exactly its transactions.
    /// </summary>
    public const string Ledger = "ledger";
    public const string LedgerCount = "#count";

    /// <summary>Attack charges and shields (continuation spec 2).</summary>
    public const string Battle = "battle";
    public const string BattleCharges = "charges";
    public const string BattleShields = "shields";

    /// <summary>The Stoke wallet (WP2.1); the group exists only once the player has played a v13 config.</summary>
    public const string Stoke = "stoke";
    public const string StokeSparks = "sparks";
    public const string StokeHeat = "heat";
    public const string StokeQualifying = "qualifyingTopples";
    public const string StokeBonus = "bonusStones";
    public const string StokeSeal = "missSeal";

    /// <summary>Privacy choices (WP5.2); the group exists only after the player records consent.</summary>
    public const string Privacy = "privacy";
    public const string PrivacyAnalytics = "analytics";
    public const string PrivacyPersonalization = "personalization";

    /// <summary>The single place that decides which balances are audited; add new economy balances here.</summary>
    public static AuditSnapshot Capture(PlayerState state)
    {
        var wallet = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var balance in state.Wallet)
        {
            wallet[balance.RewardType] = wallet.GetValueOrDefault(balance.RewardType) + balance.Amount;
        }

        var turns = new SortedDictionary<string, long>(StringComparer.Ordinal)
        {
            [TurnsCapacity] = state.TurnWallet.Capacity,
            [TurnsCurrent] = state.TurnWallet.Current,
        };

        var p = state.Progression;
        var charge = new SortedDictionary<string, long>(StringComparer.Ordinal)
        {
            [ChargeBalance] = p.Charge,
            [ChargeLifetime] = p.LifetimeCharge,
            [ChargeSpent] = p.ChargeSpent,
        };
        var progression = new SortedDictionary<string, long>(StringComparer.Ordinal)
        {
            [CapacityGained] = p.CapacityGained,
            [CapacityUpgrades] = p.CapacityUpgrades,
            [MultiplierBonus] = p.MultiplierBonusBasisPoints,
            [PerfectClaims] = p.PerfectClaims,
        };
        var legacy = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var copies = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var item in state.Inventory)
        {
            // The copies of the highest-ranked stack, the one the rank above describes.
            long rank = legacy.GetValueOrDefault(item.ItemId);
            if (!legacy.ContainsKey(item.ItemId) || item.Rank > rank || (item.Rank == rank && item.Copies > copies.GetValueOrDefault(item.ItemId)))
            {
                copies[item.ItemId] = item.Copies;
            }

            legacy[item.ItemId] = Math.Max(rank, item.Rank);
        }

        var frozen = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var amount in p.FrozenBank)
        {
            frozen[amount.RewardType] = frozen.GetValueOrDefault(amount.RewardType) + amount.Amount;
        }

        var ledger = new SortedDictionary<string, long>(StringComparer.Ordinal) { [LedgerCount] = state.Ledger.Count };
        foreach (var amount in state.Ledger.Net)
        {
            ledger[amount.RewardType] = ledger.GetValueOrDefault(amount.RewardType) + amount.Amount;
        }

        var battle = new SortedDictionary<string, long>(StringComparer.Ordinal)
        {
            [BattleCharges] = state.Battle.Charges.Count,
            [BattleShields] = state.Battle.Shields,
        };

        var balances = new SortedDictionary<string, IReadOnlyDictionary<string, long>>(StringComparer.Ordinal)
        {
            [Battle] = battle,
            [Charge] = charge,
            [Frozen] = frozen,
            [Ledger] = ledger,
            [Legacy] = legacy,
            [LegacyCopies] = copies,
            [Progression] = progression,
            [Turns] = turns,
            [Wallet] = wallet,
        };
        if (state.Stoke is { } stoke)
        {
            balances[Stoke] = new SortedDictionary<string, long>(StringComparer.Ordinal)
            {
                [StokeBonus] = stoke.BonusStones,
                [StokeHeat] = stoke.Heat,
                [StokeQualifying] = stoke.QualifyingTopples,
                [StokeSeal] = stoke.MissSeal ? 1 : 0,
                [StokeSparks] = stoke.Sparks,
            };
        }

        if (state.Consent is { } consent)
        {
            balances[Privacy] = new SortedDictionary<string, long>(StringComparer.Ordinal)
            {
                [PrivacyAnalytics] = consent.Analytics ? 1 : 0,
                [PrivacyPersonalization] = consent.Personalization ? 1 : 0,
            };
        }

        var newest = state.ToppleHistory.Count > 0 ? state.ToppleHistory[^1] : null;
        return new AuditSnapshot(
            state.Revision,
            balances,
            new AuditSequenceRef(state.ActiveSequence.SequenceId, state.ActiveSequence.Stones.Count),
            newest is null ? null : new AuditRunRef(newest.RunId, newest.OutcomeHash));
    }

    public static long Amount(AuditSnapshot? snapshot, string balance, string key) =>
        snapshot is not null && snapshot.Balances.TryGetValue(balance, out var values) && values.TryGetValue(key, out long amount) ? amount : 0;

    public static IEnumerable<string> Keys(AuditSnapshot? snapshot, string balance) =>
        snapshot is not null && snapshot.Balances.TryGetValue(balance, out var values) ? values.Keys : [];
}

/// <summary>
/// Append-only, hash-chained audit ledger of committed economy mutations (spec 11.3), one file per player.
/// Each append writes one whole line with write-through and a flush. A crash can leave a torn last line; the
/// next append starts on a new line and chains to the last complete record, and the verifier reports both
/// the torn line and the revision it missed. Appends happen after the commit, so an append that cannot be
/// written never fails the committed mutation: it becomes a reported revision gap.
/// </summary>
/// <remarks>
/// The fault hook reports <see cref="AtomicWritePhase.BeforeTempWrite"/> before an append,
/// <see cref="AtomicWritePhase.TempPartiallyWritten"/> after half a line is on disk and
/// <see cref="AtomicWritePhase.Replaced"/> after the whole line is flushed, so the spec runner can crash there.
/// </remarks>
public sealed class AuditLog
{
    public const string FileName = "audit.jsonl";
    public const int CurrentFormat = 1;
    public static readonly string GenesisHash = new('0', 64);
    private const int MaxAttempts = 10;

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,

        // A local file for people to read; the hash covers the exact bytes either way.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Regex Seal = new(",\"hash\":\"(?<hash>[0-9a-f]{64})\"}$", RegexOptions.CultureInvariant);

    private readonly IStorageLayout _layout;
    private readonly IClock _clock;
    private readonly Action<string, AtomicWritePhase>? _faultHook;
    private readonly Action<string> _diagnostics;
    private readonly ConcurrentDictionary<string, Head> _heads = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, object> _gates = new(StringComparer.Ordinal);

    public AuditLog(IStorageLayout layout, IClock clock, Action<string, AtomicWritePhase>? faultHook = null, Action<string>? diagnostics = null)
    {
        _layout = layout;
        _clock = clock;
        _faultHook = faultHook;
        _diagnostics = diagnostics ?? (_ => { });
    }

    public string PathFor(string playerId) => Path.Combine(Path.GetDirectoryName(_layout.StatePath(playerId))!, FileName);

    /// <summary>Appends the record of one committed save. Call it after the commit, under the player lock.</summary>
    public void Append(PlayerDocument? before, PlayerDocument after)
    {
        string playerId = after.State.PlayerId;
        string path = PathFor(playerId);
        lock (_gates.GetOrAdd(playerId, _ => new object()))
        {
            _faultHook?.Invoke(path, AtomicWritePhase.BeforeTempWrite);
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    AppendOnce(path, before, after);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt >= MaxAttempts)
                    {
                        _diagnostics($"Audit record for player {playerId} revision {after.State.Revision} could not be written ({ex.GetType().Name}); the audit verifier reports it as a revision gap.");
                        return;
                    }

                    Thread.Sleep(attempt * 15);
                }
            }
        }
    }

    /// <summary>The record line: its JSON followed by the SHA-256 of exactly that JSON.</summary>
    public static string SealRecord(AuditRecord record, out string hash)
    {
        string body = JsonSerializer.Serialize(record, Json);
        hash = HashOf(body);
        return string.Concat(body.AsSpan(0, body.Length - 1), ",\"hash\":\"", hash, "\"}");
    }

    /// <summary>Splits a line into its stated hash and the hash recomputed from its bytes; false if it has no seal.</summary>
    public static bool TryReadSeal(string line, out string statedHash, out string computedHash, out string body)
    {
        var match = Seal.Match(line);
        if (!match.Success)
        {
            statedHash = computedHash = body = string.Empty;
            return false;
        }

        statedHash = match.Groups["hash"].Value;
        body = string.Concat(line.AsSpan(0, match.Index), "}");
        computedHash = HashOf(body);
        return true;
    }

    public static AuditRecord? Parse(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<AuditRecord>(body, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string HashOf(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private void AppendOnce(string path, PlayerDocument? before, PlayerDocument after)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, bufferSize: 1, FileOptions.WriteThrough);
        var head = HeadOf(after.State.PlayerId, stream);
        var request = RequestOf(after);
        var record = new AuditRecord(
            CurrentFormat,
            head.Seq + 1,
            after.State.PlayerId,
            _clock.UtcNow,
            AuditKinds.Infer(before?.State, after.State, request?.Operation),
            request,
            before is null ? null : AuditBalances.Capture(before.State),
            AuditBalances.Capture(after.State),
            head.Hash);
        string line = SealRecord(record, out string hash);

        // A torn fragment left by a crash stays on its own line instead of corrupting this record.
        byte[] bytes = Encoding.UTF8.GetBytes((head.EndsWithNewline ? string.Empty : "\n") + line + "\n");
        stream.Seek(0, SeekOrigin.End);
        if (_faultHook is not null)
        {
            int half = bytes.Length / 2;
            stream.Write(bytes, 0, half);
            stream.Flush(flushToDisk: true);
            _faultHook(path, AtomicWritePhase.TempPartiallyWritten);
            stream.Write(bytes, half, bytes.Length - half);
        }
        else
        {
            stream.Write(bytes, 0, bytes.Length);
        }

        stream.Flush(flushToDisk: true);
        _heads[after.State.PlayerId] = new Head(record.Seq, hash, stream.Length, EndsWithNewline: true);
        _faultHook?.Invoke(path, AtomicWritePhase.Replaced);
    }

    private static AuditRequest? RequestOf(PlayerDocument after)
    {
        var newest = after.Idempotency.Count > 0 ? after.Idempotency[^1] : null;
        return newest is not null && newest.ResultRevision == after.State.Revision ? new AuditRequest(newest.Operation, newest.Key) : null;
    }

    /// <summary>The last complete record, from the cache while the file length is unchanged, otherwise from the file.</summary>
    private Head HeadOf(string playerId, FileStream stream)
    {
        long length = stream.Length;
        if (_heads.TryGetValue(playerId, out var cached) && cached.Length == length)
        {
            return cached;
        }

        byte[] content = new byte[length];
        stream.Seek(0, SeekOrigin.Begin);
        stream.ReadExactly(content);
        var head = ScanHead(content);
        _heads[playerId] = head;
        return head;
    }

    private static Head ScanHead(byte[] content)
    {
        bool endsWithNewline = content.Length == 0 || content[^1] == (byte)'\n';
        string[] lines = Encoding.UTF8.GetString(content).Split('\n');
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            if (TryReadSeal(lines[i], out string stated, out _, out string body) && Parse(body) is { Seq: > 0 } record)
            {
                return new Head(record.Seq, stated, content.Length, endsWithNewline);
            }
        }

        return new Head(0, GenesisHash, content.Length, endsWithNewline);
    }

    private sealed record Head(long Seq, string Hash, long Length, bool EndsWithNewline);
}

/// <summary>
/// Audits every commit: reads the state being replaced, commits through the inner repository, then appends
/// the audit record. Reads and run files pass straight through.
/// </summary>
public sealed class AuditingGameRepository(IGameRepository inner, AuditLog audit) : IGameRepository
{
    public Task<IAsyncDisposable> LockPlayerAsync(string playerId, CancellationToken cancellationToken) =>
        inner.LockPlayerAsync(playerId, cancellationToken);

    public Task<PlayerDocument?> LoadAsync(string playerId, CancellationToken cancellationToken) =>
        inner.LoadAsync(playerId, cancellationToken);

    public async Task SaveAsync(PlayerDocument document, long? expectedRevision, CancellationToken cancellationToken)
    {
        // Callers hold the player lock, so this is exactly the state the save replaces.
        var before = await inner.LoadAsync(document.State.PlayerId, cancellationToken);
        await inner.SaveAsync(document, expectedRevision, cancellationToken);
        audit.Append(before, document);
    }

    public Task SaveRunAsync(ToppleRun run, CancellationToken cancellationToken) => inner.SaveRunAsync(run, cancellationToken);

    public Task<ToppleRun?> LoadRunAsync(string playerId, string runId, CancellationToken cancellationToken) =>
        inner.LoadRunAsync(playerId, runId, cancellationToken);

    public Task<string?> GetLocalPlayerIdAsync(CancellationToken cancellationToken) => inner.GetLocalPlayerIdAsync(cancellationToken);

    public Task SetLocalPlayerIdAsync(string playerId, CancellationToken cancellationToken) => inner.SetLocalPlayerIdAsync(playerId, cancellationToken);

    public Task<IReadOnlyList<string>> ListPlayerIdsAsync(CancellationToken cancellationToken) => inner.ListPlayerIdsAsync(cancellationToken);

    public Task<IReadOnlyList<string>> ListRunIdsAsync(string playerId, CancellationToken cancellationToken) =>
        inner.ListRunIdsAsync(playerId, cancellationToken);
}
