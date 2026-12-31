using System.Text;
using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// Append-only build ledger per player (<c>players/{id}/build/audit.jsonl</c>), hash-chained like the economy audit.
/// The writer runs under the player's repository lock; a torn last line is ignored on read so a crash cannot stop a
/// later append, and the verifier reports it.
/// </summary>
public sealed class FileBuildAudit : IBuildAudit
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
    };

    private readonly string _root;
    private readonly IClock _clock;

    public FileBuildAudit(string dataDirectory, IClock clock)
    {
        _root = Path.GetFullPath(dataDirectory);
        _clock = clock;
        Directory.CreateDirectory(_root);
    }

    public async Task AppendAsync(string playerId, BuildToppleResult result, CancellationToken cancellationToken)
    {
        var entries = await ReadAsync(playerId, cancellationToken);
        var previous = entries.Count > 0 ? entries[^1] : null;
        var entry = new BuildAuditEntry(
            BuildAuditEntry.CurrentSchemaVersion,
            (previous?.Sequence ?? 0) + 1,
            previous?.Hash ?? BuildAuditEntry.GenesisHash,
            result.RunId,
            result.LevelId,
            result.LevelVersion,
            result.Hash,
            result.Score,
            result.Stars,
            result.Gems,
            result.AllToppled,
            BuildAuditCanonical.Placements(result.Placements),
            _clock.UtcNow,
            string.Empty);
        entry = entry with { Hash = BuildAuditCanonical.Hash(entry) };

        string path = PathFor(playerId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string line = JsonSerializer.Serialize(entry, Options) + "\n";
        if (File.Exists(path) && new FileInfo(path).Length > 0 && !EndsWithNewline(path))
        {
            line = "\n" + line;
        }

        await File.AppendAllTextAsync(path, line, new UTF8Encoding(false), cancellationToken);
    }

    public Task<IReadOnlyList<BuildAuditEntry>> ReadAsync(string playerId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = PathFor(playerId);
        if (!File.Exists(path))
        {
            return Task.FromResult<IReadOnlyList<BuildAuditEntry>>([]);
        }

        string[] lines = File.ReadAllText(path, Encoding.UTF8).Split('\n');
        var entries = new List<BuildAuditEntry>();
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            try
            {
                var entry = JsonSerializer.Deserialize<BuildAuditEntry>(line, Options)
                    ?? throw new InvalidDataException("The build ledger has an empty record.");
                if (entry.SchemaVersion > BuildAuditEntry.CurrentSchemaVersion)
                {
                    throw new UnsupportedSchemaVersionException(entry.SchemaVersion);
                }

                entries.Add(entry);
            }
            catch (JsonException) when (i == lines.Length - 1)
            {
                // A torn last line is a crash tail: it was never a committed record.
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("The build ledger is not valid JSON.", ex);
            }
        }

        return Task.FromResult<IReadOnlyList<BuildAuditEntry>>(entries);
    }

    private string PathFor(string playerId)
    {
        if (!RequestValidation.IsValidEntityId(playerId))
        {
            throw new ArgumentException("Invalid player id.", nameof(playerId));
        }

        string path = Path.GetFullPath(Path.Combine(_root, "players", playerId, "build", "audit.jsonl"));
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Path escapes the data directory.", nameof(playerId));
        }

        return path;
    }

    private static bool EndsWithNewline(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        stream.Seek(-1, SeekOrigin.End);
        return stream.ReadByte() == '\n';
    }
}
