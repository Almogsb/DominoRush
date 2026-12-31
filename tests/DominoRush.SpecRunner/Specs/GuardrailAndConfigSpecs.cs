using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

internal static class GuardrailSpecs
{
    [Spec("DOM-01", "Domain has no references and no I/O, clock or random globals")]
    public static void DomainIsPure()
    {
        string domain = Path.Combine(RepoPaths.Root, "src", "DominoRush.Domain");
        string project = File.ReadAllText(Path.Combine(domain, "DominoRush.Domain.csproj"));
        foreach (string forbidden in new[] { "<ProjectReference", "<PackageReference", "<FrameworkReference", "<Reference " })
        {
            Check.False(project.Contains(forbidden, StringComparison.Ordinal), $"Domain project must not contain {forbidden}.");
        }

        var rules = new (string Pattern, string Reason)[]
        {
            (@"\bSystem\.IO\b", "file I/O"),
            (@"\bFile\.", "file I/O"),
            (@"\bDirectory\.", "file I/O"),
            (@"\bDateTime(Offset)?\.(Utc)?Now\b", "the wall clock"),
            (@"\bnew\s+Random\b|\bRandom\.Shared\b", "System.Random"),
            (@"\bRandomNumberGenerator\b", "a global CSPRNG"),
            (@"\bGuid\.NewGuid\b", "random ids"),
            (@"\bEnvironment\.TickCount|\bStopwatch\b", "a timer"),
            (@"\bHttpClient\b|\bSystem\.Net\b", "the network"),
            (@"\bConsole\.", "console I/O"),
        };

        var violations = new List<string>();
        string separator = Path.DirectorySeparatorChar.ToString();
        var files = Directory.EnumerateFiles(domain, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(separator + "obj" + separator, StringComparison.Ordinal) && !f.Contains(separator + "bin" + separator, StringComparison.Ordinal));
        foreach (string file in files)
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (var (pattern, reason) in rules)
                {
                    if (Regex.IsMatch(lines[i], pattern))
                    {
                        violations.Add($"{Path.GetRelativePath(RepoPaths.Root, file)}:{i + 1} uses {reason}");
                    }
                }
            }
        }

        Check.Empty(violations, "Domain purity violations");
    }
}

internal static class ConfigSpecs
{
    [Spec("CFG-01", "Installed game configs (v1 to v18) pass schema and semantic validation; the newest is active")]
    public static void ShippedConfigIsValid()
    {
        var reports = ConfigCases.Repo.ValidateInstalled();
        Check.True(reports.Count >= 18, "v1 to v17 stay installed next to v18");
        foreach (var report in reports)
        {
            Check.True(report.IsValid, $"{report.Source}: {ConfigCases.Format(report.Issues)}");
        }

        Check.True(new[] { "v1", "v2", "v3", "v4", "v5" }.All(v => ConfigCases.Repo.Find(v) is not null), "older versions stay installed for their sequences and replays");
        Check.Equal("v18", ConfigCases.Shipped.ConfigVersion, "active config version");
        Check.Equal("line", ConfigCases.Shipped.Core?.Mode, "v18 plays the endless line");
        Check.Equal(10_000, ConfigCases.Shipped.Sequence?.MaxTechnicalLength ?? 0, "v18 keeps the per-run safety bound");
        Check.Equal("merge-lab", ConfigCases.Repo.Find("v11")?.SideGames?.Games.Single().Id, "v11 installs the first side game");
        Check.Equal(1, ConfigCases.Repo.Find("v14")?.SideGames?.Games.Single().Merge?.SpawnPerAction, "v14 spends one spark for one item");
        Check.Equal(2000, ConfigCases.Shipped.Stoke?.BarMilliseconds, "v13 installs the Stoke bar");
        Check.Equal(3, ConfigCases.Shipped.Blueprints?.OfferCount, "v13 installs the Blueprint offers");
        Check.Empty(GameConfigValidator.Validate(ConfigCases.Shipped).Select(i => i.Path + " " + i.Message), "semantic issues");
    }

