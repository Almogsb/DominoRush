using System.Collections.Concurrent;
using System.Text;
using DominoRush.Application;
using DominoRush.Domain;
using Npgsql;
using NpgsqlTypes;

namespace DominoRush.Infrastructure;

/// <summary>
/// PostgreSQL player store for the shared pilot (ADR-0011). The relational layout follows
/// docs/db/postgresql-schema.sql for players, runs and the local pointer; the audit ledger still uses the
/// file ledger beside the virtual state path until it moves into the same transaction.
/// </summary>
public sealed class PostgresGameRepository : IGameRepository, IStorageLayout
{
    private const string LocalPlayerKey = "local-player";
    private readonly string _connectionString;
    private readonly string _dataDirectory;
    private readonly Action<string> _diagnostics;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    public PostgresGameRepository(string connectionString, string dataDirectory, Action<string>? diagnostics = null)
    {
        _connectionString = connectionString;
        _dataDirectory = Path.GetFullPath(dataDirectory);
        _diagnostics = diagnostics ?? (_ => { });
        Directory.CreateDirectory(_dataDirectory);
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS players (
                player_id TEXT PRIMARY KEY,
                revision BIGINT NOT NULL,
                document JSONB NOT NULL
            );
            CREATE TABLE IF NOT EXISTS runs (
                player_id TEXT NOT NULL,
                run_id TEXT NOT NULL,
                document JSONB NOT NULL,
                PRIMARY KEY (player_id, run_id)
            );
            CREATE TABLE IF NOT EXISTS meta (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    private string ConnectionString => _connectionString;

    public string DataDirectory => _dataDirectory;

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
        command.CommandText = "SELECT revision, document::text FROM players WHERE player_id = @id;";
        command.Parameters.AddWithValue("id", playerId);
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
        string json = Encoding.UTF8.GetString(PlayerDocumentCodec.Write(document));
        await using var connection = await OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            if (expectedRevision is null)
            {
                command.CommandText = "INSERT INTO players (player_id, revision, document) VALUES (@id, @revision, @document::jsonb) ON CONFLICT (player_id) DO NOTHING;";
                command.Parameters.AddWithValue("id", playerId);
                command.Parameters.AddWithValue("revision", document.State.Revision);
                command.Parameters.AddWithValue("document", NpgsqlDbType.Jsonb, json);
                int inserted = await command.ExecuteNonQueryAsync(cancellationToken);
                if (inserted == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw new PlayerConflictException(playerId, expectedRevision, await StoredRevisionAsync(playerId, cancellationToken));
                }
            }
            else
            {
                command.CommandText = "UPDATE players SET revision = @revision, document = @document::jsonb WHERE player_id = @id AND revision = @expected;";
                command.Parameters.AddWithValue("id", playerId);
                command.Parameters.AddWithValue("revision", document.State.Revision);
                command.Parameters.AddWithValue("document", NpgsqlDbType.Jsonb, json);
                command.Parameters.AddWithValue("expected", expectedRevision.Value);
                int changed = await command.ExecuteNonQueryAsync(cancellationToken);
                if (changed == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw new PlayerConflictException(playerId, expectedRevision, await StoredRevisionAsync(playerId, cancellationToken));
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (PlayerConflictException)
        {
            throw;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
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
        command.CommandText = "INSERT INTO runs (player_id, run_id, document) VALUES (@player, @run, @document::jsonb);";
        command.Parameters.AddWithValue("player", run.PlayerId);
        command.Parameters.AddWithValue("run", run.RunId);
        command.Parameters.AddWithValue("document", NpgsqlDbType.Jsonb, Encoding.UTF8.GetString(PlayerDocumentCodec.WriteRun(run)));
        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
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
        command.CommandText = "SELECT document::text FROM runs WHERE player_id = @player AND run_id = @run;";
        command.Parameters.AddWithValue("player", playerId);
        command.Parameters.AddWithValue("run", runId);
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
        command.CommandText = "SELECT value FROM meta WHERE key = @key;";
        command.Parameters.AddWithValue("key", LocalPlayerKey);
        string? id = (string?)await command.ExecuteScalarAsync(cancellationToken);
        return id is not null && RequestValidation.IsValidEntityId(id) ? id : null;
    }

    public async Task SetLocalPlayerIdAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureId(playerId);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO meta (key, value) VALUES (@key, @value) ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value;";
        command.Parameters.AddWithValue("key", LocalPlayerKey);
        command.Parameters.AddWithValue("value", playerId);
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
        command.Parameters.AddWithValue("player", playerId);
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
        command.CommandText = "SELECT revision FROM players WHERE player_id = @id;";
        command.Parameters.AddWithValue("id", playerId);
        object? value = await command.ExecuteScalarAsync(cancellationToken);
        return value is long revision ? revision : null;
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(ConnectionString);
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


