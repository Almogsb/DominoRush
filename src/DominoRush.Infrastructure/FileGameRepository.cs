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

        return Task.FromResult<ToppleRun?>(PlayerDocumentCodec.ReadRun(File.ReadAllBytes(path), playerId, runId));
    }

    public Task<string?> GetLocalPlayerIdAsync(CancellationToken cancellationToken)
    {
        string path = Path.Combine(_root, LocalPlayerFile);
        if (!File.Exists(path))
        {
            return Task.FromResult<string?>(null);
        }

        var pointer = JsonSerializer.Deserialize<PlayerDocumentCodec.LocalPlayerPointer>(File.ReadAllBytes(path), PersistenceJson.Options);
        return Task.FromResult(pointer is not null && RequestValidation.IsValidEntityId(pointer.PlayerId) ? pointer.PlayerId : null);
    }

    public Task SetLocalPlayerIdAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureId(playerId);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new PlayerDocumentCodec.LocalPlayerPointer(playerId), PersistenceJson.Options);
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

    public Task<IReadOnlyList<string>> ListRunIdsAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureId(playerId);
        string runs = Path.Combine(_root, "players", playerId, "runs");
        IReadOnlyList<string> ids = !Directory.Exists(runs)
            ? []
            : Directory.GetFiles(runs, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(id => RequestValidation.IsValidEntityId(id))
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

    private static PlayerDocument ReadDocument(string path) => PlayerDocumentCodec.Read(File.ReadAllBytes(path));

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

