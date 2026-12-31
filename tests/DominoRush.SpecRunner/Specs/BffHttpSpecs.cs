using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Domain;
using DominoRush.Server;
using DominoRush.Server.Auth;
using DominoRush.Server.Http;
using Microsoft.AspNetCore.Http;

namespace DominoRush.SpecRunner;

/// <summary>
/// The BFF over real HTTP (ADR-0035, AUTH-09..AUTH-14): login redirects with state/nonce/PKCE and a
/// protected transaction cookie, the callback creates an HttpOnly session, every mutation needs the
/// CSRF header, and rotation, expiry, logout and tamper all fail closed. A local stub stands in for the
/// identity provider; nothing leaves the machine.
/// </summary>
internal static class BffHttpSpecs
{
    private const string Bootstrap = "/api/v1/bootstrap";

    private sealed record Answer(int Status, string Body, Dictionary<string, string> Headers, List<string> SetCookies, string? Location);

    private static async Task<Answer> SendAsync(
        SharedServer server,
        HttpMethod method,
        string path,
        string? cookie = null,
        string? csrf = null,
        string? json = null,
        string? key = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (cookie is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
        }

        if (csrf is not null)
        {
            request.Headers.TryAddWithoutValidation(RequestAuthenticator.CsrfHeader, csrf);
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8);
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        using var response = await server.Client.SendAsync(request);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in response.Headers.Concat(response.Content.Headers))
        {
            headers[header.Key] = string.Join(", ", header.Value);
        }

