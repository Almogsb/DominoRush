using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Phase 5 review of the HTTP surface: headers, methods, hidden dev files and request limits.</summary>
internal static class SecuritySpecs
{
    private static readonly string[] RequiredHeaders =
    [
        "Content-Security-Policy", "X-Content-Type-Options", "X-Frame-Options", "Referrer-Policy",
        "Cross-Origin-Opener-Policy", "Cross-Origin-Resource-Policy", "Permissions-Policy", "X-Correlation-Id",
    ];

    private static readonly string[] CspDirectives =
    [
        "default-src 'self'", "script-src 'self'", "style-src 'self'", "connect-src 'self'", "font-src 'self'",
        "object-src 'none'", "base-uri 'none'", "form-action 'none'", "frame-ancestors 'none'",
    ];

    [Spec("SEC-01", "Every response kind carries the security headers and no Server or CORS header; the API is never cached")]
    public static async Task HeadersOnEveryResponse()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        string sequence = (await server.BootstrapAsync())["activeSequence"]!["sequenceId"]!.GetValue<string>();
        string topple = $"{{\"expectedRevision\":1,\"sequenceId\":\"{sequence}\",\"animationMode\":\"Skip\"}}";
        var cases = new (string What, HttpMethod Method, string Path, string? Body, string? Key, string ContentType, int Status)[]
        {
            ("page", HttpMethod.Get, "/", null, null, "", 200),
            ("module", HttpMethod.Get, "/js/app.js", null, null, "", 200),
            ("stylesheet", HttpMethod.Get, "/css/app.css", null, null, "", 200),
            ("visual theme", HttpMethod.Get, "/visual/theme.default.json", null, null, "", 200),
            ("visual lab", HttpMethod.Get, "/lab.html", null, null, "", 200),
            ("favicon", HttpMethod.Get, "/favicon.ico", null, null, "", 200),
            ("HEAD of a page", HttpMethod.Head, "/", null, null, "", 200),
            ("missing static file", HttpMethod.Get, "/missing.js", null, null, "", 404),
            ("POST to a static file", HttpMethod.Post, "/index.html", "{}", null, "application/json", 404),
            ("dev panel on a normal server", HttpMethod.Get, "/dev/", null, null, "", 404),
            ("bootstrap", HttpMethod.Get, "/api/v1/bootstrap", null, null, "", 200),
            ("HEAD on the API", HttpMethod.Head, "/api/v1/bootstrap", null, null, "", 405),
            ("wrong method", HttpMethod.Put, "/api/v1/place", "{}", "sec01-put-key", "application/json", 405),
            ("unknown endpoint", HttpMethod.Get, "/api/v1/does-not-exist", null, null, "", 404),
            ("missing key", HttpMethod.Post, "/api/v1/place", "{\"expectedRevision\":1}", null, "application/json", 400),
            ("wrong media type", HttpMethod.Post, "/api/v1/place", "{\"expectedRevision\":1}", "sec01-text-key", "text/plain", 415),
            ("stale revision", HttpMethod.Post, "/api/v1/place", "{\"expectedRevision\":9}", "sec01-stale-key", "application/json", 409),
            ("empty topple", HttpMethod.Post, "/api/v1/topple", topple, "sec01-empty-key", "application/json", 422),
        };

        foreach (var c in cases)
        {
            var request = new HttpRequestMessage(c.Method, c.Path);
            if (c.Body is not null)
            {
                request.Content = new StringContent(c.Body, Encoding.UTF8);
                request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(c.ContentType);
            }

            if (c.Key is not null)
            {
                request.Headers.TryAddWithoutValidation("Idempotency-Key", c.Key);
            }

            var response = await server.Client.SendAsync(request);
            Check.Equal(c.Status, (int)response.StatusCode, $"{c.What}: status");
            CheckHeaders(Headers.Of(response), c.Path, c.What);
        }

        world.CrashOnce("state.json", AtomicWritePhase.BeforeTempWrite);
        var failure = await server.PostAsync("/api/v1/place", "{\"expectedRevision\":1}", "sec01-crash-key");
        Check.Equal(500, (int)failure.StatusCode, "unexpected failure");
        CheckHeaders(Headers.Of(failure), "/api/v1/place", "500");

