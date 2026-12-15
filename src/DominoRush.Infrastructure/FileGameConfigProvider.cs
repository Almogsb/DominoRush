using System.Text.Json;
using System.Text.Json.Serialization;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// Loads every <c>config/game-config.&lt;version&gt;.json</c>, validates schema and semantics and keeps
/// them by version so a sequence is always resolved with the version it started with.
/// The server refuses to start if any installed config is invalid.
/// </summary>
public sealed class FileGameConfigProvider : IGameConfigProvider, IConfigDocumentValidator
{
    public const string SchemaFileName = "game-config.schema.json";
    private const string FilePrefix = "game-config.";

    private static readonly JsonSerializerOptions ConfigJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 32,
    };

    private readonly string _directory;
    private readonly JsonSchemaSubsetValidator _schema;
    private readonly Dictionary<string, Installed> _configs;

    public FileGameConfigProvider(string configDirectory, string? activeVersion = null)
    {
        _directory = Path.GetFullPath(configDirectory);
        using (var schemaDocument = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(_directory, SchemaFileName)), DocumentOptions))
        {
            _schema = new JsonSchemaSubsetValidator(schemaDocument.RootElement);
        }

        var reports = LoadInstalled(out var configs);
        var failures = reports.Where(r => !r.IsValid).ToList();
        if (failures.Count > 0 || configs.Count == 0)
        {
            throw new ConfigLoadException(failures.Count > 0 ? failures : [new ConfigValidationReport(_directory, null, false, [new ConfigIssue("$", "no game-config.<version>.json file found.")])]);
        }

        _configs = configs;
        Versions = configs.Keys.OrderBy(v => v.Length).ThenBy(v => v, StringComparer.Ordinal).ToList();
        string active = activeVersion ?? Versions[^1];
        Active = Find(active) ?? throw new ConfigLoadException([new ConfigValidationReport(_directory, active, false, [new ConfigIssue("$", $"active config version '{active}' is not installed.")])]);
    }

    public GameConfig Active { get; }

    public IReadOnlyList<string> Versions { get; }

    public GameConfig? Find(string configVersion) => _configs.GetValueOrDefault(configVersion)?.Config;

    public ConfigSnapshot SnapshotOf(GameConfig config) =>
        _configs.TryGetValue(config.ConfigVersion, out var installed) && ReferenceEquals(installed.Config, config)
            ? installed.Snapshot
            : throw new ArgumentException($"Config '{config.ConfigVersion}' is not one of the installed configurations.", nameof(config));

    public ConfigValidationReport ValidateDocument(string json, string source) => Validate(json, source, out _);

    /// <summary>Schema plus semantic validation; <paramref name="config"/> is set only when the document is valid.</summary>
    public ConfigValidationReport ValidateDocument(string json, string source, out GameConfig? config) => Validate(json, source, out config);

    public IReadOnlyList<ConfigValidationReport> ValidateInstalled() => LoadInstalled(out _);

    private List<ConfigValidationReport> LoadInstalled(out Dictionary<string, Installed> configs)
    {
        configs = new Dictionary<string, Installed>(StringComparer.Ordinal);
        var reports = new List<ConfigValidationReport>();
        var files = Directory.GetFiles(_directory, FilePrefix + "*.json")
            .Where(f => !string.Equals(Path.GetFileName(f), SchemaFileName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.Ordinal);

        foreach (string file in files)
        {
            string fileName = Path.GetFileName(file);
            string json = File.ReadAllText(file);
            var report = Validate(json, fileName, out var config);
            if (config is not null)
            {
                // The file name carries the version so that an edited balance cannot silently reuse a version.
                string expectedName = $"{FilePrefix}{config.ConfigVersion}.json";
                var snapshot = new ConfigSnapshot(config.ConfigVersion, ConfigFingerprints.Compute(json), json);
                if (!string.Equals(fileName, expectedName, StringComparison.Ordinal))
                {
                    report = report with { IsValid = false, Issues = [.. report.Issues, new ConfigIssue("configVersion", $"file must be named '{expectedName}'.")] };
                }
                else if (!configs.TryAdd(config.ConfigVersion, new Installed(config, snapshot)))
                {
                    report = report with { IsValid = false, Issues = [.. report.Issues, new ConfigIssue("configVersion", "duplicate config version.")] };
                }
            }

            reports.Add(report);
        }

        return reports;
    }

    private ConfigValidationReport Validate(string json, string source, out GameConfig? config)
    {
        config = null;
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, DocumentOptions);
        }
        catch (JsonException ex)
        {
            return new ConfigValidationReport(source, null, false, [new ConfigIssue("$", "is not valid JSON: " + ex.Message)]);
        }

        using (document)
        {
            var root = document.RootElement;
            string? version = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("configVersion", out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;

            var structural = _schema.Validate(root);
            if (structural.Count > 0)
            {
                return new ConfigValidationReport(source, version, false, structural);
            }

            GameConfig parsed;
            try
            {
                parsed = root.Deserialize<GameConfig>(ConfigJson) ?? throw new JsonException("The document is empty.");
            }
            catch (JsonException ex)
            {
                return new ConfigValidationReport(source, version, false, [new ConfigIssue("$", "could not be read: " + ex.Message)]);
            }

            var semantic = GameConfigValidator.Validate(parsed);
            if (semantic.Count == 0)
            {
                config = parsed;
            }

            return new ConfigValidationReport(source, version, semantic.Count == 0, semantic);
        }
    }
}

