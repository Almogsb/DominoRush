using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

internal static class PersistenceJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>
/// Local prototype persistence (section 8.4). Layout under the data directory:
/// <c>local-player.json</c>, <c>players/{playerId}/state.json</c> (+ <c>.bak</c>) and
/// <c>players/{playerId}/runs/{runId}.json</c> (immutable).
/// </summary>
public sealed class FileGameRepository : IGameRepository, IStorageLayout
{
    private const string LocalPlayerFile = "local-player.json";
    private readonly string _root;
    private readonly AtomicFileWriter _writer;
    private readonly Action<string> _diagnostics;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    public FileGameRepository(string dataDirectory, AtomicFileWriter writer, Action<string>? diagnostics = null)
    {
        _root = Path.GetFullPath(dataDirectory);
        _writer = writer;
        _diagnostics = diagnostics ?? (_ => { });
        Directory.CreateDirectory(_root);
    }

    public string DataDirectory => _root;

    public async Task<IAsyncDisposable> LockPlayerAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureId(playerId);
        var gate = _locks.GetOrAdd(playerId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Releaser(gate);
    }

    public Task<PlayerDocument?> LoadAsync(string playerId, CancellationToken cancellationToken)
    {
        string path = StatePath(playerId);
        string backup = path + AtomicFileWriter.BackupSuffix;
        RemoveIncompleteTemp(path);

        if (!File.Exists(path) && !File.Exists(backup))
        {
            return Task.FromResult<PlayerDocument?>(null);
        }

        PlayerDocument document;
        try
        {
            document = ReadDocument(path);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FileNotFoundException)
        {
            // The rename is atomic, so a damaged main file means external damage: fall back to the single backup.
            _diagnostics($"State for player {playerId} is unreadable ({ex.GetType().Name}); restoring the last backup.");
            try
            {
                document = ReadDocument(backup);
            }
            catch (Exception backupError) when (backupError is JsonException or InvalidDataException or FileNotFoundException)
            {
                throw new InvalidDataException($"State for player {playerId} and its backup are unreadable.", backupError);
            }

            if (File.Exists(path))
            {
                File.Copy(path, path + ".corrupt", overwrite: true);
            }

            _writer.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(document, PersistenceJson.Options), keepBackup: false);
        }

        if (!string.Equals(document.State.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"State file for player {playerId} belongs to another player.");
        }

