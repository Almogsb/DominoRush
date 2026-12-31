using System.Globalization;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

internal static class ConfigEdit
{
    public static JsonObject Stone(JsonObject config, string id) =>
        config["stones"]!.AsArray().Select(n => n!.AsObject()).Single(s => s["id"]!.GetValue<string>() == id);

    public static JsonObject FirstOutcome(JsonObject config) =>
        config["mysteryPools"]![0]!["outcomes"]![0]!.AsObject();

    /// <summary>Turns <paramref name="config"/> (the v1 document a <see cref="TestWorld"/> starts from) into the shipped v2 document.</summary>
    public static void UseV2(JsonObject config) => Use(config, "v2");

    /// <summary>Turns <paramref name="config"/> into the shipped v3 document (reaction stones).</summary>
    public static void UseV3(JsonObject config) => Use(config, "v3");

    /// <summary>Turns <paramref name="config"/> into the shipped v4 document (progression, Legacy, Freeze and Magnet stones).</summary>
    public static void UseV4(JsonObject config) => Use(config, "v4");

    /// <summary>Turns <paramref name="config"/> into the shipped v5 document (ATTACK and SHIELD stones, economy, battles and the continuation spec sections).</summary>
    public static void UseV5(JsonObject config) => Use(config, "v5");

    /// <summary>Turns <paramref name="config"/> into the shipped v6 document (level-up rewards, stone tiers, longer Machine tracks).</summary>
    public static void UseV6(JsonObject config) => Use(config, "v6");

    /// <summary>Turns <paramref name="config"/> into the shipped v7 document (unbounded turn capacity).</summary>
    public static void UseV7(JsonObject config) => Use(config, "v7");

    /// <summary>Turns <paramref name="config"/> into the shipped v8 document (events empty).</summary>
    public static void UseV8(JsonObject config) => Use(config, "v8");

    /// <summary>Turns <paramref name="config"/> into the shipped v9 document (Splitter stone disabled).</summary>
    public static void UseV9(JsonObject config) => Use(config, "v9");

    /// <summary>Turns <paramref name="config"/> into the shipped v10 document (10,000-stone safety bound).</summary>
    public static void UseV10(JsonObject config) => Use(config, "v10");

    /// <summary>Turns <paramref name="config"/> into the shipped v11 document (Side Games: Merge Island).</summary>
    public static void UseV11(JsonObject config) => Use(config, "v11");

    /// <summary>Turns <paramref name="config"/> into the shipped v14 document (one item per spark).</summary>
    public static void UseV14(JsonObject config) => Use(config, "v14");

    /// <summary>Turns <paramref name="config"/> into the shipped v15 document (the endless line core).</summary>
    public static void UseV15(JsonObject config) => Use(config, "v15");

    /// <summary>Turns <paramref name="config"/> into the shipped v16 document (line bets and the Echo, Bomb and Skip stones).</summary>
    public static void UseV16(JsonObject config) => Use(config, "v16");

    /// <summary>Turns <paramref name="config"/> into the shipped v17 document (v16 plus the growing bet ladder).</summary>
    public static void UseV17(JsonObject config) => Use(config, "v17");
    public static void UseV18(JsonObject config) => Use(config, "v18");

    private static void Use(JsonObject config, string version)
    {
        var shipped = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, $"game-config.{version}.json")))!.AsObject();
        config.Clear();
        foreach (var (key, value) in shipped.ToList())
        {
            shipped.Remove(key);
            config[key] = value;
        }
    }
}

internal static class ConfigCases
{
    private static readonly Lazy<FileGameConfigProvider> Provider = new(() => new FileGameConfigProvider(RepoPaths.ConfigDirectory));

    public static FileGameConfigProvider Repo => Provider.Value;

    public static GameConfig Shipped => Repo.Active;

    public static ConfigValidationReport Validate(Action<JsonObject> mutate)
    {
        var config = SpecJson.LoadRepoConfig();
        mutate(config);
        return Repo.ValidateDocument(config.ToJsonString(), "spec");
    }

    public static void ExpectIssue(ConfigValidationReport report, string pathFragment, string what, string? messageFragment = null)
    {
        Check.False(report.IsValid, $"{what}: the config should be invalid");
        bool found = report.Issues.Any(i =>
            i.Path.Contains(pathFragment, StringComparison.Ordinal)
            && (messageFragment is null || i.Message.Contains(messageFragment, StringComparison.Ordinal)));
        Check.True(found, $"{what}: expected an issue at '{pathFragment}'{(messageFragment is null ? string.Empty : $" containing '{messageFragment}'")} but got: {Format(report.Issues)}");
    }

    public static void ExpectSemanticIssue(IReadOnlyList<ConfigIssue> issues, string path, string what, string? messageFragment = null)
    {
        bool found = issues.Any(i => i.Path == path && (messageFragment is null || i.Message.Contains(messageFragment, StringComparison.Ordinal)));
        Check.True(found, $"{what}: expected a semantic issue at '{path}' but got: {Format(issues)}");
    }

    public static string Format(IEnumerable<ConfigIssue> issues) => string.Join("; ", issues.Select(i => $"{i.Path} {i.Message}"));
}

/// <summary>Builds domain inputs directly, for specs that exercise pure resolution without I/O.</summary>
internal static class SpecData
{
    public const string PlayerId = "player_spec";

    public static PlacedStone Stone(GameConfig config, string definitionId, string sequenceId, int position)
    {
        var definition = config.FindStone(definitionId) ?? throw new ArgumentException($"Unknown stone {definitionId}.");

        // Like PLACE, every stone whose outcome is drawn at TOPPLE (Mystery and Legacy) carries a hidden token.
        bool hidden = definition.MysteryPoolId is not null || definition.AbilityId == KnownAbilities.LegacyDrop;
        return new PlacedStone(
            PlaceRules.StoneInstanceId(sequenceId, position),
            definition.Id,
            position,
            TestWorld.Epoch,
            string.Create(CultureInfo.InvariantCulture, $"cmd-{position:D4}"),
            PlaceRules.RandomContextId(PlayerId, sequenceId, position),
            new StoneAttributes(definition.AbilityId, definition.Rarity, definition.VisualToken, definition.MysteryPoolId is not null, definition.BaseRewards, definition.MysteryPoolId),
            hidden ? string.Create(CultureInfo.InvariantCulture, $"token{sequenceId}{position:D4}") : null);
    }

    public static ToppleSnapshot Snapshot(GameConfig config, IEnumerable<string> definitionIds, string sequenceId = "seq_spec")
    {
        var stones = definitionIds.Select((id, index) => Stone(config, id, sequenceId, index)).ToList();
        return new ToppleSnapshot(PlayerId, 1, new ActiveSequence(sequenceId, TestWorld.Epoch, SequenceStatus.Building, config.ConfigVersion, stones));
    }

    /// <summary>Gold-heavy mix with Gems and Mystery stones at fixed positions.</summary>
    public static IEnumerable<string> Mixed(int count) =>
        Enumerable.Range(0, count).Select(i => (i % 10) switch
        {
            0 or 5 => "Mystery",
            3 or 7 => "Gem",
            _ => "Gold",
        });
}
