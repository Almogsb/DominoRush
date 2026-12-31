using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>
/// One line of the server-only build ledger (<c>players/{id}/build/audit.jsonl</c>). It records what was committed,
/// not the player's economy: the run, level version, outcome hash, score, stars, gems, placements fingerprint and
/// time. <see cref="Hash"/> seals the line and, through <see cref="PreviousHash"/>, every line before it.
/// </summary>
public sealed record BuildAuditEntry(
    int SchemaVersion,
    long Sequence,
    string PreviousHash,
    string RunId,
    string LevelId,
    int LevelVersion,
    string OutcomeHash,
    int Score,
    int Stars,
    int Gems,
    bool AllToppled,
    string PlacementsHash,
    DateTimeOffset CommittedAt,
    string Hash)
{
    public const int CurrentSchemaVersion = 1;
    public const string GenesisHash = "genesis";
}

public interface IBuildAudit
{
    Task AppendAsync(string playerId, BuildToppleResult result, CancellationToken cancellationToken);

    Task<IReadOnlyList<BuildAuditEntry>> ReadAsync(string playerId, CancellationToken cancellationToken);
}

/// <summary>A host that does not record a build ledger; the game still works, the audit is simply absent.</summary>
public sealed class NullBuildAudit : IBuildAudit
{
    public static readonly NullBuildAudit Instance = new();

    public Task AppendAsync(string playerId, BuildToppleResult result, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<BuildAuditEntry>> ReadAsync(string playerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BuildAuditEntry>>([]);
}

/// <summary>The canonical bytes and fingerprints of the build ledger; shared by the writer and the verifier.</summary>
public static class BuildAuditCanonical
{
    public static string Placements(IReadOnlyList<BuildPlacement> placements)
    {
        var text = new StringBuilder();
        foreach (var placement in placements.OrderBy(p => p.Slot))
        {
            text.Append(placement.Slot.ToString(CultureInfo.InvariantCulture)).Append(':')
                .Append(placement.StoneId).Append(':')
                .Append(placement.Orientation).Append(';');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }

    public static string Line(BuildAuditEntry entry)
    {
        var text = new StringBuilder();
        text.Append(entry.SchemaVersion.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(entry.Sequence.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(entry.PreviousHash).Append('|')
            .Append(entry.RunId).Append('|')
            .Append(entry.LevelId).Append('|')
            .Append(entry.LevelVersion.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(entry.OutcomeHash).Append('|')
            .Append(entry.Score.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(entry.Stars.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(entry.Gems.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(entry.AllToppled ? "1" : "0").Append('|')
            .Append(entry.PlacementsHash).Append('|')
            .Append(entry.CommittedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        return text.ToString();
    }

    public static string Hash(BuildAuditEntry entry) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Line(entry))));

    /// <summary>
    /// Verifies sequence, the previous-hash link and each line's own hash. A copied or re-sealed entry cannot pass
    /// without re-writing every later link.
    /// </summary>
    public static bool Verify(IReadOnlyList<BuildAuditEntry> entries)
    {
        string previous = BuildAuditEntry.GenesisHash;
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry.Sequence != i + 1
                || !string.Equals(entry.PreviousHash, previous, StringComparison.Ordinal)
                || !string.Equals(entry.Hash, Hash(entry), StringComparison.Ordinal))
            {
                return false;
            }

            previous = entry.Hash;
        }

        return true;
    }
}