public sealed class ConfigLoadException(IReadOnlyList<ConfigValidationReport> reports)
    : Exception("Invalid game configuration: " + string.Join("; ", reports.SelectMany(r => r.Issues.Select(i => $"{r.Source} {i.Path} {i.Message}"))))
{
    public IReadOnlyList<ConfigValidationReport> Reports { get; } = reports;
}

internal sealed record Installed(GameConfig Config, ConfigSnapshot Snapshot);

public sealed record LocalGameHostOptions(
    string DataDirectory,
    string ConfigDirectory,
    IClock? Clock = null,
    IIdGenerator? Ids = null,
    byte[]? RandomKey = null,
    Action<string, AtomicWritePhase>? FaultHook = null,
    Action<string>? Diagnostics = null,
    int IdempotencyRetention = 500,
    string? ActiveConfigVersion = null,
    IGameConfigProvider? GameConfigs = null,
    bool DevTools = false,
    PlayerStoreKind Store = PlayerStoreKind.File,
    string? DatabasePath = null);

/// <summary>Composition root shared by the server and the spec runner.</summary>
public sealed class LocalGameHost
{
    public LocalGameHost(LocalGameHostOptions options)
    {
        var writer = new AtomicFileWriter(options.FaultHook);
        var clock = options.Clock ?? new SystemClock();
        Configs = new FileGameConfigProvider(options.ConfigDirectory, options.ActiveConfigVersion);

        // The dev sandbox plays with its own provider; installed configs still back validation.
        GameConfigs = options.GameConfigs ?? Configs;
        FileGameRepository? fileRepository = null;
        IGameRepository store;
        if (options.Store == PlayerStoreKind.Postgres)
        {
            store = new PostgresGameRepository(options.DatabasePath!, options.DataDirectory, options.Diagnostics);
        }
        else if (options.Store == PlayerStoreKind.Sqlite)
        {
            string databasePath = options.DatabasePath ?? Path.Combine(options.DataDirectory, "dominorush.db");
            store = new SqliteGameRepository(databasePath, options.Diagnostics);
        }
        else
        {
            fileRepository = new FileGameRepository(options.DataDirectory, writer, options.Diagnostics);
            store = fileRepository;
        }
        Repository = store;
        FileRepository = fileRepository;
        var layout = store as IStorageLayout ?? throw new InvalidOperationException("The player store must expose a storage layout for the audit ledger.");
        Audit = new AuditLog(layout, clock, options.FaultHook, options.Diagnostics);
        AuditVerifier = new AuditVerifier(Repository, Audit);
        Snapshots = new FileConfigSnapshotStore(options.DataDirectory, Configs, writer);

        // A released version that sequences were stamped with must never change in place.
        Snapshots.VerifyUnchanged(Configs);
        byte[] key = options.RandomKey ?? ServerKeyStore.LoadOrCreate(Path.Combine(options.DataDirectory, "secrets", "rng.key"), writer);

        // Use cases commit through the audit (spec 11.3); a lost player pointer is recovered, not replaced.
        Context = new GameContext(
            new AuditingGameRepository(new LocalPlayerRecovery(Repository, options.DataDirectory, options.Diagnostics), Audit),
            GameConfigs,
            clock,
            new HmacRandomStreamFactory(key),
            options.Ids ?? new CryptoIdGenerator(),
            new GameOptions(options.IdempotencyRetention, options.DevTools),
            Snapshots)
        {
            Seasons = new FileSeasonCatalog(options.ConfigDirectory),
        };

        EnsureLocalPlayer = new EnsureLocalPlayer(Context);
        PlayerDirectory = new FilePlayerDirectory(options.DataDirectory, clock, options.FaultHook);
        EnsurePlayer = new EnsurePlayer(Context, PlayerDirectory);
        GetBootstrapState = new GetBootstrapState(Context);
        PlaceStone = new PlaceStone(Context);
        ToppleSequence = new ToppleSequence(Context);
        GetToppleReplay = new GetToppleReplay(Context);
        UpgradeCapacity = new UpgradeCapacity(Context);
        SetLegacyLoadout = new SetLegacyLoadout(Context);
        ValidateConfig = new ValidateConfig(Configs);
        Economy = new EconomyFeature(Context);
        Battle = new BattleFeature(Context);
        Daily = new DailyFeature(Context);
        MachineEmpire = new MachineEmpireFeature(Context);
        Seasons = new SeasonFeature(Context);
        SideGames = new SideGameFeature(Context);
    }

