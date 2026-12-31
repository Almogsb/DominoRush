using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using DominoRush.Domain;
using System.Linq;

namespace DominoRush.SpecRunner;

/// <summary>
/// ANA-01: the privacy panel defaults to off, event intake is refused without analytics consent, a consent write is
/// idempotent and audited, and an accepted batch is numeric-only and pseudonymized in the append-only sink.
/// </summary>
internal static class AnalyticsSpecs
{
    private static Task<HttpResponseMessage> PutAsync(TestServer server, string path, string json, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Idempotency-Key", key);
        return server.Client.SendAsync(request);
    }

    [Spec("ANA-01", "Privacy consent defaults off, gates the numeric-only event intake, is idempotent and audited, and the sink pseudonymizes the player")]
    public static async Task ConsentAndEvents()
    {
        using var world = TestWorld.Create(start: false);
        world.Restart();
        await using var server = await TestServer.StartAsync(world);
        var bootstrap = await world.BootstrapAsync();
        long revision = bootstrap.Revision;
        Check.Equal(AnalyticsTaxonomy.Version, bootstrap.Meta!.Privacy!.TaxonomyVersion, "the taxonomy version is disclosed");

        var (privacyStatus, privacyJson, _) = await server.SendAsync(() => server.Client.GetAsync("/api/v1/privacy"));
        Check.Equal(200, privacyStatus, "privacy: " + privacyJson);
        Check.False(JsonNode.Parse(privacyJson)!["privacy"]!["analytics"]!.GetValue<bool>(), "analytics is off by default");
        Check.False(JsonNode.Parse(privacyJson)!["privacy"]!["personalization"]!.GetValue<bool>(), "personalization is off by default");

        string batch = """{"events":[{"name":"session_start","clientTimestampMs":0},{"name":"topple","clientTimestampMs":0,"props":[{"key":"stones","value":5}]}]}""";
        var (deniedStatus, deniedJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/events", batch, null));
        Check.Equal(422, deniedStatus, "events before consent: " + deniedJson);
        Check.Equal("ConsentRequired", JsonNode.Parse(deniedJson)!["error"]!["code"]!.GetValue<string>(), "the consent code");

        string consentBody = $$"""{"expectedRevision":{{revision}},"analytics":true,"personalization":false}""";
        var (consentStatus, consentJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/privacy/consent", consentBody, "privacy-consent-0001"));
        Check.Equal(200, consentStatus, "consent: " + consentJson);
        Check.Equal(revision + 1, JsonNode.Parse(consentJson)!["revision"]!.GetValue<long>(), "one revision");
        Check.True(JsonNode.Parse(consentJson)!["privacy"]!["analytics"]!.GetValue<bool>(), "analytics is on");

        var (retryStatus, retryJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/privacy/consent", consentBody, "privacy-consent-0001"));
        Check.Equal(200, retryStatus, "an idempotent retry");
        Check.Equal(consentJson, retryJson, "the stored consent answer");

        var (eventsStatus, eventsJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/events", batch, null));
        Check.Equal(200, eventsStatus, "events: " + eventsJson);
        Check.Equal(2, JsonNode.Parse(eventsJson)!["accepted"]!.GetValue<int>(), "two events accepted");

        string[] sinks = Directory.GetFiles(Path.Combine(world.DataDirectory, "analytics"), "events-*.jsonl");
        Check.Equal(1, sinks.Length, "one daily sink");
        string sink = File.ReadAllText(sinks[0]);
        Check.True(sink.Contains("session_start", StringComparison.Ordinal) && sink.Contains("topple", StringComparison.Ordinal), "the event names");
        Check.True(sink.Contains("\"key\":\"stones\",\"value\":5", StringComparison.Ordinal), "the numeric property");
        Check.False(sink.Contains(world.PlayerId, StringComparison.Ordinal), "the raw player id is never written");

        string funnel = """{"events":[{"name":"ftue_step","clientTimestampMs":0,"props":[{"key":"step","value":1}]},{"name":"ftue_skip","clientTimestampMs":0,"props":[{"key":"step","value":2}]},{"name":"ftue_complete","clientTimestampMs":0,"props":[{"key":"elapsed_ms","value":15000}]},{"name":"first_topple","clientTimestampMs":0,"props":[{"key":"elapsed_ms","value":12000}]}]}""";
        var (funnelStatus, funnelJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/events", funnel, null));
        Check.Equal(200, funnelStatus, "the first-session funnel events: " + funnelJson);
        Check.Equal(4, JsonNode.Parse(funnelJson)!["accepted"]!.GetValue<int>(), "four funnel events accepted");
        string funnelSink = File.ReadAllText(Directory.GetFiles(Path.Combine(world.DataDirectory, "analytics"), "events-*.jsonl")[0]);
        Check.True(funnelSink.Contains("ftue_step", StringComparison.Ordinal) && funnelSink.Contains("ftue_skip", StringComparison.Ordinal)
            && funnelSink.Contains("ftue_complete", StringComparison.Ordinal) && funnelSink.Contains("first_topple", StringComparison.Ordinal),
            "the funnel event names reach the sink");
        Check.True(funnelSink.Contains("\"key\":\"elapsed_ms\",\"value\":15000", StringComparison.Ordinal), "the completion time property is stored");

        var (badStatus, badJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/events", """{"events":[{"name":"email_address","clientTimestampMs":0}]}""", null));
        Check.Equal(400, badStatus, "an unknown event is refused: " + badJson);
        long future = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 120_000;
        var (futureStatus, futureJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/events", $$"""{"events":[{"name":"error","clientTimestampMs":{{future}}}]}""", null));
        Check.Equal(400, futureStatus, "a future timestamp is refused: " + futureJson);
        string tooMany = "{\"events\":[" + string.Join(",", Enumerable.Repeat("""{"name":"error","clientTimestampMs":0}""", AnalyticsTaxonomy.MaxBatch + 1)) + "]}";
        var (manyStatus, manyJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/events", tooMany, null));
        Check.Equal(400, manyStatus, "an oversized batch is refused: " + manyJson);

        var audit = File.ReadAllText(Path.Combine(Path.GetDirectoryName(world.StatePath)!, "audit.jsonl"));
        Check.True(audit.Contains("\"privacy\"", StringComparison.Ordinal), "the consent write is audited");
        Check.True(audit.Contains("\"analytics\":1", StringComparison.Ordinal), "the audit records the choice");

        string offBody = $$"""{"expectedRevision":{{world.State().Revision}},"analytics":false,"personalization":false}""";
        var (offStatus, offJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/privacy/consent", offBody, "privacy-consent-0002"));
        Check.Equal(200, offStatus, "consent off: " + offJson);
        var (blockedStatus, blockedJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/events", batch, null));
        Check.Equal(422, blockedStatus, "events stop after consent is withdrawn: " + blockedJson);
    }
}
