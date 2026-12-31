using System.Text;
using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// Append-only build crown ledger per player (<c>players/{id}/build/economy.jsonl</c>), hash-chained like the
/// economy audit. The writer runs under the player's repository lock; a torn last line is ignored on read so a
/// crash cannot stop a later append, and the verifier reports it.
/// </summary>
public sealed class FileBuildEconomyAudit : IBuildEconomyAudit
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
    };

    private readonly string _root;
    private readonly IClock _clock;

    public FileBuildEconomyAudit(string dataDirectory, IClock clock)
    {
        _root = Path.GetFullPath(dataDirectory);
        _clock = clock;
        Directory.CreateDirectory(_root);
    }

    public async Task AppendAsync(string playerId, string reason, int amount, int balance, CancellationToken cancellationToken)
    {
        var entries = await ReadAsync(playerId, cancellationToken);
        var previous = entries.Count > 0 ? entries[^1] : null;
        string path = PathFor(playerId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        if (previous is null)
        {
            // A wallet that predates the ledger gets an opening line with its pre-existing balance, so the chain
            // still reconciles: opening + every later movement equals the wallet.
            int opening = balance - amount;
            if (opening != 0)
            {
                var openingEntry = new BuildEconomyEntry(
                    BuildEconomyEntry.CurrentSchemaVersion,
                    1,
                    BuildEconomyEntry.GenesisHash,
                    "opening",
                    opening,
                    opening,
                    _clock.UtcNow,
                    string.Empty);
                openingEntry = openingEntry with { Hash = BuildEconomyCanonical.Hash(openingEntry) };
                await AppendLineAsync(path, openingEntry, cancellationToken);
                previous = openingEntry;
            }
        }

        var entry = new BuildEconomyEntry(
            BuildEconomyEntry.CurrentSchemaVersion,
            (previous?.Sequence ?? 0) + 1,
            previous?.Hash ?? BuildEconomyEntry.GenesisHash,
            reason,
            amount,
            balance,
            _clock.UtcNow,
            string.Empty);
        entry = entry with { Hash = BuildEconomyCanonical.Hash(entry) };
        await AppendLineAsync(path, entry, cancellationToken);
    }

    private static async Task AppendLineAsync(string path, BuildEconomyEntry entry, CancellationToken cancellationToken)
    {
        string line = JsonSerializer.Serialize(entry, Options) + "\n";
        if (File.Exists(path) && new FileInfo(path).Length > 0 && !EndsWithNewline(path))
        {
            line = "\n" + line;
        }

        await File.AppendAllTextAsync(path, line, new UTF8Encoding(false), cancellationToken);
    }

    public Task<IReadOnlyList<BuildEconomyEntry>> ReadAsync(string playerId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = PathFor(playerId);
        if (!File.Exists(path))
        {
            return Task.FromResult<IReadOnlyList<BuildEconomyEntry>>([]);
        }

        string[] lines = File.ReadAllText(path, Encoding.UTF8).Split('\n');
        var entries = new List<BuildEconomyEntry>();
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            try
            {
                var entry = JsonSerializer.Deserialize<BuildEconomyEntry>(line, Options)
                    ?? throw new InvalidDataException("The build crown ledger has an empty record.");
                if (entry.SchemaVersion > BuildEconomyEntry.CurrentSchemaVersion)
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
                throw new InvalidDataException("The build crown ledger is not valid JSON.", ex);
            }
        }

        return Task.FromResult<IReadOnlyList<BuildEconomyEntry>>(entries);
    }

    private string PathFor(string playerId)
    {
        if (!RequestValidation.IsValidEntityId(playerId))
        {
            throw new ArgumentException("Invalid player id.", nameof(playerId));
        }

        string path = Path.GetFullPath(Path.Combine(_root, "players", playerId, "build", "economy.jsonl"));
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
