using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DominoRush.SpecRunner;

/// <summary>
/// CTR-10: the generated client is the seam for the Unity 2.0 client (D6 keeps the web client frozen).
/// It must agree with the frozen OpenAPI contract and the mapped route set, with no network and no Node
/// process here; the generator itself is checked by `node tools/client/generate-client.mjs --check`.
/// </summary>
internal static class ClientContractSpecs
{
    private static readonly Regex OperationIdPattern =
        new(@"^      operationId:\s*(\S+)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    [Spec("CTR-10", "The generated client matches the frozen OpenAPI route set: every operationId, method and path agrees and no route is hand-added")]
    public static void GeneratedClientMatchesFrozenContract()
    {
        var frozen = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string raw in File.ReadAllLines(Path.Combine(RepoPaths.Root, "contracts", "api-routes.txt")))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
            {
                continue;
            }

            frozen.Add(line);
        }

        Check.True(frozen.Count > 0, "contracts/api-routes.txt lists no routes");

        var manifest = JsonNode.Parse(
            File.ReadAllText(Path.Combine(RepoPaths.Root, "tools", "client", "generated", "client-manifest.json")))!.AsObject();
        Check.Equal("contracts/api.openapi.yaml", manifest["generatedFrom"]!.GetValue<string>(), "the manifest names the frozen contract");
        Check.False(string.IsNullOrWhiteSpace(manifest["openapiVersion"]?.GetValue<string>()), "the manifest records the OpenAPI version");

        var generated = new SortedSet<string>(StringComparer.Ordinal);
        var operationIds = new List<string>();
        foreach (JsonNode? node in manifest["routes"]!.AsArray())
        {
            var route = node!.AsObject();
            string method = route["method"]!.GetValue<string>();
            string path = route["path"]!.GetValue<string>();
            operationIds.Add(route["operationId"]!.GetValue<string>());
            Check.True(generated.Add(method + " " + path), $"the manifest repeats {method} {path}");
        }

        Check.Equal(frozen.Count, generated.Count, "the manifest route count matches contracts/api-routes.txt");
        Check.True(
            frozen.SetEquals(generated),
            "the manifest route set matches contracts/api-routes.txt: " + Describe(frozen, generated));

        string contract = File.ReadAllText(Path.Combine(RepoPaths.Root, "contracts", "api.openapi.yaml"));
        var contractIds = OperationIdPattern.Matches(contract).Select(m => m.Groups[1].Value).ToList();
        Check.Equal(operationIds.Count, contractIds.Count, "the OpenAPI operationId count equals the manifest route count");
        Check.True(
            new HashSet<string>(contractIds, StringComparer.Ordinal).SetEquals(operationIds),
            "the OpenAPI operations match the manifest operations");

        string client = File.ReadAllText(Path.Combine(RepoPaths.Root, "tools", "client", "generated", "domino-client.js"));
        foreach (string operationId in operationIds)
        {
            Check.True(
                Regex.IsMatch(client, @"(?<![\w$])" + Regex.Escape(operationId) + @"\s*\(", RegexOptions.CultureInvariant),
                $"domino-client.js defines a {operationId} method");
        }

        Check.True(
            Regex.IsMatch(client, @"^export class DominoClient\b", RegexOptions.Multiline | RegexOptions.CultureInvariant),
            "domino-client.js exports DominoClient");
        Check.True(
            Regex.IsMatch(client, @"^export class DominoApiError\b", RegexOptions.Multiline | RegexOptions.CultureInvariant),
            "domino-client.js exports DominoApiError");
        Check.False(client.Contains("http://", StringComparison.Ordinal), "domino-client.js carries no scheme URL literal");
        Check.False(client.Contains("https://", StringComparison.Ordinal), "domino-client.js carries no scheme URL literal");
    }

    private static string Describe(IEnumerable<string> expected, IEnumerable<string> actual)
    {
        var missing = expected.Except(actual, StringComparer.Ordinal).ToList();
        var handAdded = actual.Except(expected, StringComparer.Ordinal).ToList();
        return $"missing [{string.Join(", ", missing)}], hand-added [{string.Join(", ", handAdded)}]";
    }
}
