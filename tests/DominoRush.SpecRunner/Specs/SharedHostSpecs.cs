using System.Net;
using DominoRush.Server;
using DominoRush.Server.Auth;
using DominoRush.Server.Http;

namespace DominoRush.SpecRunner;

/// <summary>Phase 6 host modes (ADR-0013): fail-closed start-up options, the trusted proxy, TLS, HSTS and per-identity rate limits.</summary>
internal static class SharedHostSpecs
{
    private const string Health = "/api/v1/health";

    [Spec("HOST-01", "Start-up options fail closed: InternalShared needs jwt, --listen, --allowed-hosts and exactly one TLS option and refuses dev tools; LocalPrototype refuses shared options; exit code 2 with a message")]
    public static async Task StartupOptionsFailClosed()
    {
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", "host01-" + Guid.NewGuid().ToString("N")[..8]);
        string[] paths = ["--data", Path.Combine(root, "data"), "--config", Path.Combine(root, "config"), "--webroot", Path.Combine(root, "web")];
        string[] jwt = ["--auth", "jwt", "--jwt-issuer", "spec-issuer", "--jwt-audience", "spec-audience", "--jwt-keys", Path.Combine(root, "jwks.json")];
        string[] where = ["--listen", "10.0.0.5:8443", "--allowed-hosts", "game.pilot.internal"];
        string[] shared = ["--host-mode", "InternalShared", .. jwt, .. where];
        string[] proxy = ["--behind-proxy", "--trusted-proxy", "10.0.0.2"];
        string thumbprint = new('A', 40);
        var refused = new (string What, string[] Args, string Message)[]
        {
            ("InternalShared with the local mode", ["--host-mode", "InternalShared", .. where, .. proxy], "InternalShared requires --auth jwt"),
            ("InternalShared with dev-users", ["--host-mode", "InternalShared", "--auth", "dev-users", .. where, .. proxy], "InternalShared requires --auth jwt"),
            ("InternalShared with the dev sandbox", [.. shared, .. proxy, "--dev"], "InternalShared refuses --dev"),
            ("InternalShared with the admin endpoints", [.. shared, .. proxy, "--dev-admin"], "InternalShared refuses --dev"),
            ("InternalShared without --listen", ["--host-mode", "InternalShared", .. jwt, "--allowed-hosts", "game.pilot.internal", .. proxy], "requires --listen"),
            ("InternalShared without --allowed-hosts", ["--host-mode", "InternalShared", .. jwt, "--listen", "10.0.0.5:8443", .. proxy], "requires --allowed-hosts"),
            ("InternalShared without TLS", shared, "exactly one way to provide TLS"),
            ("two TLS options", [.. shared, .. proxy, "--tls-cert-thumbprint", thumbprint], "exactly one way to provide TLS"),
            ("a short thumbprint", [.. shared, "--tls-cert-thumbprint", "ABC123"], "40 hexadecimal digits"),
            ("a PFX without its password variable", [.. shared, "--tls-pfx", Path.Combine(root, "server.pfx")], "go together"),
            ("a proxy without addresses", [.. shared, "--behind-proxy"], "go together"),
            ("a proxy that is not an address", [.. shared, "--behind-proxy", "--trusted-proxy", "proxy.pilot.internal"], "must list IP addresses"),
            ("rate limiting off", [.. shared, .. proxy, "--rate-limit", "0"], "--rate-limit must be at least 1"),
            ("a burst below the rate", [.. shared, .. proxy, "--rate-limit", "20", "--rate-limit-burst", "5"], "--rate-limit-burst"),
            ("a wildcard host", ["--host-mode", "InternalShared", .. jwt, "--listen", "10.0.0.5:8443", "--allowed-hosts", "*.pilot.internal", .. proxy], "is not a host name"),
            ("a shorthand address", ["--host-mode", "InternalShared", .. jwt, "--listen", "10.1:8443", "--allowed-hosts", "game.pilot.internal", .. proxy], "--listen must be"),
            ("--port with InternalShared", [.. shared, .. proxy, "--port", "5080"], "binds the address and port of --listen"),
            ("--listen in LocalPrototype", ["--listen", "127.0.0.1:9000"], "requires --host-mode InternalShared"),
            ("--allowed-hosts in LocalPrototype", ["--allowed-hosts", "localhost"], "requires --host-mode InternalShared"),
            ("a proxy in LocalPrototype", [.. proxy], "requires --host-mode InternalShared"),
            ("TLS in LocalPrototype", ["--tls-cert-thumbprint", thumbprint], "requires --host-mode InternalShared"),
            ("ExternalProduction", ["--host-mode", "ExternalProduction"], "ExternalProduction is out of scope"),
            ("an unknown authentication mode", ["--auth", "anonymous"], "--auth must be local, dev-users, jwt or oidc"),
            ("jwt without its settings", ["--auth", "jwt"], "--auth jwt requires"),
            ("an issuer without an audience", ["--auth", "jwt", "--jwt-issuer", "i", "--jwt-keys", "k.json"], "both required"),
            ("jwt settings without --auth jwt", ["--jwt-issuer", "i", "--jwt-audience", "a", "--jwt-keys", "k.json"], "require --auth jwt"),
            ("jwt without key material", ["--auth", "jwt", "--jwt-issuer", "i", "--jwt-audience", "a"], "requires --jwt-keys"),
            ("alg none in the allowlist", [.. jwt, "--jwt-algorithms", "none"], "accepts RS256, ES256 and HS256"),
            ("a secret variable that is not a name", ["--auth", "jwt", "--jwt-issuer", "i", "--jwt-audience", "a", "--jwt-hs256-secret-env", "not-a-name"], "must name an environment variable"),
            ("a repeated option", ["--auth", "jwt", "--auth", "jwt"], "is given more than once"),
            ("a negative port", ["--port", "-1"], "--port must be"),
        };

        foreach (var c in refused)
        {
            var error = Check.Throws<ServerConfigurationException>(() => ServerOptions.FromArgs([.. paths, .. c.Args]), c.What);
            Check.True(error.Message.Contains(c.Message, StringComparison.Ordinal), $"{c.What}: {error.Message}");
        }

        var behindProxy = ServerOptions.FromArgs([.. paths, .. shared, .. proxy]);
        Check.Equal(HostMode.InternalShared, behindProxy.HostMode, "host mode");
        Check.Equal((10, 30), behindProxy.EffectiveRateLimit!.Value, "InternalShared limits every identity by default");
        Check.Equal("game.pilot.internal", string.Join(",", behindProxy.AllowedHostNames), "allowed hosts");
        var ownCertificate = ServerOptions.FromArgs([.. paths, .. shared, "--tls-cert-thumbprint", thumbprint.ToLowerInvariant(), "--rate-limit", "25"]);
        Check.Equal(thumbprint, ownCertificate.TlsCertificateThumbprint, "thumbprints are compared in upper case");
        Check.Equal((25, 75), ownCertificate.EffectiveRateLimit!.Value, "an explicit rate and its default burst");
        Check.True(ServerOptions.FromArgs([.. paths, "--auth", "dev-users"]).EffectiveRateLimit is null, "LocalPrototype has no rate limit unless asked");

        // The process prints the reason and exits with code 2 before it writes anything.
        using var child = ChildProcess.Start(ReleaseFixture.Dotnet, [Path.Combine(ReleaseFixture.ServerBuildDirectory, "DominoRush.Server.dll"), .. paths, "--host-mode", "InternalShared"]);
        var (code, output) = await child.WaitAsync(TimeSpan.FromSeconds(60));
        Check.Equal(2, code, "the exit code of a refused start: " + output);
        Check.True(output.TrimStart().StartsWith("Domino Rush did not start: InternalShared requires --auth jwt", StringComparison.Ordinal), "the message: " + output);
        Check.False(output.Contains("   at ", StringComparison.Ordinal), "no stack trace");
        Check.False(Directory.Exists(root), "nothing was written");
    }

