using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// Shared serialization and migration for player documents and runs. The file store and the SQLite store
/// keep the same bytes, so a document moved between them keeps every fingerprint and sequence snapshot.
/// </summary>
internal static class PlayerDocumentCodec
{
    public static PlayerDocument Read(byte[] bytes, string? expectedPlayerId = null)
    {
        var node = JsonNode.Parse(bytes) as JsonObject
            ?? throw new InvalidDataException("A player document must be a JSON object.");
        int schemaVersion;
        try
        {
            schemaVersion = node["schemaVersion"]?.GetValue<int>() ?? throw new InvalidDataException("schemaVersion is missing.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("schemaVersion is not an integer.", ex);
        }

        // Explicit migrations: refuse future versions instead of guessing, never overwrite them.
        if (schemaVersion > PlayerDocument.CurrentSchemaVersion)
        {
            throw new UnsupportedSchemaVersionException(schemaVersion);
        }

        if (schemaVersion == 1)
        {
            // 1 -> 2 only adds the optional config fingerprint of the active sequence. A schema 1 sequence has
            // none and keeps resolving with the installed config of its version until its next PLACE stamps it.
            node["schemaVersion"] = 2;
            schemaVersion = 2;
        }

        if (schemaVersion == 2)
        {
            // 2 -> 3 adds progression (Phase 4). Every new member has a neutral default.
            node["schemaVersion"] = 3;
            schemaVersion = 3;
        }

        if (schemaVersion == 3)
        {
            // 3 -> 4 adds the continuation spec (ledger, battle, daily gift, Machine, Empire, season, relics,
            // notifications). Every new member has a neutral default.
            node["schemaVersion"] = 4;
            schemaVersion = 4;
        }

        if (schemaVersion < PlayerDocument.CurrentSchemaVersion)
        {
            throw new InvalidDataException($"No migration is defined for player schema version {schemaVersion}.");
        }

        var document = node.Deserialize<PlayerDocument>(PersistenceJson.Options)
            ?? throw new InvalidDataException("A player document is empty.");

        // Valid JSON that breaks a section 9.2 invariant is corruption too.
        var violations = StateInvariants.Check(document.State);
        if (violations.Count > 0)
        {
            throw new InvalidDataException("Player state violates invariants: " + string.Join("; ", violations));
        }

        if (expectedPlayerId is not null && !string.Equals(document.State.PlayerId, expectedPlayerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Player document belongs to another player ({document.State.PlayerId}).");
        }

        return document;
    }

    public static byte[] Write(PlayerDocument document) => JsonSerializer.SerializeToUtf8Bytes(document, PersistenceJson.Options);

    public static byte[] WriteRun(ToppleRun run) => JsonSerializer.SerializeToUtf8Bytes(run, PersistenceJson.Options);

    public static ToppleRun ReadRun(byte[] bytes, string playerId, string runId)
    {
        var run = JsonSerializer.Deserialize<ToppleRun>(bytes, PersistenceJson.Options)
            ?? throw new InvalidDataException($"Topple run {runId} is empty.");
        if (!string.Equals(run.RunId, runId, StringComparison.Ordinal) || !string.Equals(run.PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Topple run {runId} does not match its location.");
        }

        return run;
    }

    public sealed record LocalPlayerPointer(string PlayerId);
}


