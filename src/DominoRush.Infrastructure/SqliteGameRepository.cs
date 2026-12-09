using System.Collections.Concurrent;
using System.Text;
using DominoRush.Application;
using DominoRush.Domain;
using Microsoft.Data.Sqlite;

namespace DominoRush.Infrastructure;

/// <summary>
/// SQLite player store. Every commit is a compare-and-swap on the stored revision inside one transaction,
/// so two servers sharing the database can never both commit on the same revision. Runs are insert-only;
/// the local prototype pointer lives in a small meta table. The audit ledger stays the file ledger beside
/// the virtual state path (Phase 2 keeps the audit format unchanged).
/// </summary>
public sealed class SqliteGameRepository : IGameRepository, IStorageLayout
{
    private const string LocalPlayerKey = "local-player";
    private readonly string _databasePath;
    private readonly string _dataDirectory;
    private readonly Action<string> _diagnostics;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    public SqliteGameRepository(string databasePath, Action<string>? diagnostics = null)
    {
        _databasePath = Path.GetFullPath(databasePath);
        _dataDirectory = Path.GetDirectoryName(_databasePath)!;
        _diagnostics = diagnostics ?? (_ => { });
        Directory.CreateDirectory(_dataDirectory);
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=FULL;
            CREATE TABLE IF NOT EXISTS players (
                player_id TEXT PRIMARY KEY,
                revision INTEGER NOT NULL,
                document TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS runs (
                player_id TEXT NOT NULL,
                run_id TEXT NOT NULL,
                document TEXT NOT NULL,
                PRIMARY KEY (player_id, run_id)
            );
            CREATE TABLE IF NOT EXISTS meta (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    private string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = _databasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Cache = SqliteCacheMode.Shared,
        Pooling = true,
        DefaultTimeout = 30,
    }.ToString();

    public string DataDirectory => _dataDirectory;

    // The audit ledger still uses the file layout; a database player has a virtual state path for it.
    public string StatePath(string playerId)
    {
        EnsureId(playerId);
        return Path.Combine(_dataDirectory, "players", playerId, "state.json");
    }

    public async Task<IAsyncDisposable> LockPlayerAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureId(playerId);
        var gate = _locks.GetOrAdd(playerId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Releaser(gate);
    }

    public async Task<PlayerDocument?> LoadAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureId(playerId);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT revision, document FROM players WHERE player_id = $id;";
        command.Parameters.AddWithValue("$id", playerId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        long revision = reader.GetInt64(0);
        string json = reader.GetString(1);
        var document = PlayerDocumentCodec.Read(Encoding.UTF8.GetBytes(json), playerId);
        if (document.State.Revision != revision)
        {
            throw new InvalidDataException($"Player {playerId} document revision {document.State.Revision} does not match its stored revision {revision}.");
        }

        return document;
    }

    public async Task SaveAsync(PlayerDocument document, long? expectedRevision, CancellationToken cancellationToken)
    {
        string playerId = document.State.PlayerId;
        EnsureId(playerId);
        byte[] bytes = PlayerDocumentCodec.Write(document);
        string json = Encoding.UTF8.GetString(bytes);
        await using var connection = await OpenAsync(cancellationToken);
        using var transaction = connection.BeginTransaction();
        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            if (expectedRevision is null)
            {
                command.CommandText = "INSERT INTO players (player_id, revision, document) VALUES ($id, $revision, $document);";
                command.Parameters.AddWithValue("$id", playerId);
                command.Parameters.AddWithValue("$revision", document.State.Revision);
                command.Parameters.AddWithValue("$document", json);
                try
                {
                    await command.ExecuteNonQueryAsync(cancellationToken);
                }
                catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
                {
                    transaction.Rollback();
                    throw new PlayerConflictException(playerId, expectedRevision, await StoredRevisionAsync(playerId, cancellationToken));
                }
            }
            else
            {
                command.CommandText = "UPDATE players SET revision = $revision, document = $document WHERE player_id = $id AND revision = $expected;";
                command.Parameters.AddWithValue("$id", playerId);
                command.Parameters.AddWithValue("$revision", document.State.Revision);
                command.Parameters.AddWithValue("$document", json);
                command.Parameters.AddWithValue("$expected", expectedRevision.Value);
                int changed = await command.ExecuteNonQueryAsync(cancellationToken);
                if (changed == 0)
                {
                    transaction.Rollback();
                    throw new PlayerConflictException(playerId, expectedRevision, await StoredRevisionAsync(playerId, cancellationToken));
                }
            }

            transaction.Commit();
        }
        catch (PlayerConflictException)
        {
            throw;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    public async Task SaveRunAsync(ToppleRun run, CancellationToken cancellationToken)
    {
        EnsureId(run.PlayerId);
        if (!RequestValidation.IsValidEntityId(run.RunId))
        {
            throw new ArgumentException("Invalid run id.", nameof(run));
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO runs (player_id, run_id, document) VALUES ($player, $run, $document);";
        command.Parameters.AddWithValue("$player", run.PlayerId);
        command.Parameters.AddWithValue("$run", run.RunId);
        command.Parameters.AddWithValue("$document", Encoding.UTF8.GetString(PlayerDocumentCodec.WriteRun(run)));
        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            throw new IOException($"Topple run {run.RunId} already exists; runs are immutable.");
        }
    }

    public async Task<ToppleRun?> LoadRunAsync(string playerId, string runId, CancellationToken cancellationToken)
    {
        EnsureId(playerId);
        if (!RequestValidation.IsValidEntityId(runId))
        {
            return null;
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM runs WHERE player_id = $player AND run_id = $run;";
        command.Parameters.AddWithValue("$player", playerId);
        command.Parameters.AddWithValue("$run", runId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return PlayerDocumentCodec.ReadRun(Encoding.UTF8.GetBytes(reader.GetString(0)), playerId, runId);
    }

    public async Task<string?> GetLocalPlayerIdAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM meta WHERE key = $key;";
        command.Parameters.AddWithValue("$key", LocalPlayerKey);
        string? id = (string?)await command.ExecuteScalarAsync(cancellationToken);
        return id is not null && RequestValidation.IsValidEntityId(id) ? id : null;
    }

    public async Task SetLocalPlayerIdAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureId(playerId);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO meta (key, value) VALUES ($key, $value) ON CONFLICT(key) DO UPDATE SET value = excluded.value;";
        command.Parameters.AddWithValue("$key", LocalPlayerKey);
        command.Parameters.AddWithValue("$value", playerId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListPlayerIdsAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT player_id FROM players ORDER BY player_id;";
        var ids = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }

    public async Task<IReadOnlyList<string>> ListRunIdsAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureId(playerId);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT run_id FROM runs WHERE player_id = @player ORDER BY run_id;";
        command.Parameters.AddWithValue("@player", playerId);
        var ids = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }

    private async Task<long?> StoredRevisionAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT revision FROM players WHERE player_id = $id;";
        command.Parameters.AddWithValue("$id", playerId);
        object? value = await command.ExecuteScalarAsync(cancellationToken);
        return value is long revision ? revision : null;
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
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


