using System.Text.Json.Nodes;
using DominoRush.Server.Http;

namespace DominoRush.SpecRunner;

/// <summary>
/// OPS-01: deep readiness for release and operations. The probe checks the config, the player store and disk
/// space, answers 503 when any check fails, and keeps the payload bounded: no path, player, subject or request data.
/// </summary>
internal static class OperationsSpecs
{
    private const string Ready = "/api/v1/health/ready";

    [Spec("OPS-01", "GET /api/v1/health/ready probes config, the player store and disk, returns 503 when the free-space floor is not met, and never exposes a path, player or subject")]
    public static async Task DeepHealth()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        // The probe is host-independent: the production floor stays 50 MB, the spec drives the floor explicitly.
        string? previous = Environment.GetEnvironmentVariable(HealthEndpoint.MinFreeDiskVariable);
        Environment.SetEnvironmentVariable(HealthEndpoint.MinFreeDiskVariable, "0");
        try
        {
        var response = await server.Client.GetAsync(Ready);
        string body = await response.Content.ReadAsStringAsync();
        Check.Equal(200, (int)response.StatusCode, "ready: " + body);
        Check.True(response.Headers.CacheControl is { NoStore: true }, "ready is never cached");

        var ready = JsonNode.Parse(body)!.AsObject();
        Check.Equal(
            "status,version,configVersion,store,freeDiskMb,checkedAt,checks",
            string.Join(",", ready.Select(pair => pair.Key)),
            "exactly these fields, so no path, player or subject");
        Check.Equal("ready", ready["status"]!.GetValue<string>(), "the server is ready");
        Check.Equal("v1", ready["configVersion"]!.GetValue<string>(), "the active config version");
        Check.Equal("file", ready["store"]!.GetValue<string>(), "the store kind");
        Check.True(ready["freeDiskMb"]!.GetValue<long>() > 0, "a free-space figure");
        Check.Equal(TestWorld.Epoch, DateTimeOffset.Parse(ready["checkedAt"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture), "the probe time from the server clock");

        var checks = ready["checks"]!.AsArray().Select(check => check!.AsObject()).ToList();
        Check.Equal("config,store,disk", string.Join(",", checks.Select(check => check["name"]!.GetValue<string>())), "the bounded check set");
        Check.True(checks.All(check => check["ok"]!.GetValue<bool>()), "every check passes");
        Check.False(body.Contains(world.DataDirectory, StringComparison.OrdinalIgnoreCase), "the data path is never echoed");
        Check.False(body.Contains("player", StringComparison.OrdinalIgnoreCase), "no player claim");
        Check.False(body.Contains("subject", StringComparison.OrdinalIgnoreCase), "no subject claim");

        var other = await server.Client.PostAsync(Ready, content: null);
        Check.Equal(405, (int)other.StatusCode, "any other method is refused");
        Check.Equal("GET", string.Join(", ", other.Content.Headers.Allow), "Allow: GET");

        Environment.SetEnvironmentVariable(HealthEndpoint.MinFreeDiskVariable, "999999999");
        var degraded = await server.Client.GetAsync(Ready);
        string degradedBody = await degraded.Content.ReadAsStringAsync();
        Check.Equal(503, (int)degraded.StatusCode, "an unmet disk floor is not ready: " + degradedBody);
        var degradedJson = JsonNode.Parse(degradedBody)!.AsObject();
        Check.Equal("degraded", degradedJson["status"]!.GetValue<string>(), "degraded status");
        var disk = degradedJson["checks"]!.AsArray().Select(check => check!.AsObject())
            .Single(check => check["name"]!.GetValue<string>() == "disk");
        Check.False(disk["ok"]!.GetValue<bool>(), "the disk check fails");
        }
        finally
        {
            Environment.SetEnvironmentVariable(HealthEndpoint.MinFreeDiskVariable, previous);
        }
    }

    [Spec("OPS-02", "Trace correlation and readiness metrics: bounded span counters, a slow-span ring with no payload or identity, and a domino_ready gauge in the local metrics")]
    public static async Task TraceCorrelation()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        Check.Equal(200, (int)(await server.Client.GetAsync("/api/v1/bootstrap")).StatusCode, "bootstrap");
        string? previous = Environment.GetEnvironmentVariable(HealthEndpoint.MinFreeDiskVariable);
        Environment.SetEnvironmentVariable(HealthEndpoint.MinFreeDiskVariable, "0");
        try
        {
            Check.Equal(200, (int)(await server.Client.GetAsync(Ready)).StatusCode, "ready");
        }
        finally
        {
            Environment.SetEnvironmentVariable(HealthEndpoint.MinFreeDiskVariable, previous);
        }

