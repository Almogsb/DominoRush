using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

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

        // Build/topple levels are versioned content beside the economy config; a corrupt level refuses the start.
        BuildLevels = new FileBuildLevelCatalog(options.ConfigDirectory);
        BuildRewards = FileBuildRewardTrack.Load(options.ConfigDirectory);
        BuildAudit = new FileBuildAudit(options.DataDirectory, clock);
        BuildEconomyAudit = new FileBuildEconomyAudit(options.DataDirectory, clock);
        IBuildStore buildStore = options.Store switch
        {
            PlayerStoreKind.Sqlite => new SqliteBuildStore(options.DatabasePath ?? Path.Combine(options.DataDirectory, "dominorush.db")),
            PlayerStoreKind.Postgres => new PostgresBuildStore(options.DatabasePath!),
            _ => new FileBuildStore(options.DataDirectory, writer),
        };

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
            Analytics = new FileAnalyticsSink(options.DataDirectory),
            BuildLevels = BuildLevels,
            BuildRewards = BuildRewards,
            BuildStore = buildStore,
            BuildAudit = BuildAudit,
            BuildEconomyAudit = BuildEconomyAudit,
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
        StartStoke = new StartStoke(Context);
        ResolveStoke = new ResolveStoke(Context);
        SelectBlueprint = new SelectBlueprint(Context);
        GetPrivacy = new GetPrivacy(Context);
        SetConsent = new SetConsent(Context);
        IngestEvents = new IngestEvents(Context);
        ValidateConfig = new ValidateConfig(Configs);
        Economy = new EconomyFeature(Context);
        Battle = new BattleFeature(Context);
        Daily = new DailyFeature(Context);
        MachineEmpire = new MachineEmpireFeature(Context);
        Seasons = new SeasonFeature(Context);
        SideGames = new SideGameFeature(Context);
        Line = new LineFeature(Context);
        Tower = new TowerFeature(Context);
        Build = new BuildFeature(Context);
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

    /// <summary>Installed <c>config/game-config.<version>.json</c> files; also the config validator.</summary>
    public FileGameConfigProvider Configs { get; }

    /// <summary>Configurations used for play: <see cref="Configs"/>, or the dev sandbox's own provider.</summary>
    public IGameConfigProvider GameConfigs { get; }

    /// <summary>Installed build/topple levels beside the economy config (ADR-0043); linted at start-up.</summary>
    public FileBuildLevelCatalog BuildLevels { get; }

    /// <summary>The star-chest track; empty when no rewards file is installed.</summary>
    public BuildRewardTrack BuildRewards { get; }

    public EnsureLocalPlayer EnsureLocalPlayer { get; }

    public GetBootstrapState GetBootstrapState { get; }

    public PlaceStone PlaceStone { get; }

    public ToppleSequence ToppleSequence { get; }

    public GetToppleReplay GetToppleReplay { get; }

    /// <summary>POST /api/v1/upgrades/capacity (Phase 4).</summary>
    public UpgradeCapacity UpgradeCapacity { get; }

    public StartStoke StartStoke { get; }

    public ResolveStoke ResolveStoke { get; }

    public SelectBlueprint SelectBlueprint { get; }

    public GetPrivacy GetPrivacy { get; }

    public SetConsent SetConsent { get; }

    public IngestEvents IngestEvents { get; }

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

    /// <summary>Domino Rush 2.0: the endless line and its one STRIKE intent.</summary>
    public LineFeature Line { get; }

    /// <summary>Domino Rush 2.0: the owner's tower actions.</summary>
    public TowerFeature Tower { get; }

    /// <summary>Domino Rush 2.0: server-owned build sessions, the topple commit, replay and stars.</summary>
    public BuildFeature Build { get; }

    /// <summary>The server-only build ledger (ADR-0043); the economy audit is separate.</summary>
    public FileBuildAudit BuildAudit { get; }

    /// <summary>The server-only build crown ledger: every build crown movement, hash-chained per player.</summary>
    public FileBuildEconomyAudit BuildEconomyAudit { get; }
}
