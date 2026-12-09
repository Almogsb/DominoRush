using System.Text.Json;
using System.Text.Json.Serialization;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// The monthly adventures installed as <c>config/seasons/&lt;id&gt;.json</c> (continuation spec 7, ADR-0017). Every file is
/// read strictly (no unknown or missing members, no comments) and validated at start-up; one invalid file refuses the
/// start with a clear message. No folder or no files means no season.
/// </summary>
public sealed class FileSeasonCatalog : ISeasonCatalog
{
    public const string DirectoryName = "seasons";

    private static readonly JsonSerializerOptions SeasonJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 16,
    };

    private readonly IReadOnlyList<SeasonDefinition> _seasons;

    public FileSeasonCatalog(string configDirectory)
    {
        Directory = Path.Combine(Path.GetFullPath(configDirectory), DirectoryName);
        var reports = Load(Directory, out var seasons);
        var failures = reports.Where(r => !r.IsValid).ToList();
        if (failures.Count > 0)
        {
            throw new ConfigLoadException(failures);
        }

        _seasons = seasons;
    }

    public string Directory { get; }

    /// <summary>Installed seasons in start order.</summary>
    public IReadOnlyList<SeasonDefinition> All => _seasons;

    public SeasonDefinition? Current(DateTimeOffset now) => _seasons.FirstOrDefault(s => s.IsRunning(now));

    public SeasonDefinition? Find(string seasonId) => _seasons.FirstOrDefault(s => string.Equals(s.Id, seasonId, StringComparison.Ordinal));

    /// <summary>Validates every season file of <paramref name="directory"/>; <paramref name="seasons"/> holds the valid ones in start order.</summary>
    public static IReadOnlyList<ConfigValidationReport> Load(string directory, out IReadOnlyList<SeasonDefinition> seasons)
    {
        var reports = new List<ConfigValidationReport>();
        var loaded = new List<SeasonDefinition>();
        if (System.IO.Directory.Exists(directory))
        {
            foreach (string file in System.IO.Directory.GetFiles(directory, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                string source = DirectoryName + "/" + Path.GetFileName(file);
                var report = Parse(File.ReadAllText(file), source, out var season);
                if (season is not null && !string.Equals(Path.GetFileName(file), season.Id + ".json", StringComparison.Ordinal))
                {
                    report = report with { IsValid = false, Issues = [.. report.Issues, new ConfigIssue("id", $"file must be named '{season.Id}.json'.")] };
                    season = null;
                }

                if (season is not null)
                {
                    loaded.Add(season);
                }

                reports.Add(report);
            }
        }

        var catalogIssues = GameConfigValidator.ValidateSeasonCatalog(loaded);
        if (catalogIssues.Count > 0)
        {
            reports.Add(new ConfigValidationReport(DirectoryName, null, false, catalogIssues));
        }

        seasons = loaded.OrderBy(s => s.StartsAt).ToList();
        return reports;
    }

    public static ConfigValidationReport Parse(string json, string source, out SeasonDefinition? season)
    {
        season = null;
        SeasonDefinition? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<SeasonDefinition>(json, SeasonJson);
        }
        catch (JsonException ex)
        {
            return new ConfigValidationReport(source, null, false, [new ConfigIssue("$", "could not be read: " + ex.Message)]);
        }

        if (parsed is null)
        {
            return new ConfigValidationReport(source, null, false, [new ConfigIssue("$", "is empty.")]);
        }

        var issues = GameConfigValidator.ValidateSeasonDefinition(parsed);
        if (issues.Count == 0)
        {
            season = parsed;
        }

        return new ConfigValidationReport(source, parsed.Id, issues.Count == 0, issues);
    }
}