    [Spec("HOST-02", "InternalShared behind a trusted proxy: other peers 403, plain HTTP at the proxy 403, forwarded HTTPS 200 with HSTS, foreign Host 400, no dev or admin endpoints")]
    public static async Task BehindTrustedProxy()
    {
        using var issuer = new TestIssuer();
        using var world = TestWorld.Create(start: false);
        var jwt = issuer.Settings(issuer.WriteJwks(Path.Combine(world.Root, "keys")));
        string token = issuer.Sign(JwtAlgorithms.RS256, TestIssuer.Claims(world.Clock.UtcNow, "proxy-user"));
        static void ViaHttps(HttpRequestMessage request)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", "10.20.30.40");
        }

        await using (var server = await SharedServer.StartAsync(SharedServer.Options(world, AuthMode.Jwt, HostMode.InternalShared, jwt, trustedProxies: [IPAddress.Loopback])))
        {
            var health = await server.SendAsync(HttpMethod.Get, Health, edit: ViaHttps);
            Check.Equal(200, health.Status, "health through the proxy: " + health.Body);
            Check.Equal(SecurityHeaders.StrictTransportSecurity, health.Header("Strict-Transport-Security"), "HSTS on HTTPS responses");
            var boot = (await server.SendAsync(HttpMethod.Get, "/api/v1/bootstrap", bearer: token, edit: ViaHttps)).Ok("bootstrap through the proxy");
            Check.Equal("jwt", boot["session"]!["authMode"]!.GetValue<string>(), "session");
            IdentitySpecs.ExpectUnauthenticated(await server.SendAsync(HttpMethod.Get, "/api/v1/bootstrap", edit: ViaHttps), "jwt", "missing", "Bearer", "no token through the proxy");

            var plain = await server.SendAsync(HttpMethod.Get, Health);
            Check.Equal(403, plain.Status, "plain HTTP at the proxy: " + plain.Body);
            Check.Equal("Forbidden", plain.ErrorCode, "structured error");
            Check.True(plain.Header("Strict-Transport-Security") is null, "no HSTS over plain HTTP");
            var protoOnly = await server.SendAsync(HttpMethod.Get, Health, edit: r => r.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https"));
            Check.Equal(403, protoOnly.Status, "X-Forwarded-Proto without X-Forwarded-For is not honoured");
            var twoHops = await server.SendAsync(HttpMethod.Get, Health, edit: r =>
            {
                r.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "http, https");
                r.Headers.TryAddWithoutValidation("X-Forwarded-For", "10.1.1.1, 10.20.30.40");
            });
            Check.Equal(200, twoHops.Status, "only the last hop, the trusted proxy's own, counts");
            var spoofedProto = await server.SendAsync(HttpMethod.Get, Health, edit: r =>
            {
                r.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https, http");
                r.Headers.TryAddWithoutValidation("X-Forwarded-For", "10.1.1.1, 10.20.30.40");
            });
            Check.Equal(403, spoofedProto.Status, "an earlier hop cannot claim HTTPS");
            var foreignHost = await server.SendAsync(HttpMethod.Get, Health, edit: r =>
            {
                ViaHttps(r);
                r.Headers.Host = "evil.test";
            });
            Check.Equal(400, foreignHost.Status, "a foreign Host header");
            var forwardedHost = await server.SendAsync(HttpMethod.Get, Health, edit: r =>
            {
                ViaHttps(r);
                r.Headers.TryAddWithoutValidation("X-Forwarded-Host", "evil.test");
            });
            Check.Equal(200, forwardedHost.Status, "X-Forwarded-Host is ignored");

            foreach (var (method, path) in new[] { (HttpMethod.Get, "/dev/"), (HttpMethod.Get, "/api/v1/dev/state"), (HttpMethod.Post, "/api/v1/admin/config/validate"), (HttpMethod.Get, "/api/v1/admin/audit/verify") })
            {
                var reply = await server.SendAsync(method, path, bearer: token, json: method == HttpMethod.Post ? "{}" : null, edit: ViaHttps);
                Check.Equal(404, reply.Status, $"{method} {path} does not exist on a shared host");
            }
        }