    [Spec("CFG-02", "Schema rejects missing required properties, unknown properties and unsupported keywords")]
    public static void SchemaRejectsMissingAndUnknown()
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, FileGameConfigProvider.SchemaFileName)))!.AsObject();
        foreach (string name in schema["required"]!.AsArray().Select(n => n!.GetValue<string>()))
        {
            ConfigCases.ExpectIssue(ConfigCases.Validate(c => c.Remove(name)), "$." + name, $"root without '{name}'", "is required");
        }

        foreach (string name in schema["$defs"]!["stone"]!["required"]!.AsArray().Select(n => n!.GetValue<string>()))
        {
            ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.Stone(c, "Gold").Remove(name)), "$.stones[0]." + name, $"stone without '{name}'", "is required");
        }

        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["unexpected"] = 1), "$.unexpected", "unknown root property", "not an allowed property");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.Stone(c, "Gem")["reward"] = 5), "$.stones[1].reward", "unknown stone property", "not an allowed property");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["turns"]!["startingCapacity"] = "thirty"), "$.turns.startingCapacity", "wrong type", "must be of type");

        using var unsupported = JsonDocument.Parse("""{ "type": "object", "oneOf": [] }""");
        using var empty = JsonDocument.Parse("{}");
        var issues = new JsonSchemaSubsetValidator(unsupported.RootElement).Validate(empty.RootElement);
        Check.True(issues.Any(i => i.Message.Contains("'oneOf' is not supported", StringComparison.Ordinal)), "unsupported keywords are reported");

        using var remote = JsonDocument.Parse("""{ "$ref": "other-schema.json#/x" }""");
        issues = new JsonSchemaSubsetValidator(remote.RootElement).Validate(empty.RootElement);
        Check.True(issues.Any(i => i.Message.Contains("local", StringComparison.Ordinal)), "non-local references are refused");
    }

    [Spec("CFG-03", "Stone weights and reward amounts must be positive")]
    public static void WeightsAndAmountsPositive()
    {
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.Stone(c, "Gold")["weight"] = 0), "$.stones[0].weight", "zero weight");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.Stone(c, "Gold")["weight"] = -3), "$.stones[0].weight", "negative weight");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.Stone(c, "Gold")["baseRewards"]![0]!["amount"] = 0), "$.stones[0].baseRewards[0].amount", "zero reward");

        var shipped = ConfigCases.Shipped;
        var issues = GameConfigValidator.Validate(shipped with
        {
            Stones = [shipped.Stones[0] with { Weight = 0, BaseRewards = [new RewardAmount("Coins", 0)] }, .. shipped.Stones.Skip(1)],
        });
        ConfigCases.ExpectSemanticIssue(issues, "stones[0].weight", "semantic weight check");
        ConfigCases.ExpectSemanticIssue(issues, "stones[0].baseRewards[0].amount", "semantic amount check");
    }

    [Spec("CFG-04", "Ability references must exist; enabled stones need an implemented ability")]
    public static void AbilityReferences()
    {
        var shipped = ConfigCases.Shipped;
        var unknown = GameConfigValidator.Validate(shipped with { Stones = [shipped.Stones[0] with { AbilityId = "Teleport" }, .. shipped.Stones.Skip(1)] });
        ConfigCases.ExpectSemanticIssue(unknown, "stones[0].abilityId", "unknown ability", "unknown ability");

        // A branching stone is still future-only; its ability is not implemented by this build.
        var branchStone = new StoneDefinition("BranchStone", "Branch Stone", "Rare", 5, 1, "SplitterBranch", "stone-splitter", true, [], null);
        var withAbility = shipped with { Abilities = [.. shipped.Abilities, new AbilityDefinition("SplitterBranch", "Future branching")] };
        var enabled = GameConfigValidator.Validate(withAbility with { Stones = [.. shipped.Stones, branchStone] });
        ConfigCases.ExpectSemanticIssue(enabled, $"stones[{shipped.Stones.Count}].abilityId", "enabled unimplemented ability", "not implemented");

        var disabledConfig = withAbility with { Stones = [.. shipped.Stones, branchStone with { Enabled = false }] };
        Check.Empty(GameConfigValidator.Validate(disabledConfig).Select(i => i.Path + " " + i.Message), "a disabled future stone is allowed");
        Check.False(PlaceRules.EligibleStones(disabledConfig, 1).Any(s => s.Id == "BranchStone"), "a disabled stone is never drawn");

        ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.Stone(c, "Gold")["abilityId"] = "Teleport"), "stones[0].abilityId", "document with unknown ability");
    }

    [Spec("CFG-05", "Unlock levels are at least 1 and a stone is available at the starting level")]
    public static void UnlockLevels()
    {
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.Stone(c, "Gold")["unlockLevel"] = 0), "$.stones[0].unlockLevel", "unlock level 0");
        var shipped = ConfigCases.Shipped;
        var allLocked = GameConfigValidator.Validate(shipped with { Stones = shipped.Stones.Select(s => s with { UnlockLevel = 2 }).ToList() });
        ConfigCases.ExpectSemanticIssue(allLocked, "stones", "nothing unlocked at level 1", "unlocked at the starting level");
    }

    [Spec("CFG-06", "Duplicate ids are rejected")]
    public static void DuplicateIds()
    {
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["stones"]!.AsArray().Add(ConfigEdit.Stone(c, "Gold").DeepClone())), "stones[3]", "duplicate stone", "duplicate id");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["rewardTypes"]!.AsArray().Add(JsonNode.Parse("""{ "id": "coins", "displayName": "Coins again" }"""))), "rewardTypes[2]", "duplicate reward type (case-insensitive)", "duplicate id");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["mysteryPools"]!.AsArray().Add(c["mysteryPools"]![0]!.DeepClone())), "mysteryPools[1]", "duplicate pool", "duplicate id");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["mysteryPools"]![0]!["outcomes"]!.AsArray().Add(ConfigEdit.FirstOutcome(c).DeepClone())), "mysteryPools[0].outcomes[2]", "duplicate outcome", "duplicate id");
    }

    [Spec("CFG-07", "Caps are positive and can never cut guaranteed rewards")]
    public static void Caps()
    {
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["caps"]!["maxRewardEvents"] = 100), "caps.maxRewardEvents", "reward cap below 500 stones", "never cut guaranteed rewards");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["caps"]!["maxAbilityExecutions"] = 10), "caps.maxAbilityExecutions", "execution cap below 500 stones");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["caps"]!["maxActivationDepth"] = 0), "caps.maxActivationDepth", "zero depth");
        var issues = GameConfigValidator.Validate(ConfigCases.Shipped with { Caps = new SafetyCaps(0, 0, 0) });
        ConfigCases.ExpectSemanticIssue(issues, "caps.maxActivationDepth", "semantic depth");
        ConfigCases.ExpectSemanticIssue(issues, "caps.maxAbilityExecutions", "semantic executions");
        ConfigCases.ExpectSemanticIssue(issues, "caps.maxRewardEvents", "semantic reward events");
    }

    [Spec("CFG-08", "PLACE must cost exactly 1 turn and TOPPLE must be free")]
    public static void HardTurnRules()
    {
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["turns"]!["placeCost"] = 2), "turns.placeCost", "PLACE cost 2");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["turns"]!["toppleCost"] = 1), "turns.toppleCost", "TOPPLE cost 1");
        var shipped = ConfigCases.Shipped;
        var issues = GameConfigValidator.Validate(shipped with { Turns = shipped.Turns with { PlaceCost = 2, ToppleCost = 1 } });
        ConfigCases.ExpectSemanticIssue(issues, "turns.placeCost", "semantic PLACE cost", "exactly one turn");
        ConfigCases.ExpectSemanticIssue(issues, "turns.toppleCost", "semantic TOPPLE cost", "free");
    }

    [Spec("MYS-05", "Config validation rejects zero, negative, inverted or empty Mystery outcomes")]
    public static void MysteryPositivityValidated()
    {
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.FirstOutcome(c)["minimumValue"] = 0), "outcomes[0].minimumValue", "zero minimum");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.FirstOutcome(c)["minimumValue"] = -5), "outcomes[0].minimumValue", "negative minimum");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => { ConfigEdit.FirstOutcome(c)["minimumValue"] = 10; ConfigEdit.FirstOutcome(c)["maximumValue"] = 5; }), "outcomes[0].maximumValue", "inverted range");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => c["mysteryPools"]![0]!["outcomes"] = new JsonArray()), "mysteryPools[0].outcomes", "empty pool");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.FirstOutcome(c)["rewardType"] = "Charge"), "outcomes[0].rewardType", "reward type outside the allowlist", "unknown reward type");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => ConfigEdit.FirstOutcome(c)["weight"] = 0), "outcomes[0].weight", "zero weight");

        var shipped = ConfigCases.Shipped;
        var pool = shipped.MysteryPools[0];
        var zero = GameConfigValidator.Validate(shipped with { MysteryPools = [pool with { Outcomes = [pool.Outcomes[0] with { MinimumValue = 0 }, .. pool.Outcomes.Skip(1)] }] });
        ConfigCases.ExpectSemanticIssue(zero, "mysteryPools[0].outcomes[0].minimumValue", "semantic zero minimum", "strictly positive");
        var empty = GameConfigValidator.Validate(shipped with { MysteryPools = [pool with { Outcomes = [] }] });
        ConfigCases.ExpectSemanticIssue(empty, "mysteryPools[0].outcomes", "semantic empty pool", "must not be empty");
    }
}
