using System.Globalization;
using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>Everything persisted for one player in one atomically replaced file.</summary>
/// <remarks>
/// Schema 2 adds the config fingerprint of the active sequence; schema 3 adds progression (Charge, levels, Legacy
/// inventory and loadout, Perfect target, Freeze bank) and the stored answers of upgrades and loadout changes; schema 4
/// adds the continuation spec (ledger, battle, daily gift, Machine, Empire, season, relics, notifications) and the
/// stored answers of their intents. Older files migrate on read: every new member has a neutral default.
/// </remarks>
public sealed record PlayerDocument(int SchemaVersion, PlayerState State, IReadOnlyList<IdempotencyRecord> Idempotency)
{
    public const int CurrentSchemaVersion = 4;
}

/// <summary>
/// Stored with the state in the same write, so a committed mutation and its idempotency record can
/// never diverge. PLACE stores its full response; TOPPLE stores the run id of its immutable run file;
/// capacity upgrades and loadout changes store their <see cref="ProgressionResponse"/>; the continuation spec intents
/// store their response as JSON in <see cref="ResponseJson"/>.
/// </summary>
public sealed record IdempotencyRecord(
    string Key,
    string Operation,
    string RequestFingerprint,
    long ResultRevision,
    DateTimeOffset CreatedAt,
    PlaceResponse? PlaceResponse,
    string? RunId)
{
    public ProgressionResponse? ProgressionResponse { get; init; }

    /// <summary>The stored answer of a meta intent (attack, daily gift, upgrade, build, claim, pack), as API JSON.</summary>
    public string? ResponseJson { get; init; }
}

public static class IdempotencyOperations
{
    public const string Place = "place";
    public const string Topple = "topple";
    public const string CapacityUpgrade = "capacity-upgrade";
    public const string LegacyLoadout = "legacy-loadout";
}

public interface IGameRepository
{
    /// <summary>Serializes all reads and mutations of one player.</summary>
    Task<IAsyncDisposable> LockPlayerAsync(string playerId, CancellationToken cancellationToken);

    Task<PlayerDocument?> LoadAsync(string playerId, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the player document: the commit point of every mutation. It is a compare-and-swap: it succeeds only
    /// while the stored document still has <paramref name="expectedRevision"/> (the revision the caller loaded), or,
    /// when that is null, while no document exists yet. Otherwise it changes nothing and throws
    /// <see cref="PlayerConflictException"/>, so two servers sharing one store can never both commit on one revision.
    /// </summary>
    Task SaveAsync(PlayerDocument document, long? expectedRevision, CancellationToken cancellationToken);

    /// <summary>
    /// Writes an immutable run file before the commit. A run that no committed state references is an
    /// orphan: it is never served and grants nothing.
    /// </summary>
    Task SaveRunAsync(ToppleRun run, CancellationToken cancellationToken);

    Task<ToppleRun?> LoadRunAsync(string playerId, string runId, CancellationToken cancellationToken);

    Task<string?> GetLocalPlayerIdAsync(CancellationToken cancellationToken);

    Task SetLocalPlayerIdAsync(string playerId, CancellationToken cancellationToken);

    /// <summary>Every stored player, in ordinal order: attack targets and leaderboards (continuation spec 3, 7).</summary>
    Task<IReadOnlyList<string>> ListPlayerIdsAsync(CancellationToken cancellationToken);

    /// <summary>Every stored run of one player, for migration and diagnostics.</summary>
    Task<IReadOnlyList<string>> ListRunIdsAsync(string playerId, CancellationToken cancellationToken);
}

public interface ISeasonCatalog
{
    /// <summary>The season running at <paramref name="now"/>, or null between seasons or without season files.</summary>
    SeasonDefinition? Current(DateTimeOffset now);

    SeasonDefinition? Find(string seasonId);

    IReadOnlyList<SeasonDefinition> All { get; }
}

/// <summary>No installed seasons: the default until a catalog is configured.</summary>
public sealed class EmptySeasonCatalog : ISeasonCatalog
{
    public static readonly EmptySeasonCatalog Instance = new();

    public IReadOnlyList<SeasonDefinition> All => [];

    public SeasonDefinition? Current(DateTimeOffset now) => null;

    public SeasonDefinition? Find(string seasonId) => null;
}

/// <summary>
/// A save lost the compare-and-swap of <see cref="IGameRepository.SaveAsync"/>: another writer committed first and
/// nothing was changed. Mutations run again from a fresh load (<c>CommitRetry</c>), where a retried intent finds its
/// stored answer and a stale one gets the usual 409.
/// </summary>
public sealed class PlayerConflictException(string playerId, long? expectedRevision, long? storedRevision)
    : Exception(string.Create(
        CultureInfo.InvariantCulture,
        $"Player {playerId} changed concurrently: expected revision {expectedRevision?.ToString(CultureInfo.InvariantCulture) ?? "none"}, stored {storedRevision?.ToString(CultureInfo.InvariantCulture) ?? "none"}."))
{
    public string PlayerId { get; } = playerId;

    public long? ExpectedRevision { get; } = expectedRevision;

    public long? StoredRevision { get; } = storedRevision;
}

public interface IGameConfigProvider
{
    /// <summary>Configuration used to start new sequences.</summary>
    GameConfig Active { get; }

    IReadOnlyList<string> Versions { get; }

    GameConfig? Find(string configVersion);

    /// <summary>The frozen form of a configuration this provider serves: its document and content fingerprint.</summary>
    ConfigSnapshot SnapshotOf(GameConfig config);
}

/// <param name="Fingerprint">SHA-256 of the canonical document (see <see cref="ConfigFingerprints"/>).</param>
public sealed record ConfigSnapshot(string ConfigVersion, string Fingerprint, string Document);

/// <summary>
/// Write-once store of the config snapshots that sequences were stamped with (section 12: a run is always
/// resolved with its original configuration, even if the installed file later disappears).
/// </summary>
public interface IConfigSnapshotStore
{
    /// <summary>Writes the snapshot unless one with the same fingerprint exists; never overwrites.</summary>
    Task SaveAsync(ConfigSnapshot snapshot, CancellationToken cancellationToken);

    /// <summary>The verified and validated config with this fingerprint, or null when none is stored.</summary>
    Task<GameConfig?> LoadAsync(string fingerprint, CancellationToken cancellationToken);
}

public sealed record ConfigValidationReport(string? Source, string? ConfigVersion, bool IsValid, IReadOnlyList<ConfigIssue> Issues);

public interface IConfigDocumentValidator
{
    /// <summary>Schema (structure) plus semantic validation of one config document.</summary>
    ConfigValidationReport ValidateDocument(string json, string source);

    IReadOnlyList<ConfigValidationReport> ValidateInstalled();
}

/// <param name="DevTools">True only for a dev sandbox server (--dev); advertised to the UI in bootstrap.</param>
public sealed record GameOptions(int IdempotencyRetention = 500, bool DevTools = false);

public sealed record GameContext(
    IGameRepository Repository,
    IGameConfigProvider Configs,
    IClock Clock,
    IRandomStreamFactory Random,
    IIdGenerator Ids,
    GameOptions Options,
    IConfigSnapshotStore Snapshots)
{
    /// <summary>Installed seasons (continuation spec 7); none unless the host configures a catalog.</summary>
    public ISeasonCatalog Seasons { get; init; } = EmptySeasonCatalog.Instance;
}
