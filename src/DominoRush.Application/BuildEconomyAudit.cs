using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DominoRush.Application;

/// <summary>
/// One line of the server-only build crown ledger (<c>players/{id}/build/economy.jsonl</c>). Every build crown
/// movement - a chest, the daily chest, a rival bounty, the collection bonus, the shop, a weekly goal, the pass or a
/// rewarded ad - is recorded with its signed amount and the balance after it. <see cref="Hash"/> seals the line and,
/// through <see cref="PreviousHash"/>, every line before it.
/// </summary>
public sealed record BuildEconomyEntry(
    int SchemaVersion,
    long Sequence,
    string PreviousHash,
    string Reason,
    int Amount,
    int Balance,
    DateTimeOffset At,
    string Hash)
{
    public const int CurrentSchemaVersion = 1;
    public const string GenesisHash = "genesis";
}

public interface IBuildEconomyAudit
{
    Task AppendAsync(string playerId, string reason, int amount, int balance, CancellationToken cancellationToken);

    Task<IReadOnlyList<BuildEconomyEntry>> ReadAsync(string playerId, CancellationToken cancellationToken);
}

/// <summary>A host that does not record a crown ledger; the game still works, the audit is simply absent.</summary>
public sealed class NullBuildEconomyAudit : IBuildEconomyAudit
{
    public static readonly NullBuildEconomyAudit Instance = new();

    public Task AppendAsync(string playerId, string reason, int amount, int balance, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<BuildEconomyEntry>> ReadAsync(string playerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BuildEconomyEntry>>([]);
}

/// <summary>The canonical bytes, hash and verification of the build crown ledger.</summary>
public static class BuildEconomyCanonical
{
    public static string Line(BuildEconomyEntry entry) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{entry.SchemaVersion}|{entry.Sequence}|{entry.PreviousHash}|{entry.Reason}|{entry.Amount}|{entry.Balance}|{entry.At.ToUniversalTime():O}");

    public static string Hash(BuildEconomyEntry entry) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Line(entry))));

    /// <summary>
    /// Verifies sequence, the previous-hash link, each line's own hash and that every line's balance equals the
    /// previous balance plus its amount. A missing, inserted or edited movement breaks the chain.
    /// </summary>
    public static bool Verify(IReadOnlyList<BuildEconomyEntry> entries)
    {
        string previous = BuildEconomyEntry.GenesisHash;
        int balance = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry.Sequence != i + 1
                || !string.Equals(entry.PreviousHash, previous, StringComparison.Ordinal)
                || !string.Equals(entry.Hash, Hash(entry), StringComparison.Ordinal)
                || entry.Balance != balance + entry.Amount)
            {
                return false;
            }

            balance = entry.Balance;
            previous = entry.Hash;
        }

        return true;
    }

    /// <summary>The balance the ledger ends on (zero for an empty ledger).</summary>
    public static int BalanceOf(IReadOnlyList<BuildEconomyEntry> entries) => entries.Count == 0 ? 0 : entries[^1].Balance;

    /// <summary>The sum of every recorded amount; equals <see cref="BalanceOf"/> for a valid ledger.</summary>
    public static int SumOf(IReadOnlyList<BuildEconomyEntry> entries) => entries.Sum(entry => entry.Amount);
}