        var response = await server.Client.GetAsync("/metrics");
        string prometheus = await response.Content.ReadAsStringAsync();
        Check.True(prometheus.Contains("domino_trace_spans_total{route=\"/api/v1/bootstrap\",status=\"2xx\"}", StringComparison.Ordinal), "the bootstrap span is counted: " + prometheus);
        Check.True(prometheus.Contains("domino_trace_slow_total", StringComparison.Ordinal), "the slow counter exists");
        Check.True(prometheus.Contains("domino_ready 1", StringComparison.Ordinal), "readiness is a gauge: " + prometheus);

        var snapshot = JsonNode.Parse((await server.Client.GetStringAsync("/metrics?format=json")))!.AsObject();
        Check.Equal("ready", snapshot["ready"]!.GetValue<string>(), "the snapshot carries the readiness answer");
        var traces = snapshot["traces"]!.AsObject();
        var spans = traces["spans"]!.AsArray().Select(span => span!.AsObject()).ToList();
        Check.True(spans.Any(span => span["route"]!.GetValue<string>() == "/api/v1/bootstrap" && span["count"]!.GetValue<long>() >= 1), "the bootstrap span count");
        Check.True(traces["slow"]!.GetValue<long>() >= 0, "a slow count");
        var recent = traces["recentSlow"]!.AsArray().Select(span => span!.AsObject()).ToList();
        Check.True(recent.Count <= 20, "the slow ring is bounded");
        string[] allowed = ["route", "status", "elapsedMs", "traceId"];
        foreach (var span in recent)
        {
            Check.True(span.Select(pair => pair.Key).All(key => allowed.Contains(key)), "a slow span carries only bounded fields: " + span.ToJsonString());
        }

        string body = snapshot.ToJsonString();
        Check.False(body.Contains("player", StringComparison.OrdinalIgnoreCase), "no player data");
        Check.False(body.Contains("supersecret", StringComparison.OrdinalIgnoreCase), "no query data");
    }

    [Spec("OPS-03", "The SLO alerts, the dashboard and the runbook use only the bounded domino_ metrics and resolve every alert to a runbook anchor")]
    public static void AlertArtifacts()
    {
        string alertsPath = Path.Combine(RepoPaths.Root, "deploy", "observability", "domino-alerts.yml");
        string dashboardPath = Path.Combine(RepoPaths.Root, "deploy", "observability", "domino-dashboard.json");
        string runbookPath = Path.Combine(RepoPaths.Root, "docs", "observability-runbook.md");
        foreach (string path in new[] { alertsPath, dashboardPath, runbookPath })
        {
            Check.True(File.Exists(path), "present: " + path);
        }

        string alerts = File.ReadAllText(alertsPath);
        foreach (string metric in new[] { "domino_http_requests_total", "domino_http_request_duration_ms_bucket", "domino_trace_slow_total", "domino_ready" })
        {
            Check.True(alerts.Contains(metric, StringComparison.Ordinal), "the alerts read " + metric);
        }

        int alertCount = System.Text.RegularExpressions.Regex.Matches(alerts, @"\n\s+- alert: ").Count;
        int runbookLinks = System.Text.RegularExpressions.Regex.Matches(alerts, @"runbook_url: docs/observability-runbook\.md#").Count;
        Check.True(alertCount >= 5, "at least five alerts: " + alertCount);
        Check.Equal(alertCount, runbookLinks, "every alert names a runbook anchor");
        Check.False(alerts.Contains("http://", StringComparison.Ordinal) || alerts.Contains("https://", StringComparison.Ordinal), "no external origin in the alert file");

        var dashboard = JsonNode.Parse(File.ReadAllText(dashboardPath))!.AsObject();
        var panels = dashboard["panels"]!.AsArray();
        Check.True(panels.Count >= 5, "the dashboard has the SLO panels");
        foreach (var panel in panels)
        {
            foreach (var target in panel!["targets"]!.AsArray())
            {
                Check.True(target!["expr"]!.GetValue<string>().Contains("domino_", StringComparison.Ordinal), "a panel reads a domino_ metric");
            }
        }

        string runbook = File.ReadAllText(runbookPath);
        foreach (string heading in new[] { "## Metrics missing", "## API error budget", "## SLO burn", "## Slow spans", "## Readiness", "## Drill" })
        {
            Check.True(runbook.Contains(heading, StringComparison.Ordinal), "the runbook has " + heading);
        }

        Check.True(runbook.Contains("DOMINORUSH_READY_MIN_FREE_MB", StringComparison.Ordinal), "the drill forces a degraded readiness answer");
    }
}
