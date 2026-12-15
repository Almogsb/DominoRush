using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Domain;
using DominoRush.Server.Auth;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace DominoRush.SpecRunner;

/// <summary>
/// The server-side OIDC flow (ADR-0035): PKCE, the protected transaction, discovery and the code
/// exchange. A sign-in is only accepted when the id token validates and its nonce is the one this
/// server generated; the browser never sees a token.
/// </summary>
internal static class OidcFlowSpecs
{
    private sealed class StubHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(request.RequestUri!.AbsoluteUri + "|" + body);
            return respond(request, body);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Spec("AUTH-16", "OIDC BFF flow: PKCE S256, a protected single-use transaction, discovery, and a code exchange accepted only with a valid id token and nonce")]
    public static async Task FlowPrimitives()
    {
        var clock = new FakeClock(TestWorld.Epoch);
        using var issuer = new TestIssuer();
        var validator = issuer.Validator(clock);

        // PKCE: 32 random bytes, S256 challenge of the verifier.
        string verifier = Pkce.NewVerifier();
        Check.Equal(43, verifier.Length, "the verifier is 43 base64url characters");
        string expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Check.Equal(expected, Pkce.Challenge(verifier), "the challenge is the S256 digest");

        // The transaction cookie is protected, expires and refuses tampering.
        string keyDirectory = Path.Combine(Path.GetTempPath(), "dr-tx-" + Guid.NewGuid().ToString("N"));
        var keys = DataProtectionProvider.Create(new DirectoryInfo(keyDirectory));
        var transactions = new LoginTransactions(keys, clock);
        var transaction = new LoginTransaction("state-0123456789abcdef0123456789abcdef", "nonce-0123456789abcdef0123456789abc", verifier, "/?source=pwa", clock.UtcNow + TimeSpan.FromMinutes(10));
        string cookie = transactions.Protect(transaction);
        Check.True(cookie.Length > 100, "the cookie is opaque and long");
        Check.False(cookie.Contains(transaction.Verifier, StringComparison.Ordinal), "the verifier never appears in clear text");
        string plain = JsonSerializer.Serialize(transaction);
        var back = JsonSerializer.Deserialize<LoginTransaction>(plain);
        Check.Equal(transaction.State, back?.State, "a plain JSON round trip keeps the state");
        var restored = transactions.Unprotect(cookie);
        Check.Equal(transaction.State, restored?.State, "the state survives the round trip");
        Check.Equal(transaction.Nonce, restored?.Nonce, "the nonce survives");
        Check.Equal(transaction.Verifier, restored?.Verifier, "the verifier survives");
        Check.Equal("/?source=pwa", restored?.ReturnUrl, "the return path survives");
        Check.True(transactions.Unprotect(cookie + "x") is null, "a tampered cookie is refused");

        clock.Advance(TimeSpan.FromMinutes(11));
        Check.True(transactions.Unprotect(cookie) is null, "an expired transaction is refused");
        clock.Advance(TimeSpan.FromMinutes(-11));

        foreach (string unsafeUrl in new[] { "https://evil.example/", "//evil.example/", "/\\evil", "/auth/login", "/a\nb", "" })
        {
            Check.False(BffPaths.IsSafeReturnUrl(unsafeUrl), $"the return path refuses '{unsafeUrl.Replace("\n", "\\n")}'");
        }
        Check.True(BffPaths.IsSafeReturnUrl("/?source=pwa"), "a local path is allowed");
        Check.Equal("/", BffPaths.ReturnUrlOrRoot("https://evil.example/"), "an unsafe return path falls back to the board");

        // Discovery and the exchange share one HTTP client. Explicit endpoints avoid a network call.
        string? authorize = "https://id.example/authorize";
        string? token = "https://id.example/token";
        string expectedNonce = "unset";
        var handler = new StubHandler((request, body) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal))
            {
                return Json("""{"authorization_endpoint":"https://id.example/authorize","token_endpoint":"https://id.example/token"}""");
            }

            var claims = TestIssuer.Claims(clock.UtcNow, "subject-9");
            claims["nonce"] = body.Contains("code=good-code", StringComparison.Ordinal) ? expectedNonce : "wrong-nonce";
            claims["name"] = "Alice";
            return Json(JsonSerializer.Serialize(new { id_token = issuer.Sign(JwtAlgorithms.RS256, claims), token_type = "Bearer" }));
        });

        var oidc = new OidcClient("https://id.example", "client-1", null, authorize, token, validator, new HttpClient(handler), NullLogger.Instance);
        var redirect = await oidc.BeginAsync("https://game.example/auth/callback", "/?source=pwa", CancellationToken.None);
        Check.True(redirect.AuthorizeUrl.StartsWith("https://id.example/authorize?", StringComparison.Ordinal), "the redirect goes to the provider");
        foreach (string parameter in new[] { "response_type=code", "client_id=client-1", "code_challenge_method=S256", "redirect_uri=https%3A%2F%2Fgame.example%2Fauth%2Fcallback", "state=", "nonce=", "code_challenge=" })
        {
            Check.True(redirect.AuthorizeUrl.Contains(parameter, StringComparison.Ordinal), $"the redirect carries {parameter}");
        }
        Check.True(!redirect.AuthorizeUrl.Contains(redirect.Transaction.Verifier, StringComparison.Ordinal), "the verifier never leaves the server");

        expectedNonce = redirect.Transaction.Nonce;
        var signIn = await oidc.CompleteAsync("good-code", "https://game.example/auth/callback", redirect.Transaction, CancellationToken.None);
        Check.Equal("subject-9", signIn?.Subject, "the id token subject is the identity");
        Check.Equal("Alice", signIn?.DisplayName, "the display name comes from the id token");
        Check.True(handler.Requests[^1].Contains("code_verifier=" + redirect.Transaction.Verifier, StringComparison.Ordinal), "the exchange sends the PKCE verifier");
        Check.True(handler.Requests[^1].Contains("grant_type=authorization_code", StringComparison.Ordinal), "the exchange is an authorization_code grant");

        var withWrongNonce = new LoginTransaction(redirect.Transaction.State, "the-nonce-0123456789abcdef0123456789", redirect.Transaction.Verifier, "/", clock.UtcNow + TimeSpan.FromMinutes(10));
        Check.True(await oidc.CompleteAsync("good-code", "https://game.example/auth/callback", withWrongNonce, CancellationToken.None) is null, "a token for another nonce is refused");

        var rejecting = new StubHandler((_, _) => Json("""{"error":"invalid_grant"}""", HttpStatusCode.BadRequest));
        var rejectingOidc = new OidcClient("https://id.example", "client-1", null, authorize, token, validator, new HttpClient(rejecting), NullLogger.Instance);
        Check.True(await rejectingOidc.CompleteAsync("good-code", "https://game.example/auth/callback", redirect.Transaction, CancellationToken.None) is null, "a refused exchange returns no identity");

        var noToken = new StubHandler((_, _) => Json("""{"token_type":"Bearer"}"""));
        var noTokenOidc = new OidcClient("https://id.example", "client-1", null, authorize, token, validator, new HttpClient(noToken), NullLogger.Instance);
        Check.True(await noTokenOidc.CompleteAsync("good-code", "https://game.example/auth/callback", redirect.Transaction, CancellationToken.None) is null, "a response without an id_token returns no identity");

        var discovery = new StubHandler((_, _) => Json("""{"authorization_endpoint":"https://id.example/authorize","token_endpoint":"https://id.example/token"}"""));
        var discoverOidc = new OidcClient("https://id.example", "client-1", null, null, null, validator, new HttpClient(discovery), NullLogger.Instance);
        var found = await discoverOidc.DiscoverAsync(CancellationToken.None);
        Check.Equal("https://id.example/authorize", found.Authorization, "discovery finds the authorization endpoint");
        Check.Equal("https://id.example/token", found.Token, "discovery finds the token endpoint");
        Check.Equal(1, discovery.Requests.Count, "discovery is cached in the client");

        var unsafeDiscovery = new StubHandler((_, _) => Json("""{"authorization_endpoint":"javascript:alert(1)","token_endpoint":"https://id.example/token"}"""));
        var unsafeOidc = new OidcClient("https://id.example", "client-1", null, null, null, validator, new HttpClient(unsafeDiscovery), NullLogger.Instance);
        await Check.ThrowsAsync<InvalidOperationException>(() => unsafeOidc.DiscoverAsync(CancellationToken.None), "a non-http endpoint is refused");

        Directory.Delete(keyDirectory, recursive: true);
    }
}




