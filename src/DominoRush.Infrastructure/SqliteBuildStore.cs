using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using Microsoft.Data.Sqlite;

namespace DominoRush.Infrastructure;

/// <summary>
/// SQLite build state (ADR-0043) in the same database file as the player store: mutable sessions and progress,
/// insert-only runs, and one transaction for the topple commit. Two servers sharing the database therefore see
/// the same build and never commit the same run twice.
/// </summary>
public sealed class SqliteBuildStore : IBuildStore
{
    private readonly string _databasePath;

    public SqliteBuildStore(string databasePath)
    {
        _databasePath = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(_databasePath)!);
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS build_sessions (
                player_id TEXT PRIMARY KEY,
                document TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS build_progress (
                player_id TEXT PRIMARY KEY,
                document TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS build_runs (
                player_id TEXT NOT NULL,
                run_id TEXT NOT NULL,
                document TEXT NOT NULL,
                PRIMARY KEY (player_id, run_id)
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

    public async Task<BuildSessionDocument?> LoadSessionAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM build_sessions WHERE player_id = $id;";
        command.Parameters.AddWithValue("$id", playerId);
        string? json = (string?)await command.ExecuteScalarAsync(cancellationToken);
        return json is null ? null : Read<BuildSessionDocument>(json, playerId);
    }

    public async Task SaveSessionAsync(string playerId, BuildSessionDocument session, CancellationToken cancellationToken)
    {
        if (!string.Equals(session.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("A build session belongs to another player.");
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO build_sessions (player_id, document) VALUES ($id, $document) ON CONFLICT(player_id) DO UPDATE SET document = excluded.document;";
        command.Parameters.AddWithValue("$id", playerId);
        command.Parameters.AddWithValue("$document", JsonSerializer.Serialize(session, PersistenceJson.Options));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteSessionAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM build_sessions WHERE player_id = $id;";
        command.Parameters.AddWithValue("$id", playerId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<BuildRunDocument?> LoadRunAsync(string playerId, string runId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM build_runs WHERE player_id = $id AND run_id = $run;";
        command.Parameters.AddWithValue("$id", playerId);
        command.Parameters.AddWithValue("$run", runId);
        string? json = (string?)await command.ExecuteScalarAsync(cancellationToken);
        if (json is null)
        {
            return null;
        }

        var document = Read<BuildRunDocument>(json, playerId);
        if (!string.Equals(document.Result.RunId, runId, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Build run {runId} does not match its location.");
        }

        return document;
    }

    public async Task SaveRunAsync(string playerId, BuildRunDocument run, CancellationToken cancellationToken)
    {
        if (!string.Equals(run.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("A build run belongs to another player.");
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO build_runs (player_id, run_id, document) VALUES ($id, $run, $document);";
        command.Parameters.AddWithValue("$id", playerId);
        command.Parameters.AddWithValue("$run", run.Result.RunId);
        command.Parameters.AddWithValue("$document", JsonSerializer.Serialize(run, PersistenceJson.Options));
        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            throw new IOException($"Build run {run.Result.RunId} already exists; runs are immutable.", ex);
        }
    }

    public async Task<IReadOnlyList<string>> ListRunIdsAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT run_id FROM build_runs WHERE player_id = $id ORDER BY run_id;";
        command.Parameters.AddWithValue("$id", playerId);
        var ids = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }

    public async Task<IReadOnlyList<BuildProgressDocument>> ListProgressAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM build_progress ORDER BY player_id LIMIT 5000;";
        var documents = new List<BuildProgressDocument>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            try
            {
                documents.Add(Read<BuildProgressDocument>(reader.GetString(0), string.Empty));
            }
            catch (InvalidDataException)
            {
                // One damaged player must not close the shared screens for everybody.
            }
        }

        return documents;
    }

    public async Task<BuildProgressDocument> LoadProgressAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM build_progress WHERE player_id = $id;";
        command.Parameters.AddWithValue("$id", playerId);
        string? json = (string?)await command.ExecuteScalarAsync(cancellationToken);
        return json is null ? BuildProgressDocument.Initial(playerId) : Read<BuildProgressDocument>(json, playerId);
    }

    public async Task SaveProgressAsync(string playerId, BuildProgressDocument progress, CancellationToken cancellationToken)
    {
        if (!string.Equals(progress.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Build progress belongs to another player.");
        }

        await using var connection = await OpenAsync(cancellationToken);
        await SaveProgressAsync(connection, null, playerId, progress, cancellationToken);
    }

    /// <summary>Insert the run, save progress and clear the session in one transaction; re-commit is idempotent.</summary>
    public async Task CommitAsync(string playerId, BuildRunDocument run, BuildProgressDocument progress, CancellationToken cancellationToken)
    {
        if (!string.Equals(run.PlayerId, playerId, StringComparison.Ordinal) || !string.Equals(progress.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Build commit belongs to another player.");
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        string json = JsonSerializer.Serialize(run, PersistenceJson.Options);
        await using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = "INSERT OR IGNORE INTO build_runs (player_id, run_id, document) VALUES ($id, $run, $document);";
            insert.Parameters.AddWithValue("$id", playerId);
            insert.Parameters.AddWithValue("$run", run.Result.RunId);
            insert.Parameters.AddWithValue("$document", json);
            int inserted = await insert.ExecuteNonQueryAsync(cancellationToken);
            if (inserted == 0)
            {
                await using var existing = connection.CreateCommand();
                existing.Transaction = transaction;
                existing.CommandText = "SELECT document FROM build_runs WHERE player_id = $id AND run_id = $run;";
                existing.Parameters.AddWithValue("$id", playerId);
                existing.Parameters.AddWithValue("$run", run.Result.RunId);
                string? stored = (string?)await existing.ExecuteScalarAsync(cancellationToken);
                if (!string.Equals(stored, json, StringComparison.Ordinal))
                {
                    throw new IOException($"Build run {run.Result.RunId} already exists with another outcome.");
                }
            }
        }

        await SaveProgressAsync(connection, transaction, playerId, progress, cancellationToken);
        await using (var clear = connection.CreateCommand())
        {
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM build_sessions WHERE player_id = $id;";
            clear.Parameters.AddWithValue("$id", playerId);
            await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task SaveProgressAsync(SqliteConnection connection, SqliteTransaction? transaction, string playerId, BuildProgressDocument progress, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO build_progress (player_id, document) VALUES ($id, $document) ON CONFLICT(player_id) DO UPDATE SET document = excluded.document;";
        command.Parameters.AddWithValue("$id", playerId);
        command.Parameters.AddWithValue("$document", JsonSerializer.Serialize(progress, PersistenceJson.Options));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static T Read<T>(string json, string playerId)
        where T : class
    {
        T? document;
        try
        {
            document = JsonSerializer.Deserialize<T>(json, PersistenceJson.Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Build state is not valid JSON.", ex);
        }

        if (document is null)
        {
            throw new InvalidDataException("Build state is empty.");
        }

        int schemaVersion = document switch
        {
            BuildSessionDocument session => session.SchemaVersion,
            BuildRunDocument run => run.SchemaVersion,
            BuildProgressDocument progress => progress.SchemaVersion,
            _ => throw new InvalidDataException("Unknown build state document."),
        };
        int current = document switch
        {
            BuildSessionDocument => BuildSessionDocument.CurrentSchemaVersion,
            BuildRunDocument => BuildRunDocument.CurrentSchemaVersion,
            _ => BuildProgressDocument.CurrentSchemaVersion,
        };
        if (schemaVersion > current)
        {
            throw new UnsupportedSchemaVersionException(schemaVersion);
        }

        return document;
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
