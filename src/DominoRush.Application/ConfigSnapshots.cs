using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>
/// Content fingerprints of config documents. The canonical form sorts object keys and drops whitespace,
/// so reformatting a file never changes its fingerprint while any change of a value does. It is computed
/// from the document, not from the in-memory model, so new optional model members in later builds cannot
/// change the fingerprint of an existing file.
/// </summary>
public static class ConfigFingerprints
{
    public static string Compute(string document) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Canonical(document))));

    public static string Canonical(string document) =>
        Sorted(JsonNode.Parse(document))?.ToJsonString() ?? "null";

    private static JsonNode? Sorted(JsonNode? node) => node switch
    {
        JsonObject obj => new JsonObject(obj
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
        JsonArray array => new JsonArray(array.Select(Sorted).ToArray()),
        _ => node?.DeepClone(),
    };
}

/// <summary>Which configuration a sequence plays with (versioned config snapshots, ADR-0006).</summary>
internal static class SequenceConfigs
{
    /// <summary>
    /// An empty sequence starts with the active config. A started sequence uses its stamped snapshot, served
    /// from the installed configs while one still has that fingerprint, otherwise from the snapshot store.
    /// A sequence started before snapshots existed uses the installed config of its version.
    /// </summary>
    public static async Task<GameConfig?> ForAsync(GameContext context, ActiveSequence sequence, CancellationToken cancellationToken)
    {
        if (sequence.Stones.Count == 0)
        {
            return context.Configs.Active;
        }

        var installed = context.Configs.Find(sequence.ConfigVersion ?? string.Empty);
        if (sequence.ConfigFingerprint is not { } fingerprint)
        {
            return installed;
        }

        return installed is not null && string.Equals(context.Configs.SnapshotOf(installed).Fingerprint, fingerprint, StringComparison.Ordinal)
            ? installed
            : await context.Snapshots.LoadAsync(fingerprint, cancellationToken);
    }

    /// <summary>
    /// Freezes <paramref name="config"/> and stamps its fingerprint on a sequence that has none yet. The snapshot
    /// is written before the caller commits the state that references it, so a stamp never points at nothing.
    /// </summary>
    public static async Task<ActiveSequence> StampAsync(GameContext context, ActiveSequence sequence, GameConfig config, CancellationToken cancellationToken)
    {
        if (sequence.ConfigFingerprint is not null)
        {
            return sequence;
        }

        var snapshot = context.Configs.SnapshotOf(config);
        await context.Snapshots.SaveAsync(snapshot, cancellationToken);
        return sequence with { ConfigFingerprint = snapshot.Fingerprint };
    }
}
