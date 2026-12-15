using System.Text.Json.Nodes;
using DominoRush.Server.Http;

namespace DominoRush.SpecRunner;

/// <summary>
/// MON-01: local observability with bounded labels and a latency histogram. The snapshot carries the two
/// local SLOs and never request data, identities or bodies; the endpoint is loopback-only unless an
/// operator token is configured, and it is never cached.
/// </summary>
internal static class MetricsSpecs
{
    private static async Task<(int Status, string Body, Dictionary<string, string> Headers)> SendAsync(
        TestServer server,
        string path,
        string? bearer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (bearer is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearer);
        }

        using var response = await server.Client.SendAsync(request);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in response.Headers.Concat(response.Content.Headers))
        {
            headers[header.Key] = string.Join(", ", header.Value);
        }

        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(), headers);
    }

    [Spec("MON-01", "Request metrics: bounded route labels, a Prometheus histogram, an SLO snapshot, no request data, and a loopback- or token-gated endpoint that is not cached")]
    public static async Task LocalMetrics()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        var boot = await SendAsync(server, "/api/v1/bootstrap");
        Check.Equal(200, boot.Status, "bootstrap");
        var missing = await SendAsync(server, "/api/v1/does-not-exist");
        Check.Equal(404, missing.Status, "a 404 is counted");
        Check.Equal(200, (await SendAsync(server, "/js/app.js?probe=supersecretquery")).Status, "a static file");

        var metrics = await SendAsync(server, "/metrics");
        Check.Equal(200, metrics.Status, "the metrics endpoint from loopback");
        Check.Equal("no-store", metrics.Headers.GetValueOrDefault("Cache-Control"), "metrics are never cached");
        Check.True((metrics.Headers.GetValueOrDefault("Content-Type") ?? string.Empty).StartsWith("text/plain", StringComparison.Ordinal), "the Prometheus media type");
        string text = metrics.Body;
        Check.True(text.Contains("domino_http_requests_total{route=\"/api/v1/bootstrap\",status=\"2xx\"}", StringComparison.Ordinal), "bootstrap is counted: " + text);
        Check.True(text.Contains("domino_http_requests_total{route=\"/api/v1/does-not-exist\",status=\"4xx\"}", StringComparison.Ordinal), "the 404 is a 4xx");
        Check.True(text.Contains("domino_http_request_duration_ms_bucket{route=\"/api/v1/bootstrap\",le=\"+Inf\"}", StringComparison.Ordinal), "the histogram has the +Inf bucket");
        Check.True(text.Contains("domino_http_request_duration_ms_count{route=\"/api/v1/bootstrap\"}", StringComparison.Ordinal), "the histogram count");
        Check.False(text.Contains("supersecretquery", StringComparison.Ordinal), "a query value never becomes a label or sample");
        Check.False(text.Contains("route=\"/other\"", StringComparison.Ordinal), "the metrics request itself is not counted");

        var json = await SendAsync(server, "/metrics?format=json");
        Check.Equal(200, json.Status, "the JSON snapshot");
        var snapshot = JsonNode.Parse(json.Body)!.AsObject();
        Check.True(snapshot["total"]!.GetValue<long>() >= 3, "the snapshot counts the requests");
        Check.True(snapshot["uptimeSeconds"]!.GetValue<double>() >= 0, "uptime");
        var bootstrap = snapshot["routes"]!.AsArray().Select(r => r!.AsObject())
            .Single(r => r["route"]!.GetValue<string>() == "/api/v1/bootstrap");
        Check.Equal(500, bootstrap["budgetMs"]!.GetValue<int>(), "the bootstrap SLO budget");
        Check.True(bootstrap["count"]!.GetValue<long>() >= 1, "the bootstrap count");
        Check.False(snapshot.ContainsKey("player") || snapshot.ContainsKey("session"), "no identity in the snapshot");

        Environment.SetEnvironmentVariable(RequestMetricsEndpoint.TokenVariable, "operator-metrics-token");
        try
        {
            Check.Equal(404, (await SendAsync(server, "/metrics")).Status, "with a token configured, no token is refused");
            Check.Equal(404, (await SendAsync(server, "/metrics", bearer: "wrong-token")).Status, "a wrong token is refused");
            var allowed = await SendAsync(server, "/metrics", bearer: "operator-metrics-token");
            Check.Equal(200, allowed.Status, "the operator token is accepted");
        }
        finally
        {
            Environment.SetEnvironmentVariable(RequestMetricsEndpoint.TokenVariable, null);
        }
    }
}

