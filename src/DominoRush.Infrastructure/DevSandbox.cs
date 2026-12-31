using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>Play configuration of the dev sandbox. It is replaced only inside a locked config-and-reset unit of work.</summary>
public sealed class DevConfigProvider(GameConfig initial, string document) : IGameConfigProvider
{
    private Running _current = new(initial, Snapshot(initial, document));

    public GameConfig Active => Volatile.Read(ref _current).Config;

    public IReadOnlyList<string> Versions => [Active.ConfigVersion];

    public GameConfig? Find(string configVersion) =>
        string.Equals(configVersion, Active.ConfigVersion, StringComparison.Ordinal) ? Active : null;

    public ConfigSnapshot SnapshotOf(GameConfig config)
    {
        var current = Volatile.Read(ref _current);
        return ReferenceEquals(current.Config, config)
            ? current.Snapshot
            : throw new ArgumentException("Only the running dev config can be frozen.", nameof(config));
    }

    internal void Replace(GameConfig config, string document) => Volatile.Write(ref _current, new Running(config, Snapshot(config, document)));

    private static ConfigSnapshot Snapshot(GameConfig config, string document) =>
        new(config.ConfigVersion, ConfigFingerprints.Compute(document), document);

    private sealed record Running(GameConfig Config, ConfigSnapshot Snapshot);
}

public static class DevRandom
{
    /// <summary>Seeded streams for simulations: reproducible per seed and unrelated to the server key.</summary>
    public static IRandomStreamFactory ForSeed(long seed) =>
        new HmacRandomStreamFactory(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"domino-rush-dev-simulation|{seed}"))));
}

public sealed record DevConfigCheck(bool IsValid, IReadOnlyList<ConfigIssue> Issues, GameConfig? Config);

public enum DevFileStatus
{
    InSync,
    ChangedOnDisk,
    Missing,
    Unreadable,
}

/// <param name="Json">The file text when it differs from the running config.</param>
public sealed record DevFileState(DevFileStatus Status, string? Json, IReadOnlyList<ConfigIssue> Issues);

/// <summary>
/// Development sandbox behind <c>--dev</c>. It plays with its own config file (<c>configVersion "dev"</c>) in
/// its own data directory, so it never touches the real player or <c>config/game-config.v*.json</c>.
/// Applying a config always resets the sandbox player in the same locked unit of work, and a start with a
/// config that changed since the last start resets it too, so no sequence or turn wallet ever mixes values.
/// </summary>
public sealed class DevSandbox
{
    public const string ConfigVersion = "dev";
    public const string ConfigFileName = "game-config.dev.json";
    public const string MarkerFileName = "dev-config.applied";

    // A local file for people to read and edit, never HTML, so apostrophes stay readable.
    private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly SemaphoreSlim _applyGate = new(1, 1);
    private readonly FileGameConfigProvider _installed;
    private readonly DevConfigProvider _configs;
    private readonly AtomicFileWriter _writer;
    private readonly string _markerPath;
    private volatile string _runningJson;

    private DevSandbox(
        LocalGameHost host,
        FileGameConfigProvider installed,
        DevConfigProvider configs,
        AtomicFileWriter writer,
        string configFile,
        string runningJson,
        string productionJson,
        string dataDirectory)
    {
        Host = host;
        _installed = installed;
        _configs = configs;
        _writer = writer;
        ConfigFile = configFile;
        _runningJson = runningJson;
        ProductionJson = productionJson;
        _markerPath = Path.Combine(Path.GetFullPath(dataDirectory), MarkerFileName);
        Tools = new DevPlayerTools(host.Context);
    }

    public LocalGameHost Host { get; }

    public DevPlayerTools Tools { get; }

    public string PlayerId { get; private set; } = string.Empty;

    public string ConfigFile { get; }

    public GameConfig Running => _configs.Active;

    public string RunningJson => _runningJson;

    public GameConfig Production => _installed.Active;

    /// <summary>The newest installed production config file, as written.</summary>
    public string ProductionJson { get; }

    /// <summary>
    /// Loads (or creates from the newest production config) and validates the dev config, then prepares the
    /// sandbox player. An invalid dev config stops the start, like an invalid installed config does.
    /// </summary>
    public static async Task<DevSandbox> StartAsync(LocalGameHostOptions hostOptions, string configFile, Action<string> log, CancellationToken cancellationToken)
    {
        var installed = new FileGameConfigProvider(hostOptions.ConfigDirectory, hostOptions.ActiveConfigVersion);
        string productionJson = File.ReadAllText(Path.Combine(Path.GetFullPath(hostOptions.ConfigDirectory), $"game-config.{installed.Active.ConfigVersion}.json"));
        var writer = new AtomicFileWriter(hostOptions.FaultHook);
        string path = Path.GetFullPath(configFile);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            writer.WriteAllBytes(path, Encoding.UTF8.GetBytes(FromProduction(productionJson)), keepBackup: false);
            log($"Created the dev config {path} from production config '{installed.Active.ConfigVersion}'.");
        }

        string json = File.ReadAllText(path);
        var check = Check(installed, json, path);
        if (!check.IsValid)
        {
            throw new ConfigLoadException([new ConfigValidationReport(path, ConfigVersion, false, check.Issues)]);
        }

        // The sandbox is a fork of the production config (it keeps its own values), but the core is structural:
        // a dev config still on the legacy sequence while production plays the line hides every new feature.
        string devCore = check.Config!.Core?.Mode ?? CoreRules.Sequence;
        string productionCore = installed.Active.Core?.Mode ?? CoreRules.Sequence;
        if (!string.Equals(devCore, productionCore, StringComparison.OrdinalIgnoreCase))
        {
            log($"The dev config plays the '{devCore}' core while production plays '{productionCore}'. "
                + "Run scripts\\sync-dev-config.ps1 (or reset the config from the /dev panel) so the sandbox mirrors the current game.");
        }