    public GameContext Context { get; }

    /// <summary>The active store (file or SQLite). Commits go through <see cref="Context"/>.</summary>
    public IGameRepository Repository { get; }

    /// <summary>The file repository in file mode; null for SQLite. Tests and path helpers use it directly.</summary>
    public FileGameRepository? FileRepository { get; }

    /// <summary>Hash-chained ledger of every committed mutation (<c>players/{id}/audit.jsonl</c>).</summary>
    public AuditLog Audit { get; }

    public AuditVerifier AuditVerifier { get; }

    public FileConfigSnapshotStore Snapshots { get; }

    /// <summary>Installed <c>config/game-config.&lt;version&gt;.json</c> files; also the config validator.</summary>
    public FileGameConfigProvider Configs { get; }

    /// <summary>Configurations used for play: <see cref="Configs"/>, or the dev sandbox's own provider.</summary>
    public IGameConfigProvider GameConfigs { get; }

    public EnsureLocalPlayer EnsureLocalPlayer { get; }

    public GetBootstrapState GetBootstrapState { get; }

    public PlaceStone PlaceStone { get; }

    public ToppleSequence ToppleSequence { get; }

    public GetToppleReplay GetToppleReplay { get; }

    /// <summary>POST /api/v1/upgrades/capacity (Phase 4).</summary>
    public UpgradeCapacity UpgradeCapacity { get; }

    /// <summary>PUT /api/v1/legacy-loadout (Phase 4).</summary>
    public SetLegacyLoadout SetLegacyLoadout { get; }

    public ValidateConfig ValidateConfig { get; }

    /// <summary>Identity to player bindings of the shared authentication modes (<c>identities/</c>, ADR-0013).</summary>
    public FilePlayerDirectory PlayerDirectory { get; }

    /// <summary>The player of an authenticated identity, created on first use (dev-users and jwt modes).</summary>
    public EnsurePlayer EnsurePlayer { get; }

    /// <summary>Gem packs and the currency ledger (continuation spec 5).</summary>
    public EconomyFeature Economy { get; }

    /// <summary>Attacks, shields and the timing game (continuation spec 2-4).</summary>
    public BattleFeature Battle { get; }

    /// <summary>Daily gift, login streak and notifications (continuation spec 6, 10).</summary>
    public DailyFeature Daily { get; }

    /// <summary>Domino Machine, Empire and procedural worlds (continuation spec 8, 9).</summary>
    public MachineEmpireFeature MachineEmpire { get; }

    /// <summary>Seasons, quests, reward track and leaderboard (continuation spec 7).</summary>
    public SeasonFeature Seasons { get; }

    /// <summary>Temporary side-game events and the merge board (ADR-0038).</summary>
    public SideGameFeature SideGames { get; }
}