        // Rejected by host filtering, which ASP.NET Core runs before the application's own middleware.
        foreach (var (what, raw) in new[]
        {
            ("foreign Host", "GET / HTTP/1.1\r\nHost: evil.example\r\nConnection: close\r\n\r\n"),
            ("no Host (HTTP/1.0)", "GET /api/v1/bootstrap HTTP/1.0\r\n\r\n"),
        })
        {
            var rejected = await RawHttp.SendAsync(server, raw);
            Check.Equal(400, rejected.Status, $"{what}: status");
            CheckHeaders(rejected.Headers, "/", what);
        }
    }

    [Spec("SEC-02", "A known API path with another method gets 405 with Allow; CORS preflights are never granted; nothing changes")]
    public static async Task MethodsEnforced()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world, devAdmin: true);
        string statePath = Directory.GetFiles(Path.Combine(world.DataDirectory, "players"), "state.json", SearchOption.AllDirectories).Single();
        byte[] before = File.ReadAllBytes(statePath);
        foreach (var (method, path, allow) in new[]
        {
            (HttpMethod.Put, "/api/v1/place", "POST"),
            (HttpMethod.Get, "/api/v1/place", "POST"),
            (HttpMethod.Delete, "/api/v1/topple", "POST"),
            (HttpMethod.Post, "/api/v1/bootstrap", "GET"),
            (HttpMethod.Patch, "/api/v1/topples/run_000001", "GET"),
            (HttpMethod.Get, "/api/v1/admin/config/validate", "POST"),
            (HttpMethod.Post, "/api/v1/admin/audit/verify", "GET"),
        })
        {
            var response = await server.Client.SendAsync(new HttpRequestMessage(method, path));
            string body = await response.Content.ReadAsStringAsync();
            Check.Equal(405, (int)response.StatusCode, $"{method} {path}");
            Check.Equal(allow, string.Join(", ", response.Content.Headers.Allow), $"{method} {path}: Allow");
            Check.Equal("MethodNotAllowed", JsonNode.Parse(body)!["error"]!["code"]!.GetValue<string>(), $"{method} {path}: error code");
        }

        // Another local web app on another port is a different origin: the attacker the preflight stops.
        var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/topple");
        preflight.Headers.TryAddWithoutValidation("Origin", "http://localhost:1");
        preflight.Headers.TryAddWithoutValidation("Access-Control-Request-Method", "POST");
        preflight.Headers.TryAddWithoutValidation("Access-Control-Request-Headers", "idempotency-key,content-type");
        var answer = await server.Client.SendAsync(preflight);
        Check.True((int)answer.StatusCode >= 400, $"the preflight fails ({(int)answer.StatusCode})");
        Check.False(Headers.Of(answer).Keys.Any(k => k.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase)), "no CORS grant of any kind");

        Check.Equal(404, (int)(await server.Client.GetAsync("/api/v1/nothing/here")).StatusCode, "unknown paths stay 404");
        Check.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(statePath)), "no request changed the state");
    }

    [Spec("SEC-03", "A normal server never serves the dev panel, whatever spelling the request path uses")]
    public static async Task DevPanelHidden()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        foreach (string path in new[]
        {
            "/dev/", "/dev/index.html", "/dev/dev.js", "/DEV/dev.css", "//dev/", "//dev/index.html", "/dev./index.html",
            "/dev\\index.html", "/dev%5Cindex.html", "/%64ev/dev.js", "/./dev/dev.js", "/js/../dev/dev.js", "/dev/./dev.css",
        })
        {
            var response = await RawHttp.SendAsync(server, $"GET {path} HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n");
            Check.Equal(404, response.Status, $"normal server: GET {path}");
            Check.False(response.Body.Contains("DEV sandbox", StringComparison.Ordinal) || response.Body.Contains("import", StringComparison.Ordinal), $"normal server: GET {path} returned dev content");
        }

        Check.Equal(200, (await RawHttp.SendAsync(server, "GET //lab.html HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n")).Status, "other static files keep working");

        using var devWorld = TestWorld.Create(start: false);
        await using var dev = await TestServer.StartAsync(devWorld, devMode: true);
        Check.Equal(200, (int)(await dev.Client.GetAsync("/dev/")).StatusCode, "the dev sandbox still serves its panel");
    }

    [Spec("SEC-04", "Request limits: oversized headers 431, oversized URLs 414, oversized or chunked bodies 400 (never 500), strict JSON")]
    public static async Task RequestLimits()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world, devAdmin: true);
        var header = await RawHttp.SendAsync(server, $"GET / HTTP/1.1\r\nHost: localhost\r\nX-Big: {new string('a', 40_000)}\r\nConnection: close\r\n\r\n");
        Check.Equal(431, header.Status, "oversized request headers");
        var url = await RawHttp.SendAsync(server, $"GET /{new string('a', 9_000)} HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n");
        Check.Equal(414, url.Status, "oversized request line");
        var absolute = await RawHttp.SendAsync(server, "GET http://localhost:1/ HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n");
        Check.Equal(400, absolute.Status, "absolute-form target whose authority differs from the Host header");

        string padded = "{\"expectedRevision\":1}" + new string(' ', 2_000);
        var (bigStatus, bigBody, _) = await server.SendAsync(() => server.PostAsync("/api/v1/place", padded, "sec04-big-intent"));
        Check.Equal(400, bigStatus, "intent bodies are limited to 1 KB: " + bigBody);

        var chunked = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/config/validate") { Content = new UnknownLengthContent(new byte[300 * 1024]) };
        chunked.Content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json");
        var chunkedResponse = await server.Client.SendAsync(chunked);
        string chunkedBody = await chunkedResponse.Content.ReadAsStringAsync();
        Check.Equal(400, (int)chunkedResponse.StatusCode, "a chunked body over the server limit is a client error: " + chunkedBody);
        Check.Equal("ValidationFailed", JsonNode.Parse(chunkedBody)!["error"]!["code"]!.GetValue<string>(), "error code");

        int index = 0;
        foreach (var (body, contentType, status, what) in new[]
        {
            ("{\"expectedRevision\":[[[[[1]]]]]}", "application/json", 400, "nested beyond the intent depth"),
            ("{\"expectedRevision\":1.5}", "application/json", 400, "a fractional revision"),
            ("{\"expectedRevision\":1}", "application/json; charset=utf-16", 415, "a charset other than UTF-8"),
            ("{\"expectedRevision\":1} // comment", "application/json", 400, "a comment"),
            ("{\"expectedRevision\":1,}", "application/json", 400, "a trailing comma"),
        })
        {
            string key = string.Create(CultureInfo.InvariantCulture, $"sec04-body-{index++:D2}");
            var (actual, response, _) = await server.SendAsync(() => server.PostAsync("/api/v1/place", body, key, contentType));
            Check.Equal(status, actual, $"{what}: {response}");
        }

        var (ok, okBody, _) = await server.SendAsync(() => server.PostAsync("/api/v1/place", "{\"expectedRevision\":1}", "sec04-valid-intent", "application/json; charset=utf-8"));
        Check.Equal(200, ok, "a valid intent with an explicit UTF-8 charset is accepted: " + okBody);
    }

    private static void CheckHeaders(Dictionary<string, string> headers, string path, string what)
    {
        foreach (string name in RequiredHeaders)
        {
            Check.True(headers.ContainsKey(name), $"{what}: missing {name} (has {string.Join(", ", headers.Keys)})");
        }

        string csp = headers["Content-Security-Policy"];
        foreach (string directive in CspDirectives)
        {
            Check.True(csp.Contains(directive, StringComparison.Ordinal), $"{what}: CSP lacks {directive}");
        }

        Check.False(csp.Contains("unsafe-", StringComparison.Ordinal) || csp.Contains('*', StringComparison.Ordinal), $"{what}: CSP must not allow unsafe or wildcard sources");
        Check.Equal("nosniff", headers["X-Content-Type-Options"], $"{what}: nosniff");
        Check.Equal("DENY", headers["X-Frame-Options"], $"{what}: framing");
        Check.Equal("no-referrer", headers["Referrer-Policy"], $"{what}: referrer");
        Check.Equal("same-origin", headers["Cross-Origin-Resource-Policy"], $"{what}: resource policy");
        Check.False(headers.ContainsKey("Server"), $"{what}: Server header");
        Check.False(headers.Keys.Any(k => k.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase)), $"{what}: CORS header");
        if (path.StartsWith("/api", StringComparison.Ordinal))
        {
            Check.Equal("no-store", headers.GetValueOrDefault("Cache-Control"), $"{what}: API cache control");
        }
    }

    /// <summary>A body without a known length, so the client must send it chunked.</summary>
    private sealed class UnknownLengthContent(byte[] data) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(data).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}

internal static class Headers
{
    public static Dictionary<string, string> Of(HttpResponseMessage response)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, values) in response.Headers.Concat(response.Content.Headers))
        {
            headers[name] = string.Join(", ", values);
        }

        return headers;
    }
}

/// <summary>Sends exact request bytes, for paths and headers that HttpClient would normalize or refuse.</summary>
internal static class RawHttp
{
    public static async Task<(int Status, Dictionary<string, string> Headers, string Body)> SendAsync(TestServer server, string request)
    {
        var address = server.Client.BaseAddress!;
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Parse(address.Host), address.Port);
        using var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        string text = await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(20));
        int split = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        string head = split < 0 ? text : text[..split];
        string[] lines = head.Split("\r\n");
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines.Skip(1))
        {
            int colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
            }
        }

        string[] status = lines[0].Split(' ');
        Check.True(status.Length >= 2, $"an HTTP status line: '{lines[0]}'");
        return (int.Parse(status[1], CultureInfo.InvariantCulture), headers, split < 0 ? string.Empty : text[(split + 4)..]);
    }
}