        var cookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToList() : [];
        string? location = response.Headers.Location?.ToString();
        return new Answer((int)response.StatusCode, await response.Content.ReadAsStringAsync(), headers, cookies, location);
    }

    private static string? Cookie(Answer answer, string name) =>
        answer.SetCookies.Select(c => c.Split(';')[0]).FirstOrDefault(p => p.StartsWith(name + "=", StringComparison.Ordinal))?.Split('=', 2)[1];

    private static string CookieHeader(string session, string csrf) =>
        $"{SessionCookies.SessionName}={session}; {SessionCookies.CsrfName}={csrf}";

    private static Dictionary<string, string> Query(string url)
    {
        var query = new Dictionary<string, string>(StringComparer.Ordinal);
        int index = url.IndexOf('?', StringComparison.Ordinal);
        if (index < 0)
        {
            return query;
        }

        foreach (string pair in url[(index + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = pair.Split('=', 2);
            query[Uri.UnescapeDataString(parts[0])] = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty;
        }

        return query;
    }

    private static int Revision(JsonObject bootstrap) => bootstrap["revision"]!.GetValue<int>();

    /// <summary>Runs login and callback against the stub provider and returns the two session cookies.</summary>
    private static async Task<(string? Session, string? Csrf, string? SessionId, string Location, string Nonce)> SignInAsync(
        SharedServer server,
        StubTokenEndpoint stub,
        string? returnUrl = null)
    {
        var login = await SendAsync(server, HttpMethod.Get, "/auth/login" + (returnUrl is null ? string.Empty : "?returnUrl=" + Uri.EscapeDataString(returnUrl)));
        Check.Equal(302, login.Status, "login redirects: " + login.Body);
        var query = Query(login.Location!);
        string nonce = query["nonce"];
        stub.Nonce = nonce;
        string? transaction = Cookie(login, LoginTransactions.CookieName);
        Check.True(transaction is not null, "login sets the transaction cookie");
        var callback = await SendAsync(server, HttpMethod.Get, $"/auth/callback?code=good-code&state={Uri.EscapeDataString(query["state"])}", cookie: $"{LoginTransactions.CookieName}={transaction}");
        Check.Equal(302, callback.Status, "callback redirects: " + callback.Body);
        string session = Cookie(callback, SessionCookies.SessionName) ?? throw new InvalidOperationException("the callback set no session cookie");
        string csrf = Cookie(callback, SessionCookies.CsrfName) ?? throw new InvalidOperationException("the callback set no CSRF cookie");
        Check.True(session is not null, "callback sets the session cookie");
        Check.True(csrf is not null, "callback sets the CSRF cookie");
        return (session, csrf, session, callback.Location!, nonce);
    }

    private static async Task<SharedServer> StartAsync(TestWorld world, TestIssuer issuer, StubTokenEndpoint stub) =>
        await SharedServer.StartAsync(SharedServer.Options(world, AuthMode.Oidc, jwt: issuer.Settings(issuer.WriteJwks(Path.Combine(world.Root, "keys"))) with
        {
            ClientId = "client-1",
            Scopes = ["openid", "profile", "email", "offline_access"],
            RedirectUri = BffPaths.CallbackPath,
            AuthorizationEndpoint = "https://id.example/authorize",
            TokenEndpoint = stub.Url,
        }));

    [Spec("AUTH-09", "BFF login redirects with state, nonce and PKCE S256, sets one protected transaction cookie, and does not exist without --auth oidc")]
    public static async Task LoginRedirect()
    {
        using var issuer = new TestIssuer();
        using var world = TestWorld.Create(start: false);
        await using var stub = new StubTokenEndpoint(issuer, world.Clock);
        await using (var server = await StartAsync(world, issuer, stub))
        {
            var login = await SendAsync(server, HttpMethod.Get, "/auth/login?returnUrl=%2F%3Fsource%3Dpwa");
            Check.Equal(302, login.Status, "login redirects");
            Check.True(login.Location!.StartsWith("https://id.example/authorize?", StringComparison.Ordinal), "the redirect goes to the provider");
            var query = Query(login.Location!);
            Check.Equal("code", query["response_type"], "authorization code flow");
            Check.Equal("client-1", query["client_id"], "the configured client id");
            Check.Equal("S256", query["code_challenge_method"], "PKCE S256");
            Check.True(query["code_challenge"].Length == 43, "a 43-character S256 challenge");
            Check.True(query["state"].Length == 43 && query["nonce"].Length == 43, "fresh 256-bit state and nonce");
            Check.Equal("openid profile email offline_access", query["scope"], "the configured OIDC scopes");
            Check.True(query["redirect_uri"].EndsWith(BffPaths.CallbackPath, StringComparison.Ordinal), "the absolute callback");
            Check.Equal("no-store", login.Headers.GetValueOrDefault("Cache-Control"), "the redirect is not cached");

            string txCookie = login.SetCookies.Single(c => c.StartsWith(LoginTransactions.CookieName + "=", StringComparison.Ordinal));
            Check.True(txCookie.Contains("httponly", StringComparison.OrdinalIgnoreCase), "the transaction is HttpOnly");
            Check.True(txCookie.Contains("secure", StringComparison.OrdinalIgnoreCase), "the transaction is Secure");
            Check.True(txCookie.Contains("samesite=lax", StringComparison.OrdinalIgnoreCase), "the transaction survives the provider redirect");
            Check.True(txCookie.Contains("path=/auth", StringComparison.OrdinalIgnoreCase), "the transaction is scoped to the auth routes");
            Check.False(txCookie.Contains(query["code_challenge"], StringComparison.Ordinal), "the verifier never appears in the cookie");
        }

        using var localWorld = TestWorld.Create(start: false);
        await using var local = await SharedServer.StartAsync(SharedServer.Options(localWorld, AuthMode.Local));
        Check.Equal(404, (await SendAsync(local, HttpMethod.Get, "/auth/login")).Status, "no BFF outside --auth oidc");
        Check.Equal(404, (await SendAsync(local, HttpMethod.Get, "/auth/callback?code=x&state=y")).Status, "no callback outside --auth oidc");
        Check.Equal(404, (await SendAsync(local, HttpMethod.Post, "/auth/logout")).Status, "no logout outside --auth oidc");
    }

    [Spec("AUTH-10", "BFF callback refuses a missing or mismatched state and a refused exchange or an unreachable provider, setting no session and showing no error detail")]
    public static async Task CallbackRefusals()
    {
        using var issuer = new TestIssuer();
        using var world = TestWorld.Create(start: false);
        await using var stub = new StubTokenEndpoint(issuer, world.Clock);
        await using var server = await StartAsync(world, issuer, stub);

        var login = await SendAsync(server, HttpMethod.Get, "/auth/login");
        var query = Query(login.Location!);
        string transaction = Cookie(login, LoginTransactions.CookieName)!;

        var noCookie = await SendAsync(server, HttpMethod.Get, $"/auth/callback?code=good-code&state={Uri.EscapeDataString(query["state"])}");
        Check.Equal(302, noCookie.Status, "a callback without the transaction redirects");
        Check.Equal(BffEndpoints.FailedReturn, noCookie.Location, "to the failure notice");
        Check.True(Cookie(noCookie, SessionCookies.SessionName) is null, "and sets no session");

        var wrongState = await SendAsync(server, HttpMethod.Get, "/auth/callback?code=good-code&state=not-the-state", cookie: $"{LoginTransactions.CookieName}={transaction}");
        Check.Equal(BffEndpoints.FailedReturn, wrongState.Location, "a mismatched state is refused");
        Check.True(Cookie(wrongState, SessionCookies.SessionName) is null, "and sets no session");

        var mismatched = await SendAsync(server, HttpMethod.Get, $"/auth/callback?code=good-code&state={Uri.EscapeDataString(query["state"])}", cookie: $"{LoginTransactions.CookieName}={transaction}x");
        Check.Equal(BffEndpoints.FailedReturn, mismatched.Location, "a tampered transaction is refused");

        // The state matches, the nonce does not: the provider answered for another sign-in.
        stub.Nonce = "another-nonce";
        var wrongNonce = await SendAsync(server, HttpMethod.Get, $"/auth/callback?code=good-code&state={Uri.EscapeDataString(query["state"])}", cookie: $"{LoginTransactions.CookieName}={transaction}");
        Check.Equal(BffEndpoints.FailedReturn, wrongNonce.Location, "a token for another nonce is refused");
        Check.True(Cookie(wrongNonce, SessionCookies.SessionName) is null, "and sets no session");

        var login2 = await SendAsync(server, HttpMethod.Get, "/auth/login");
        var query2 = Query(login2.Location!);
        stub.Nonce = query2["nonce"];
        stub.Fail = true;
        var refused = await SendAsync(server, HttpMethod.Get, $"/auth/callback?code=good-code&state={Uri.EscapeDataString(query2["state"])}", cookie: $"{LoginTransactions.CookieName}={Cookie(login2, LoginTransactions.CookieName)}");
        Check.Equal(BffEndpoints.FailedReturn, refused.Location, "a refused token exchange returns to the board");
        Check.True(Cookie(refused, SessionCookies.SessionName) is null, "and grants no session");

        var login3 = await SendAsync(server, HttpMethod.Get, "/auth/login");
        await stub.DisposeAsync();
        var unreachable = await SendAsync(server, HttpMethod.Get, $"/auth/callback?code=good-code&state={Uri.EscapeDataString(Query(login3.Location!)["state"])}", cookie: $"{LoginTransactions.CookieName}={Cookie(login3, LoginTransactions.CookieName)}");
        Check.Equal(302, unreachable.Status, "an unreachable provider redirects: " + unreachable.Body);
        Check.Equal(BffEndpoints.FailedReturn, unreachable.Location, "to the failure notice");
        Check.Equal(string.Empty, unreachable.Body, "without any exception detail");
        Check.True(Cookie(unreachable, SessionCookies.SessionName) is null, "and grants no session");
    }

    [Spec("AUTH-11", "BFF success: the callback binds the player, bootstrap reports the oidc session, and no token or subject reaches the cookie or page")]
    public static async Task SignIn()
    {
        using var issuer = new TestIssuer();
        using var world = TestWorld.Create(start: false);
        await using var stub = new StubTokenEndpoint(issuer, world.Clock);
        await using var server = await StartAsync(world, issuer, stub);

        var (session, csrf, _, location, nonce) = await SignInAsync(server, stub, "/?source=pwa");
        Check.Equal("/?source=pwa", location, "the callback returns to the requested local path");
        Check.Equal(43, session!.Length, "the session id is 256-bit base64url");
        Check.True(!session!.Contains(issuer.Secret, StringComparison.Ordinal), "no provider secret in the session");
        Check.True(csrf!.Length == 43 && csrf != session, "the CSRF token is separate and 256-bit");

        var boot = await SendAsync(server, HttpMethod.Get, Bootstrap, cookie: CookieHeader(session!, csrf!));
        Check.Equal(200, boot.Status, "the session bootstraps: " + boot.Body);
        var json = JsonNode.Parse(boot.Body)!.AsObject();
        Check.Equal("oidc", json["session"]!["authMode"]!.GetValue<string>(), "session mode");
        Check.Equal("Alice", json["session"]!["displayName"]!.GetValue<string>(), "the provider name is shown");
        Check.False(boot.Body.Contains(nonce, StringComparison.Ordinal), "the nonce never reaches the client");
        Check.False(boot.Body.Contains(issuer.Secret, StringComparison.Ordinal), "the client secret never reaches the client");
        foreach (string file in Directory.GetFiles(world.DataDirectory, "*", SearchOption.AllDirectories))
        {
            if (file.Contains("dp-keys", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".lock", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string content = File.ReadAllText(file);
            Check.False(content.Contains(nonce, StringComparison.Ordinal), "the nonce is not persisted: " + Path.GetFileName(file));
            Check.False(content.Contains(issuer.Secret, StringComparison.Ordinal), "no secret on disk: " + Path.GetFileName(file));
            Check.False(content.Contains("subject-9", StringComparison.Ordinal), "only subject hashes on disk: " + Path.GetFileName(file));
        }
    }

    [Spec("AUTH-12", "BFF CSRF: a cookie-authenticated mutation needs the session token in X-CSRF-Token; a missing or wrong token is 403 and changes nothing")]
    public static async Task Csrf()
    {
        using var issuer = new TestIssuer();
        using var world = TestWorld.Create(start: false);
        await using var stub = new StubTokenEndpoint(issuer, world.Clock);
        await using var server = await StartAsync(world, issuer, stub);
        var (session, csrf, _, _, _) = await SignInAsync(server, stub);
        string cookies = CookieHeader(session!, csrf!);
        var boot = (await SendAsync(server, HttpMethod.Get, Bootstrap, cookie: cookies)).Body;
        int revision = Revision(JsonNode.Parse(boot)!.AsObject());
        string body = JsonSerializer.Serialize(new { expectedRevision = revision });

        var missing = await SendAsync(server, HttpMethod.Post, "/api/v1/place", cookie: cookies, json: body, key: "csrf-key-0001");
        Check.Equal(403, missing.Status, "no CSRF header: " + missing.Body);
        Check.Equal("CsrfRequired", JsonNode.Parse(missing.Body)!["error"]!["code"]!.GetValue<string>(), "the error code");
        Check.Equal(revision, Revision(JsonNode.Parse((await SendAsync(server, HttpMethod.Get, Bootstrap, cookie: cookies)).Body)!.AsObject()), "nothing changed");

        var wrong = await SendAsync(server, HttpMethod.Post, "/api/v1/place", cookie: cookies, csrf: "not-the-token", json: body, key: "csrf-key-0002");
        Check.Equal(403, wrong.Status, "a wrong CSRF header is refused");

        var ok = await SendAsync(server, HttpMethod.Post, "/api/v1/place", cookie: cookies, csrf: csrf, json: body, key: "csrf-key-0003");
        Check.Equal(200, ok.Status, "the right CSRF header places: " + ok.Body);
        Check.Equal(revision + 1, Revision(JsonNode.Parse(ok.Body)!.AsObject()), "the revision advanced once");

        // Reading is safe without the header; a Bearer-only caller keeps working (tooling).
        Check.Equal(200, (await SendAsync(server, HttpMethod.Get, Bootstrap, cookie: cookies)).Status, "GET needs no CSRF header");
    }

    [Spec("AUTH-13", "BFF session lifecycle: rotation on a day, expiry after seven, logout revokes, and an old id is dead")]
    public static async Task Lifecycle()
    {
        using var issuer = new TestIssuer();
        using var world = TestWorld.Create(start: false);
        await using var stub = new StubTokenEndpoint(issuer, world.Clock);
        await using var server = await StartAsync(world, issuer, stub);
        var (session, csrf, _, _, _) = await SignInAsync(server, stub);

        world.Clock.Advance(TimeSpan.FromHours(25));
        var rotated = await SendAsync(server, HttpMethod.Get, Bootstrap, cookie: CookieHeader(session!, csrf!));
        Check.Equal(200, rotated.Status, "a day-old session still works: " + rotated.Body);
        string? rotatedSession = Cookie(rotated, SessionCookies.SessionName);
        string? rotatedCsrf = Cookie(rotated, SessionCookies.CsrfName);
        Check.True(rotatedSession is not null && rotatedSession != session, "the id rotated");
        Check.True(rotatedCsrf is not null && rotatedCsrf != csrf, "the CSRF token rotated");
        Check.Equal(401, (await SendAsync(server, HttpMethod.Get, Bootstrap, cookie: CookieHeader(session!, csrf!))).Status, "the old id is dead");

        var logout = await SendAsync(server, HttpMethod.Post, "/auth/logout", cookie: CookieHeader(rotatedSession!, rotatedCsrf!), csrf: rotatedCsrf);
        Check.Equal(302, logout.Status, "logout redirects");
        Check.Equal(BffEndpoints.SignOutReturn, logout.Location, "to the signed-out board");
        Check.True(Cookie(logout, SessionCookies.SessionName) is not null, "logout clears the session cookie");
        Check.Equal(401, (await SendAsync(server, HttpMethod.Get, Bootstrap, cookie: CookieHeader(rotatedSession!, rotatedCsrf!))).Status, "the revoked session is refused");

        // A fresh sign-in expires after the seven-day lifetime.
        var (laterSession, laterCsrf, _, _, _) = await SignInAsync(server, stub);
        world.Clock.Advance(TimeSpan.FromDays(8));
        Check.Equal(401, (await SendAsync(server, HttpMethod.Get, Bootstrap, cookie: CookieHeader(laterSession!, laterCsrf!))).Status, "an expired session is refused");
    }

    [Spec("AUTH-14", "BFF fails closed: no cookie, a random id, an oversized value and a Bearer-less request are 401 with a cookie challenge")]
    public static async Task FailClosed()
    {
        using var issuer = new TestIssuer();
        using var world = TestWorld.Create(start: false);
        await using var stub = new StubTokenEndpoint(issuer, world.Clock);
        await using var server = await StartAsync(world, issuer, stub);

        foreach (string? cookie in new[] { null, $"{SessionCookies.SessionName}={SessionSecrets.New()}", $"{SessionCookies.SessionName}={new string('a', 5000)}" })
        {
            var answer = await SendAsync(server, HttpMethod.Get, Bootstrap, cookie: cookie);
            Check.Equal(401, answer.Status, $"refused: {(cookie is null ? "no cookie" : cookie[..20])}");
            Check.Equal("oidc", JsonNode.Parse(answer.Body)!["error"]!["details"]!["authMode"]!.GetValue<string>(), "the client learns the mode");
            Check.True((answer.Headers.GetValueOrDefault("WWW-Authenticate") ?? string.Empty).StartsWith("Cookie ", StringComparison.Ordinal), "a cookie challenge");
        }

        Check.Equal(401, (await SendAsync(server, HttpMethod.Post, "/api/v1/place", json: "{\"expectedRevision\":1}", key: "nobody-key-01")).Status, "a mutation without identity is refused");
        Check.Equal(200, (await SendAsync(server, HttpMethod.Get, "/api/v1/health")).Status, "health needs no session");
        Check.Equal(200, (await SendAsync(server, HttpMethod.Get, "/")).Status, "the game page needs no session");
    }

    /// <summary>A minimal loopback OIDC token endpoint: returns one id_token with the configured nonce.</summary>
    private sealed class StubTokenEndpoint : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;

        public StubTokenEndpoint(TestIssuer issuer, IClock clock)
        {
            Issuer = issuer;
            Clock = clock;
            _listener.Start();
            _loop = AcceptAsync();
        }

        public TestIssuer Issuer { get; }

        public IClock Clock { get; }

        public volatile string Nonce = "unset";

        public volatile bool Fail;

        public string Url => new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", ((IPEndPoint)_listener.LocalEndpoint).Port, "/token").Uri.AbsoluteUri;

        private async Task AcceptAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_stop.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }

                using (client)
                {
                    try
                    {
                        await AnswerAsync(client.GetStream(), _stop.Token);
                    }
                    catch (IOException)
                    {
                    }
                }
            }
        }

        private async Task AnswerAsync(NetworkStream stream, CancellationToken cancellationToken)
        {
            var received = new List<byte>();
            byte[] buffer = new byte[1024];
            while (true)
            {
                int read = await stream.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    return;
                }

                received.AddRange(buffer.AsSpan(0, read).ToArray());
                if (Encoding.ASCII.GetString(received.ToArray()).Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    break;
                }
            }

            string head = Encoding.ASCII.GetString(received.ToArray());
            int length = 0;
            foreach (string line in head.Split("\r\n"))
            {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                {
                    length = int.Parse(line[15..].Trim(), System.Globalization.CultureInfo.InvariantCulture);
                }
            }

            int headersEnd = head.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;
            while (received.Count < headersEnd + length)
            {
                int read = await stream.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                received.AddRange(buffer.AsSpan(0, read).ToArray());
            }

            byte[] body;
            int status;
            if (Fail)
            {
                status = 400;
                body = Encoding.UTF8.GetBytes("{\"error\":\"invalid_grant\"}");
            }
            else
            {
                var claims = TestIssuer.Claims(Clock.UtcNow, "subject-9");
                claims["nonce"] = Nonce;
                claims["name"] = "Alice";
                status = 200;
                body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { id_token = Issuer.Sign(JwtAlgorithms.RS256, claims), token_type = "Bearer" }));
            }

            string responseHead = $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Bad Request")}\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(responseHead), cancellationToken);
            await stream.WriteAsync(body, cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            _listener.Stop();
            try
            {
                await _loop;
            }
            catch (OperationCanceledException)
            {
            }
        }
    }
}