        return Task.FromResult<PlayerDocument?>(document);
    }

    public Task SaveAsync(PlayerDocument document, long? expectedRevision, CancellationToken cancellationToken)
    {
        string playerId = document.State.PlayerId;
        string path = StatePath(playerId);

        // One server owns the data directory (.server.lock) and callers hold the player lock, so this check only fails
        // for a caller that saves without having loaded; it keeps the contract a shared database adapter must honour.
        long? stored = StoredRevision(path);
        if (stored != expectedRevision)
        {
            throw new PlayerConflictException(playerId, expectedRevision, stored);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _writer.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(document, PersistenceJson.Options), keepBackup: true);
        return Task.CompletedTask;
    }

    public Task SaveRunAsync(ToppleRun run, CancellationToken cancellationToken)
    {
        string path = RunPath(run.PlayerId, run.RunId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path))
        {
            throw new IOException($"Topple run {run.RunId} already exists; runs are immutable.");
        }

        _writer.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(run, PersistenceJson.Options), keepBackup: false);
        return Task.CompletedTask;
    }

    public Task<ToppleRun?> LoadRunAsync(string playerId, string runId, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidEntityId(runId))
        {
            return Task.FromResult<ToppleRun?>(null);
        }

        string path = RunPath(playerId, runId);
        if (!File.Exists(path))
        {
            return Task.FromResult<ToppleRun?>(null);
        }

        var run = JsonSerializer.Deserialize<ToppleRun>(File.ReadAllBytes(path), PersistenceJson.Options)
            ?? throw new InvalidDataException($"Topple run {runId} is empty.");
        if (!string.Equals(run.RunId, runId, StringComparison.Ordinal) || !string.Equals(run.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Topple run file {runId} does not match its location.");
        }

        return Task.FromResult<ToppleRun?>(run);
    }

    public Task<string?> GetLocalPlayerIdAsync(CancellationToken cancellationToken)
    {
        string path = Path.Combine(_root, LocalPlayerFile);
        if (!File.Exists(path))
        {
            return Task.FromResult<string?>(null);
        }

        var pointer = JsonSerializer.Deserialize<LocalPlayerPointer>(File.ReadAllBytes(path), PersistenceJson.Options);
        return Task.FromResult(pointer is not null && RequestValidation.IsValidEntityId(pointer.PlayerId) ? pointer.PlayerId : null);
    }

    public Task SetLocalPlayerIdAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureId(playerId);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new LocalPlayerPointer(playerId), PersistenceJson.Options);
        _writer.WriteAllBytes(Path.Combine(_root, LocalPlayerFile), bytes, keepBackup: false);
        return Task.CompletedTask;
    }

    public string StatePath(string playerId) => Path.Combine(PlayerDirectory(playerId), "state.json");

    /// <summary>Players with a stored state (main file or backup), in ordinal order; folders with other names are ignored.</summary>
    public Task<IReadOnlyList<string>> ListPlayerIdsAsync(CancellationToken cancellationToken)
    {
        string players = Path.Combine(_root, "players");
        IReadOnlyList<string> ids = !Directory.Exists(players)
            ? []
            : Directory.GetDirectories(players)
                .Select(Path.GetFileName)
                .Where(id => RequestValidation.IsValidEntityId(id) && (File.Exists(Path.Combine(players, id!, "state.json")) || File.Exists(Path.Combine(players, id!, "state.json" + AtomicFileWriter.BackupSuffix))))
                .Select(id => id!)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToList();
        return Task.FromResult(ids);
    }

    public string RunPath(string playerId, string runId)
    {
        EnsureId(runId);
        return Contained(Path.Combine(PlayerDirectory(playerId), "runs", runId + ".json"));
    }

    private string PlayerDirectory(string playerId)
    {
        EnsureId(playerId);
        return Contained(Path.Combine(_root, "players", playerId));
    }

    // Defense in depth on top of the id charset: every path must stay inside the data directory.
    private string Contained(string path)
    {
        string full = Path.GetFullPath(path);
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Path escapes the data directory.", nameof(path));
        }

        return full;
    }

    private void RemoveIncompleteTemp(string path)
    {
        string temp = path + AtomicFileWriter.TempSuffix;
        if (!File.Exists(temp))
        {
            return;
        }

        // The target was never replaced by this file, so it is safe to discard; it is ignored either way.
        try
        {
            File.Delete(temp);
            _diagnostics($"Removed incomplete temporary file {Path.GetFileName(temp)}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _diagnostics($"Ignored incomplete temporary file {Path.GetFileName(temp)}; it could not be removed yet.");
        }
    }

    private static PlayerDocument ReadDocument(string path)
    {
        var node = JsonNode.Parse(File.ReadAllBytes(path)) as JsonObject
            ?? throw new InvalidDataException("A player document must be a JSON object.");
        int schemaVersion;
        try
        {
            schemaVersion = node["schemaVersion"]?.GetValue<int>() ?? throw new InvalidDataException("schemaVersion is missing.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("schemaVersion is not an integer.", ex);
        }

        // Explicit migrations: refuse future versions instead of guessing, never overwrite them.
        if (schemaVersion > PlayerDocument.CurrentSchemaVersion)
        {
            throw new UnsupportedSchemaVersionException(schemaVersion);
        }

        if (schemaVersion == 1)
        {
            // 1 -> 2 only adds the optional config fingerprint of the active sequence. A schema 1 sequence has
            // none and keeps resolving with the installed config of its version until its next PLACE stamps it.
            node["schemaVersion"] = 2;
            schemaVersion = 2;
        }

        if (schemaVersion == 2)
        {
            // 2 -> 3 adds progression (Phase 4). Every new member has a neutral default: no Charge, no items, no target
            // yet (the next mutation stores one), an empty Freeze bank, a sequence without a locked loadout.
            node["schemaVersion"] = 3;
            schemaVersion = 3;
        }

        if (schemaVersion == 3)
        {
            // 3 -> 4 adds the continuation spec (ledger, battle, daily gift, Machine, Empire, season, relics,
            // notifications). Every new member has a neutral default: an empty ledger, no charges or shields, nothing
            // claimed, built or queued yet.
            node["schemaVersion"] = 4;
            schemaVersion = 4;
        }

        if (schemaVersion < PlayerDocument.CurrentSchemaVersion)
        {
            throw new InvalidDataException($"No migration is defined for player schema version {schemaVersion}.");
        }

        var document = node.Deserialize<PlayerDocument>(PersistenceJson.Options)
            ?? throw new InvalidDataException("A player document is empty.");

        // Valid JSON that breaks a section 9.2 invariant is corruption too, so it takes the backup path.
        var violations = StateInvariants.Check(document.State);
        if (violations.Count > 0)
        {
            throw new InvalidDataException("Player state violates invariants: " + string.Join("; ", violations));
        }

        return document;
    }

    /// <summary>
    /// The committed revision on disk: the main file, or its backup when only that is readable (as <see cref="LoadAsync"/>
    /// recovers it); null when the player has no document.
    /// </summary>
    private static long? StoredRevision(string path)
    {
        foreach (string candidate in new[] { path, path + AtomicFileWriter.BackupSuffix })
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            try
            {
                if (TryReadRevision(File.ReadAllBytes(candidate), out long revision))
                {
                    return revision;
                }
            }
            catch (JsonException)
            {
                // Unreadable: try the backup, exactly like a load would.
            }
        }

        return null;
    }

    /// <summary>Forward-only scan for <c>state.revision</c>; it stops there instead of parsing the whole document.</summary>
    private static bool TryReadRevision(byte[] json, out long revision)
    {
        revision = 0;
        var reader = new Utf8JsonReader(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return false;
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            bool isState = reader.ValueTextEquals("state"u8);
            if (!reader.Read())
            {
                return false;
            }

            if (!isState)
            {
                reader.Skip();
                continue;
            }

            if (reader.TokenType != JsonTokenType.StartObject)
            {
                return false;
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                bool isRevision = reader.ValueTextEquals("revision"u8);
                if (!reader.Read())
                {
                    return false;
                }

                if (isRevision)
                {
                    return reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out revision);
                }

                reader.Skip();
            }

            return false;
        }

        return false;
    }

    private static void EnsureId(string id)
    {
        if (!RequestValidation.IsValidEntityId(id))
        {
            throw new ArgumentException("Invalid entity id.", nameof(id));
        }
    }

    private sealed record LocalPlayerPointer(string PlayerId);

    private sealed class Releaser(SemaphoreSlim gate) : IAsyncDisposable
    {
        private int _released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                gate.Release();
            }

            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Not an <see cref="InvalidDataException"/>: a future schema must never trigger backup fallback.</summary>
public sealed class UnsupportedSchemaVersionException(int schemaVersion)
    : IOException($"Player schema version {schemaVersion} is newer than this build supports ({PlayerDocument.CurrentSchemaVersion}); refusing to load or overwrite it.")
{
    public int SchemaVersion { get; } = schemaVersion;
}
