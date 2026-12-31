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