        using var bypassWorld = TestWorld.Create(start: false);
        await using var strict = await SharedServer.StartAsync(SharedServer.Options(bypassWorld, AuthMode.Jwt, HostMode.InternalShared, jwt, trustedProxies: [IPAddress.Parse("10.9.9.9")]));
        var bypass = await strict.SendAsync(HttpMethod.Get, Health, edit: ViaHttps);
        Check.Equal(403, bypass.Status, "a client that bypasses the proxy, even with forwarded headers");
    }

    [Spec("HOST-03", "InternalShared with its own TLS certificate: HTTPS with HSTS and Host filtering by the configured names")]
    public static async Task OwnTlsCertificate()
    {
        using var issuer = new TestIssuer();
        using var world = TestWorld.Create(start: false);
        var jwt = issuer.Settings(issuer.WriteJwks(Path.Combine(world.Root, "keys")));
        using var certificate = TestCertificates.Create(SharedServer.HostName);
        await using (var server = await SharedServer.StartAsync(SharedServer.Options(world, AuthMode.Jwt, HostMode.InternalShared, jwt, certificate: certificate)))
        {
            var health = await server.SendAsync(HttpMethod.Get, Health);
            Check.Equal(200, health.Status, "health over HTTPS: " + health.Body);
            Check.Equal(SecurityHeaders.StrictTransportSecurity, health.Header("Strict-Transport-Security"), "HSTS");
            (await server.SendAsync(HttpMethod.Get, "/api/v1/bootstrap", bearer: issuer.Sign(JwtAlgorithms.ES256, TestIssuer.Claims(world.Clock.UtcNow, "tls-user")))).Ok("bootstrap over HTTPS");
            Check.Equal(400, (await server.SendAsync(HttpMethod.Get, Health, edit: r => r.Headers.Host = "evil.test")).Status, "a foreign Host header over HTTPS");
            Check.Equal(400, (await server.SendAsync(HttpMethod.Get, Health, edit: r => r.Headers.Host = "localhost")).Status, "even localhost is not a configured name");

            int? plainStatus = null;
            using (var plain = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(10) })
            {
                try
                {
                    using var response = await plain.GetAsync(new UriBuilder(Uri.UriSchemeHttp, IPAddress.Loopback.ToString(), server.Port, Health).Uri);
                    plainStatus = (int)response.StatusCode;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    // The TLS endpoint does not speak plain HTTP.
                }
            }

            Check.True(plainStatus is null or >= 400, "plain HTTP on the TLS port is never served: " + plainStatus);
        }

        var now = DateTimeOffset.UtcNow;
        using var clientOnly = TestCertificates.Create(SharedServer.HostName, serverAuth: false);
        using var expired = TestCertificates.Create(SharedServer.HostName, notBefore: now.AddDays(-10), notAfter: now.AddDays(-1));
        using var withoutKey = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(certificate.RawData);
        foreach (var (what, refusedCertificate, message) in new[] { ("a client certificate", clientOnly, "not issued for server authentication"), ("an expired certificate", expired, "is not valid now"), ("a certificate without its key", withoutKey, "has no private key") })
        {
            using var refusedWorld = TestWorld.Create(start: false);
            var error = Check.Throws<ServerConfigurationException>(() => ServerApp.Build(SharedServer.Options(refusedWorld, AuthMode.Jwt, HostMode.InternalShared, jwt, certificate: refusedCertificate)), what);
            Check.True(error.Message.Contains(message, StringComparison.Ordinal), $"{what}: {error.Message}");
            Check.False(Directory.Exists(refusedWorld.DataDirectory), what + ": nothing was written");
        }
    }

    [Spec("HOST-04", "Per-identity rate limiting: 429 with Retry-After and a structured error; other identities, health and static files unaffected")]
    public static async Task RateLimitedPerIdentity()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await SharedServer.StartAsync(SharedServer.Options(world, AuthMode.DevUsers, rateLimit: 2, rateLimitBurst: 3));
        var flood = new List<Reply>();
        for (int i = 0; i < 12; i++)
        {
            flood.Add(await server.SendAsync(HttpMethod.Get, "/api/v1/bootstrap", devUser: "flood"));
        }

        string statuses = string.Join(",", flood.Select(r => r.Status));
        Check.True(flood.Take(3).All(r => r.Status == 200), "the burst is served: " + statuses);
        var limited = flood.Where(r => r.Status == 429).ToList();
        Check.True(limited.Count >= 3, "requests beyond the bucket get 429: " + statuses);
        var first = limited[0];
        Check.True(int.TryParse(first.Header("Retry-After"), out int retry) && retry >= 1, "Retry-After: " + first.Header("Retry-After"));
        Check.Equal("RateLimited", first.ErrorCode, "structured error");
        Check.True(first.Json["error"]!["details"]!["retryAfterSeconds"]!.GetValue<int>() >= 1, "retryAfterSeconds");
        Check.Equal("nosniff", first.Header("X-Content-Type-Options"), "security headers on 429");

        Check.Equal(200, (await server.SendAsync(HttpMethod.Get, "/api/v1/bootstrap", devUser: "calm")).Status, "another identity has its own bucket");
        for (int i = 0; i < 15; i++)
        {
            Check.Equal(200, (await server.SendAsync(HttpMethod.Get, Health)).Status, "health is never limited");
            Check.Equal(200, (await server.SendAsync(HttpMethod.Get, "/js/api.js")).Status, "static files are never limited");
        }

        var anonymous = new List<int>();
        for (int i = 0; i < 12; i++)
        {
            anonymous.Add((await server.SendAsync(HttpMethod.Get, "/api/v1/bootstrap")).Status);
        }

        Check.True(anonymous.Contains(401) && anonymous.Contains(429), "requests without an identity share a smaller bucket: " + string.Join(",", anonymous));
    }

    [Spec("HOST-05", "Environment configuration: DOMINORUSH_* settings form the same fail-closed options as the command line, the command line wins, DOMINORUSH_RNG_KEY supplies the random key without a key file, and the shipped production compose and .env.example start with browser sign-in")]
    public static void EnvironmentConfiguration()
    {
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", "host05-" + Guid.NewGuid().ToString("N")[..8]);
        string[] paths = ["--data", Path.Combine(root, "data"), "--config", Path.Combine(root, "config"), "--webroot", Path.Combine(root, "web")];
        byte[] key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var environment = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["DOMINORUSH_HOST_MODE"] = "InternalShared",
            ["DOMINORUSH_AUTH"] = "jwt",
            ["DOMINORUSH_LISTEN"] = "10.0.0.5:8443",
            ["DOMINORUSH_ALLOWED_HOSTS"] = "game.pilot.internal",
            ["DOMINORUSH_BEHIND_PROXY"] = "yes",
            ["DOMINORUSH_TRUSTED_PROXIES"] = "10.0.0.2",
            ["DOMINORUSH_JWT_ISSUER"] = "spec-issuer",
            ["DOMINORUSH_JWT_AUDIENCE"] = "spec-audience",
            ["DOMINORUSH_JWT_KEYS"] = Path.Combine(root, "jwks.json"),
            ["DOMINORUSH_RATE_LIMIT"] = "12",
            ["DOMINORUSH_RATE_LIMIT_BURST"] = "24",
            ["DOMINORUSH_RNG_KEY"] = Convert.ToBase64String(key),
        };

        var options = ServerOptions.FromArgs([.. paths], environment);
        Check.Equal(HostMode.InternalShared, options.HostMode, "host mode from the environment");
        Check.Equal("game.pilot.internal", string.Join(",", options.AllowedHostNames), "allowed hosts from the environment");
        Check.Equal((12, 24), options.EffectiveRateLimit!.Value, "rate limit from the environment");
        Check.Equal("10.0.0.2", string.Join(",", options.TrustedProxies), "trusted proxy from the environment");
        Check.True(options.RandomKey is { Length: 32 } && options.RandomKey.SequenceEqual(key), "the random key comes from the environment");

        var overridden = ServerOptions.FromArgs([.. paths, "--listen", "10.0.0.6:9443"], environment);
        Check.Equal("10.0.0.6:9443", overridden.Listen!.ToString(), "the command line wins over the environment");

        var badFlag = new Dictionary<string, string?>(environment, StringComparer.Ordinal) { ["DOMINORUSH_BEHIND_PROXY"] = "maybe" };
        Check.Throws<ServerConfigurationException>(() => ServerOptions.FromArgs([.. paths], badFlag), "an unknown boolean is refused");

        var shortKey = new Dictionary<string, string?>(environment, StringComparer.Ordinal) { ["DOMINORUSH_RNG_KEY"] = Convert.ToBase64String(key[..31]) };
        var shortError = Check.Throws<ServerConfigurationException>(() => ServerOptions.FromArgs([.. paths], shortKey), "a short random key is refused");
        Check.True(shortError.Message.Contains("32", StringComparison.Ordinal), shortError.Message);

        var badKey = new Dictionary<string, string?>(environment, StringComparer.Ordinal) { ["DOMINORUSH_RNG_KEY"] = "not base64" };
        Check.Throws<ServerConfigurationException>(() => ServerOptions.FromArgs([.. paths], badKey), "a key that is not base64 is refused");

        // The shipped production files, with only the blanks of .env.example filled in, must start and sign browsers in.
        var shipped = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(Path.Combine(RepoPaths.Root, ".env.example")))
        {
            if (!line.StartsWith('#') && line.Split('=', 2) is [var name, var value])
            {
                shipped[name] = value;
            }
        }

        foreach (string line in File.ReadAllLines(Path.Combine(RepoPaths.Root, "docker-compose.prod.yml")).Select(l => l.Trim()))
        {
            if (line.StartsWith("DOMINORUSH_", StringComparison.Ordinal) && line.Split(": ", 2) is [var name, var value])
            {
                shipped[name] = value.Trim('"').Replace("${DOMAIN}", shipped["DOMAIN"], StringComparison.Ordinal);
            }
        }

        shipped["DOMINORUSH_RNG_KEY"] = Convert.ToBase64String(key);
        shipped["DOMINORUSH_JWT_ISSUER"] = "https://id.example";
        shipped["DOMINORUSH_JWT_AUDIENCE"] = "client-1";
        shipped["DOMINORUSH_OIDC_CLIENT_ID"] = "client-1";
        var production = ServerOptions.FromArgs([.. paths], shipped);
        Check.Equal(AuthMode.Oidc, production.Auth, "the production compose uses the browser sign-in");
        Check.Equal(BffPaths.CallbackPath, production.Jwt!.RedirectUri, "the sign-in callback");
        Check.Equal("openid profile email", string.Join(' ', production.Jwt.Scopes), "the configured scopes");
        Check.Equal("DOMINORUSH_OIDC_CLIENT_SECRET", production.Jwt.ClientSecretVariable, "the client secret variable");

        shipped["DOMINORUSH_AUTH"] = "dev-users";
        Check.Throws<ServerConfigurationException>(() => ServerOptions.FromArgs([.. paths], shipped), "OIDC options without jwt or oidc are still refused");
    }
}

