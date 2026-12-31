using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// File-backed build state (ADR-0043, Phase 1): <c>players/{id}/build/session.json</c>,
/// <c>players/{id}/build/progress.json</c> and immutable <c>players/{id}/build/runs/{runId}.json</c>.
/// The session and progress files are atomically replaced with one backup; runs are create-only, like topple runs.
/// Callers hold the repository's per-player lock, so two requests never write the same session at once.
/// </summary>
public sealed class FileBuildStore : IBuildStore
{
    private const string SessionFile = "session.json";
    private const string ProgressFile = "progress.json";

    private readonly string _root;
    private readonly AtomicFileWriter _writer;

    public FileBuildStore(string dataDirectory, AtomicFileWriter writer)
    {
        _root = Path.GetFullPath(dataDirectory);
        _writer = writer;
        Directory.CreateDirectory(_root);
    }

    public Task<BuildSessionDocument?> LoadSessionAsync(string playerId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = Contained(Path.Combine(BuildDirectory(playerId), SessionFile));
        if (!File.Exists(path) && !File.Exists(path + AtomicFileWriter.BackupSuffix))
        {
            return Task.FromResult<BuildSessionDocument?>(null);
        }

        var document = Read<BuildSessionDocument>(path, playerId);
        return Task.FromResult<BuildSessionDocument?>(document);
    }

    public Task SaveSessionAsync(string playerId, BuildSessionDocument session, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(session.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("A build session belongs to another player.");
        }

        string path = Contained(Path.Combine(BuildDirectory(playerId), SessionFile));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _writer.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(session, PersistenceJson.Options), keepBackup: true);
        return Task.CompletedTask;
    }

    public Task DeleteSessionAsync(string playerId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = Contained(Path.Combine(BuildDirectory(playerId), SessionFile));
        TryDelete(path);
        TryDelete(path + AtomicFileWriter.BackupSuffix);
        TryDelete(path + AtomicFileWriter.TempSuffix);
        return Task.CompletedTask;
    }

    public Task<BuildRunDocument?> LoadRunAsync(string playerId, string runId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = RunPath(playerId, runId);
        if (!File.Exists(path))
        {
            return Task.FromResult<BuildRunDocument?>(null);
        }

        var document = Read<BuildRunDocument>(path, playerId);
        if (!string.Equals(document.Result.RunId, runId, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Build run {runId} does not match its location.");
        }

        return Task.FromResult<BuildRunDocument?>(document);
    }

    public Task SaveRunAsync(string playerId, BuildRunDocument run, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(run.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("A build run belongs to another player.");
        }

        string path = RunPath(playerId, run.Result.RunId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!_writer.WriteOnce(path, JsonSerializer.SerializeToUtf8Bytes(run, PersistenceJson.Options)))
        {
            throw new IOException($"Build run {run.Result.RunId} already exists; runs are immutable.");
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListRunIdsAsync(string playerId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string directory = Contained(Path.Combine(BuildDirectory(playerId), "runs"));
        IReadOnlyList<string> ids = !Directory.Exists(directory)
            ? []
            : Directory.GetFiles(directory, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(id => id is not null && RequestValidation.IsValidEntityId(id))
                .Select(id => id!)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToList();
        return Task.FromResult(ids);
    }

    public async Task<IReadOnlyList<BuildProgressDocument>> ListProgressAsync(CancellationToken cancellationToken)
    {
        string players = Contained(Path.Combine(_root, "players"));
        if (!Directory.Exists(players))
        {
            return [];
        }

        var documents = new List<BuildProgressDocument>();
        foreach (string directory in Directory.GetDirectories(players).OrderBy(d => d, StringComparer.Ordinal).Take(5000))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string playerId = Path.GetFileName(directory);
            if (!RequestValidation.IsValidEntityId(playerId))
            {
                continue;
            }

            string path = Path.Combine(directory, "build", ProgressFile);
            if (!File.Exists(path) && !File.Exists(path + AtomicFileWriter.BackupSuffix))
            {
                continue;
            }

            try
            {
                documents.Add(await LoadProgressAsync(playerId, cancellationToken));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException)
            {
                // One damaged player must not close the shared screens for everybody.
            }
        }

        return documents;
    }

    public Task<BuildProgressDocument> LoadProgressAsync(string playerId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = Contained(Path.Combine(BuildDirectory(playerId), ProgressFile));
        if (!File.Exists(path) && !File.Exists(path + AtomicFileWriter.BackupSuffix))
        {
            return Task.FromResult(BuildProgressDocument.Initial(playerId));
        }

        var document = Read<BuildProgressDocument>(path, playerId);
        return Task.FromResult(document);
    }

    public Task SaveProgressAsync(string playerId, BuildProgressDocument progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(progress.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Build progress belongs to another player.");
        }

        string path = Contained(Path.Combine(BuildDirectory(playerId), ProgressFile));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _writer.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(progress, PersistenceJson.Options), keepBackup: true);
        return Task.CompletedTask;
    }

    /// <summary>
    /// The run is create-only, so a retry after a crash between the run and the progress sees the same run and
    /// continues; anything else is an integrity failure and is never overwritten.
    /// </summary>
    public async Task CommitAsync(string playerId, BuildRunDocument run, BuildProgressDocument progress, CancellationToken cancellationToken)
    {
        try
        {
            await SaveRunAsync(playerId, run, cancellationToken);
        }
        catch (IOException)
        {
            var existing = await LoadRunAsync(playerId, run.Result.RunId, cancellationToken);
            if (existing is null || !string.Equals(existing.Result.Hash, run.Result.Hash, StringComparison.Ordinal))
            {
                throw;
            }
        }

        // The run is on disk: a client that disconnects now must not leave the commit half done.
        await SaveProgressAsync(playerId, progress, CancellationToken.None);
        await DeleteSessionAsync(playerId, CancellationToken.None);
    }

    private static T Read<T>(string path, string playerId)
        where T : class
    {
        string backup = path + AtomicFileWriter.BackupSuffix;
        if (!File.Exists(path) && File.Exists(backup))
        {
            path = backup;
        }

        T? document;
        try
        {
            document = JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), PersistenceJson.Options);
        }
        catch (JsonException) when (path != backup && File.Exists(backup))
        {
            return Read<T>(backup, playerId);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Build state {Path.GetFileName(path)} is not valid JSON.", ex);
        }

        if (document is null)
        {
            throw new InvalidDataException($"Build state {Path.GetFileName(path)} is empty.");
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

    private string BuildDirectory(string playerId)
    {
        if (!RequestValidation.IsValidEntityId(playerId))
        {
            throw new ArgumentException("Invalid player id.", nameof(playerId));
        }

        return Contained(Path.Combine(_root, "players", playerId, "build"));
    }

    private string RunPath(string playerId, string runId)
    {
        if (!RequestValidation.IsValidEntityId(runId))
        {
            throw new ArgumentException("Invalid run id.", nameof(runId));
        }

        return Contained(Path.Combine(BuildDirectory(playerId), "runs", runId + ".json"));
    }

    private string Contained(string path)
    {
        string full = Path.GetFullPath(path);
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Path escapes the data directory.", nameof(path));
        }

        return full;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
