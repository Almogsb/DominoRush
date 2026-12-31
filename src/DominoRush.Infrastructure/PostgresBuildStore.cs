using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using Npgsql;
using NpgsqlTypes;

namespace DominoRush.Infrastructure;

/// <summary>
/// PostgreSQL build state (ADR-0043) beside the player store: mutable sessions and progress, insert-only runs, and
/// one transaction for the topple commit. The migration enables RLS with no policies, so only the server's own
/// database role can reach the tables.
/// </summary>
public sealed class PostgresBuildStore : IBuildStore
{
    private readonly string _connectionString;

    public PostgresBuildStore(string connectionString)
    {
        _connectionString = connectionString;
        using var connection = new NpgsqlConnection(_connectionString);
        connection.Open();
        PostgresMigrations.Apply(connection);
    }

    public async Task<BuildSessionDocument?> LoadSessionAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT document::text FROM build_sessions WHERE player_id = @id;", connection);
        command.Parameters.AddWithValue("id", playerId);
        string? json = (string?)await command.ExecuteScalarAsync(cancellationToken);
        return json is null ? null : Read<BuildSessionDocument>(json);
    }

    public async Task SaveSessionAsync(string playerId, BuildSessionDocument session, CancellationToken cancellationToken)
    {
        if (!string.Equals(session.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("A build session belongs to another player.");
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "INSERT INTO build_sessions (player_id, document) VALUES (@id, @document::jsonb) ON CONFLICT (player_id) DO UPDATE SET document = EXCLUDED.document;",
            connection);
        command.Parameters.AddWithValue("id", playerId);
        command.Parameters.AddWithValue("document", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(session, PersistenceJson.Options));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteSessionAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("DELETE FROM build_sessions WHERE player_id = @id;", connection);
        command.Parameters.AddWithValue("id", playerId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<BuildRunDocument?> LoadRunAsync(string playerId, string runId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT document::text FROM build_runs WHERE player_id = @id AND run_id = @run;", connection);
        command.Parameters.AddWithValue("id", playerId);
        command.Parameters.AddWithValue("run", runId);
        string? json = (string?)await command.ExecuteScalarAsync(cancellationToken);
        if (json is null)
        {
            return null;
        }

        var document = Read<BuildRunDocument>(json);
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
        await using var command = new NpgsqlCommand(
            "INSERT INTO build_runs (player_id, run_id, document) VALUES (@id, @run, @document::jsonb);",
            connection);
        command.Parameters.AddWithValue("id", playerId);
        command.Parameters.AddWithValue("run", run.Result.RunId);
        command.Parameters.AddWithValue("document", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(run, PersistenceJson.Options));
        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new IOException($"Build run {run.Result.RunId} already exists; runs are immutable.", ex);
        }
    }

    public async Task<IReadOnlyList<string>> ListRunIdsAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT run_id FROM build_runs WHERE player_id = @id ORDER BY run_id;", connection);
        command.Parameters.AddWithValue("id", playerId);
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
        await using var command = new NpgsqlCommand("SELECT document::text FROM build_progress ORDER BY player_id LIMIT 5000;", connection);
        var documents = new List<BuildProgressDocument>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            try
            {
                documents.Add(Read<BuildProgressDocument>(reader.GetString(0)));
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
        await using var command = new NpgsqlCommand("SELECT document::text FROM build_progress WHERE player_id = @id;", connection);
        command.Parameters.AddWithValue("id", playerId);
        string? json = (string?)await command.ExecuteScalarAsync(cancellationToken);
        return json is null ? BuildProgressDocument.Initial(playerId) : Read<BuildProgressDocument>(json);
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
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var insert = new NpgsqlCommand(
            "INSERT INTO build_runs (player_id, run_id, document) VALUES (@id, @run, @document::jsonb) ON CONFLICT DO NOTHING;",
            connection,
            transaction))
        {
            insert.Parameters.AddWithValue("id", playerId);
            insert.Parameters.AddWithValue("run", run.Result.RunId);
            insert.Parameters.AddWithValue("document", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(run, PersistenceJson.Options));
            int inserted = await insert.ExecuteNonQueryAsync(cancellationToken);
            if (inserted == 0)
            {
                await using var existing = new NpgsqlCommand("SELECT document::text FROM build_runs WHERE player_id = @id AND run_id = @run;", connection, transaction);
                existing.Parameters.AddWithValue("id", playerId);
                existing.Parameters.AddWithValue("run", run.Result.RunId);
                string? stored = (string?)await existing.ExecuteScalarAsync(cancellationToken);
                if (stored is null || !string.Equals(Read<BuildRunDocument>(stored).Result.Hash, run.Result.Hash, StringComparison.Ordinal))
                {
                    throw new IOException($"Build run {run.Result.RunId} already exists with another outcome.");
                }
            }
        }

        await SaveProgressAsync(connection, transaction, playerId, progress, cancellationToken);
        await using (var clear = new NpgsqlCommand("DELETE FROM build_sessions WHERE player_id = @id;", connection, transaction))
        {
            clear.Parameters.AddWithValue("id", playerId);
            await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task SaveProgressAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        string playerId,
        BuildProgressDocument progress,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO build_progress (player_id, document) VALUES (@id, @document::jsonb) ON CONFLICT (player_id) DO UPDATE SET document = EXCLUDED.document;",
            connection,
            transaction);
        command.Parameters.AddWithValue("id", playerId);
        command.Parameters.AddWithValue("document", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(progress, PersistenceJson.Options));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static T Read<T>(string json)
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

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