        var configs = new DevConfigProvider(check.Config!, json);
        var host = new LocalGameHost(hostOptions with { GameConfigs = configs, DevTools = true });
        var sandbox = new DevSandbox(host, installed, configs, writer, path, json, productionJson, hostOptions.DataDirectory);
        await sandbox.PreparePlayerAsync(log, cancellationToken);
        return sandbox;
    }

    /// <summary>A production config document re-labelled as the dev version.</summary>
    public static string FromProduction(string productionJson)
    {
        var document = JsonNode.Parse(productionJson)!.AsObject();
        document["configVersion"] = ConfigVersion;
        return document.ToJsonString(PrettyJson);
    }

    public DevConfigCheck Check(string json, string source) => Check(_installed, json, source);

    /// <summary>
    /// Validates, saves and activates a dev config, then resets the sandbox player, under the player lock.
    /// An invalid document or a stale revision changes nothing, neither the file nor the player.
    /// </summary>
    public Task<GameResult<DevPlayerView>> ApplyAsync(string json, long expectedRevision, CancellationToken cancellationToken) =>
        ApplyAsync(json, expectedRevision, PlayerId, cancellationToken);

    /// <summary>
    /// As above for the player of the requesting dev user (<c>--auth dev-users</c>, ADR-0013): that player is reset with
    /// the new values in the same locked unit of work; other dev users keep their state, and sequences they already started
    /// keep playing the config snapshot they were stamped with.
    /// </summary>
    public async Task<GameResult<DevPlayerView>> ApplyAsync(string json, long expectedRevision, string playerId, CancellationToken cancellationToken)
    {
        var check = Check(json, "request");
        if (!check.IsValid)
        {
            return InvalidConfig(check.Issues);
        }

        string text = JsonNode.Parse(json)!.ToJsonString(PrettyJson);
        await _applyGate.WaitAsync(cancellationToken);
        try
        {
            var result = await Tools.InstallConfigAndResetAsync(playerId, expectedRevision, () =>
            {
                _writer.WriteAllBytes(ConfigFile, Encoding.UTF8.GetBytes(text), keepBackup: true);
                _configs.Replace(check.Config!, text);
                _runningJson = text;
            }, cancellationToken);

            if (result.IsSuccess)
            {
                WriteMarker(ConfigFingerprints.Compute(text));
            }

            return result;
        }
        finally
        {
            _applyGate.Release();
        }
    }

    /// <summary>Reports whether the dev config file was edited on disk since it was loaded or applied.</summary>
    public DevFileState ReadFileState()
    {
        string text;
        try
        {
            if (!File.Exists(ConfigFile))
            {
                return new DevFileState(DevFileStatus.Missing, null, []);
            }

            text = File.ReadAllText(ConfigFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new DevFileState(DevFileStatus.Unreadable, null, [new ConfigIssue("$", "the dev config file could not be read right now.")]);
        }

        return string.Equals(text, _runningJson, StringComparison.Ordinal)
            ? new DevFileState(DevFileStatus.InSync, null, [])
            : new DevFileState(DevFileStatus.ChangedOnDisk, text, Check(text, ConfigFile).Issues);
    }

    public static GameError InvalidConfig(IReadOnlyList<ConfigIssue> issues) =>
        new(GameErrorCode.ValidationFailed, "The dev config is invalid; nothing was changed.", new Dictionary<string, object?> { ["issues"] = issues });

    private static DevConfigCheck Check(FileGameConfigProvider validator, string json, string source)
    {
        var report = validator.ValidateDocument(json, source, out var config);
        var issues = new List<ConfigIssue>(report.Issues);
        if (report.ConfigVersion is { } version && !string.Equals(version, ConfigVersion, StringComparison.Ordinal))
        {
            issues.Add(new ConfigIssue("configVersion", $"must be '{ConfigVersion}' in the dev sandbox."));
        }

        bool isValid = report.IsValid && config is not null && issues.Count == report.Issues.Count;
        return new DevConfigCheck(isValid, issues, isValid ? config : null);
    }

    private async Task PreparePlayerAsync(Action<string> log, CancellationToken cancellationToken)
    {
        var repository = Host.Repository;
        string? existingId = await repository.GetLocalPlayerIdAsync(cancellationToken);
        bool hadPlayer = existingId is not null && await repository.LoadAsync(existingId, cancellationToken) is not null;
        PlayerId = await Host.EnsureLocalPlayer.ExecuteAsync(cancellationToken);

        string fingerprint = ConfigFingerprints.Compute(_runningJson);
        if (string.Equals(ReadMarker(), fingerprint, StringComparison.Ordinal))
        {
            return;
        }

        // The stored player was built with other values (turn wallet, sequence): start it over.
        if (hadPlayer)
        {
            var reset = await Tools.ResetAsync(PlayerId, expectedRevision: null, cancellationToken);
            if (!reset.IsSuccess)
            {
                throw new InvalidOperationException("The dev sandbox player could not be reset: " + reset.Error.Message);
            }

            log("The dev config changed since the last start, so the dev sandbox player was reset.");
        }

        WriteMarker(fingerprint);
    }

    private string? ReadMarker() => File.Exists(_markerPath) ? File.ReadAllText(_markerPath).Trim() : null;

    private void WriteMarker(string fingerprint) => _writer.WriteAllBytes(_markerPath, Encoding.UTF8.GetBytes(fingerprint), keepBackup: false);
}
