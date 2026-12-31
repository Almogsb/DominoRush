using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Domain;
using Microsoft.AspNetCore.DataProtection;

namespace DominoRush.Server.Auth;

/// <summary>
/// The server-side authorization-code + PKCE flow (ADR-0035). The browser never sees a token: the
/// server creates the state, nonce and verifier, keeps them in a protected transaction cookie, exchanges
/// the code itself, validates the id token with <see cref="JwtValidator"/> and returns an identity.
/// </summary>
public sealed record LoginTransaction(string State, string Nonce, string Verifier, string ReturnUrl, DateTimeOffset ExpiresAt);

/// <summary>A validated sign-in: the subject to bind and a display-friendly name (never a token).</summary>
public sealed record OidcSignIn(string Subject, string DisplayName);

/// <summary>The result of starting a sign-in: the redirect to the provider and the transaction to keep.</summary>
public sealed record LoginRedirect(string AuthorizeUrl, LoginTransaction Transaction);

/// <summary>A protected, short-lived transaction cookie. A tampered or expired value is refused.</summary>
public sealed class LoginTransactions(IDataProtectionProvider provider, IClock clock)
{
    public const string CookieName = "dr_tx";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    // The injected clock owns expiry: protecting with the provider's real-clock time limit would refuse a
    // transaction whenever the host clock and the injected clock differ (specs, scheduled tasks).
    private readonly IDataProtector _protector = provider.CreateProtector("DominoRush.Auth.Transaction");

    public string Protect(LoginTransaction transaction) =>
        _protector.Protect(JsonSerializer.Serialize(transaction));

    public LoginTransaction? Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 4096)
        {
            return null;
        }

        try
        {
            var transaction = JsonSerializer.Deserialize<LoginTransaction>(_protector.Unprotect(value));
            if (transaction is null
                || transaction.ExpiresAt <= clock.UtcNow
                || transaction.State.Length is < 32 or > 128
                || transaction.Nonce.Length is < 32 or > 128
                || transaction.Verifier.Length is < 43 or > 128
                || !BffPaths.IsSafeReturnUrl(transaction.ReturnUrl))
            {
                return null;
            }

            return transaction;
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
public static class BffPaths
{
    public const string CallbackPath = "/auth/callback";

    /// <summary>Only a path on this site: no scheme, no host, no protocol-relative form, no auth route.</summary>
    public static bool IsSafeReturnUrl(string? url) =>
        url is { Length: >= 1 and <= 512 }
        && url[0] == '/'
        && !url.StartsWith("//", StringComparison.Ordinal)
        && !url.StartsWith("/\\", StringComparison.Ordinal)
        && !url.StartsWith("/auth", StringComparison.OrdinalIgnoreCase)
        && !url.Contains('\r', StringComparison.Ordinal)
        && !url.Contains('\n', StringComparison.Ordinal);

    public static string ReturnUrlOrRoot(string? candidate) => IsSafeReturnUrl(candidate) ? candidate! : "/";
}

public static class Pkce
{
    /// <summary>A verifier is 32 random bytes base64url (43 characters) and the challenge is S256.</summary>
    public static string NewVerifier() => SessionSecrets.New();

    public static string Challenge(string verifier) =>
        SessionSecrets.Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
}

/// <summary>
/// Discovery and the code exchange. Endpoints may be configured explicitly (tests, pinned tenants) or
/// discovered once from the issuer. Every URL must be absolute http(s), without embedded credentials.
/// </summary>
public sealed class OidcClient(
    string issuer,
    string? clientId,
    string? clientSecret,
    string? authorizeEndpoint,
    string? tokenEndpoint,
    JwtValidator validator,
    HttpClient http,
    ILogger logger)
{
    private static readonly TimeSpan DiscoveryLifetime = TimeSpan.FromHours(1);

    private OidcEndpoints? _cached;
    private DateTimeOffset _cachedAt;

    public IReadOnlyList<string> Scopes { get; init; } = ["openid", "profile", "email"];

    /// <summary>Creates the state, nonce, verifier and redirect; the caller stores the transaction cookie.</summary>
    public async Task<LoginRedirect> BeginAsync(string redirectUri, string? returnUrl, CancellationToken cancellationToken)
    {
        var endpoints = await DiscoverAsync(cancellationToken);
        string state = SessionSecrets.New();
        string nonce = SessionSecrets.New();
        string verifier = Pkce.NewVerifier();
        var transaction = new LoginTransaction(
            state,
            nonce,
            verifier,
            BffPaths.ReturnUrlOrRoot(returnUrl),
            DateTimeOffset.UtcNow + LoginTransactions.Lifetime);

        var query = new Dictionary<string, string?>
        {
            ["response_type"] = "code",
            ["client_id"] = clientId!,
            ["redirect_uri"] = redirectUri,
            ["scope"] = string.Join(' ', Scopes),
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge"] = Pkce.Challenge(verifier),
            ["code_challenge_method"] = "S256",
        };
        var builder = new UriBuilder(endpoints.Authorization);
        string existing = builder.Query.TrimStart('?');
        string added = string.Join('&', query
            .Where(pair => !string.IsNullOrEmpty(pair.Value))
            .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}"));
        builder.Query = existing.Length == 0 ? added : existing + "&" + added;
        return new LoginRedirect(builder.Uri.AbsoluteUri, transaction);
    }

    /// <summary>Exchanges the code, validates the id token and its nonce, and returns the subject.</summary>
    public async Task<OidcSignIn?> CompleteAsync(string code, string redirectUri, LoginTransaction transaction, CancellationToken cancellationToken)
    {
        var endpoints = await DiscoverAsync(cancellationToken);
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["client_id"] = clientId!,
            ["code_verifier"] = transaction.Verifier,
        };
        if (!string.IsNullOrEmpty(clientSecret))
        {
            form["client_secret"] = clientSecret!;
        }

        JsonObject? body;
        using (var response = await http.PostAsync(endpoints.Token, new FormUrlEncodedContent(form), cancellationToken))
        {
            if (!response.IsSuccessStatusCode)
            {
                logger.LogInformation("OIDC token exchange refused with HTTP {Status}.", (int)response.StatusCode);
                return null;
            }

            body = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken);
        }

        if (body?["id_token"] is not JsonValue tokenValue || !tokenValue.TryGetValue(out string? idToken) || string.IsNullOrEmpty(idToken))
        {
            logger.LogInformation("OIDC token response carried no id_token.");
            return null;
        }

        var result = validator.Validate(idToken);
        if (!result.IsValid || result.Subject is null)
        {
            logger.LogInformation("OIDC id_token refused: {Failure}.", result.Failure);
            return null;
        }

        if (!NonceMatches(idToken, transaction.Nonce))
        {
            logger.LogInformation("OIDC id_token nonce did not match the transaction.");
            return null;
        }

        string name = DisplayNameOf(idToken, result.Subject);
        return new OidcSignIn(result.Subject, name);
    }

    public async Task<OidcEndpoints> DiscoverAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(authorizeEndpoint) && !string.IsNullOrEmpty(tokenEndpoint))
        {
            return new OidcEndpoints(RequireAbsolute(authorizeEndpoint!), RequireAbsolute(tokenEndpoint!));
        }

        if (_cached is { } cached && DateTimeOffset.UtcNow - _cachedAt < DiscoveryLifetime)
        {
            return cached;
        }

        string discovery = issuer.TrimEnd('/') + "/.well-known/openid-configuration";
        RequireAbsolute(discovery);
        JsonObject? document;
        using (var response = await http.GetAsync(discovery, cancellationToken))
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"OIDC discovery at the issuer failed with HTTP {(int)response.StatusCode}.");
            }

            document = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken);
        }

        string? authorization = document?["authorization_endpoint"]?.GetValue<string>();
        string? token = document?["token_endpoint"]?.GetValue<string>();
        if (authorization is null || token is null)
        {
            throw new InvalidOperationException("OIDC discovery did not name an authorization and a token endpoint.");
        }

        _cached = new OidcEndpoints(RequireAbsolute(authorization), RequireAbsolute(token));
        _cachedAt = DateTimeOffset.UtcNow;
        return _cached;
    }

    private static string RequireAbsolute(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidOperationException("An OIDC endpoint must be an absolute http(s) URL without credentials.");
        }

        return uri.AbsoluteUri;
    }

    private static bool NonceMatches(string token, string expected)
    {
        string[] parts = token.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        try
        {
            byte[] payload = Base64UrlDecode(parts[1]);
            var claims = JsonNode.Parse(payload) as JsonObject;
            string? nonce = claims?["nonce"]?.GetValue<string>();
            if (nonce is null)
            {
                return false;
            }

            byte[] left = Encoding.UTF8.GetBytes(nonce);
            byte[] right = Encoding.UTF8.GetBytes(expected);
            return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
        }
        catch (FormatException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string DisplayNameOf(string token, string subject)
    {
        try
        {
            string[] parts = token.Split('.');
            var claims = parts.Length == 3 ? JsonNode.Parse(Base64UrlDecode(parts[1])) as JsonObject : null;
            foreach (string key in new[] { "preferred_username", "name", "email" })
            {
                if (claims?[key] is JsonValue value && value.TryGetValue(out string? name)
                    && !string.IsNullOrWhiteSpace(name) && name.Length <= 60 && !name.Any(char.IsControl))
                {
                    return name;
                }
            }
        }
        catch (FormatException)
        {
        }
        catch (JsonException)
        {
        }

        return "Player " + (subject.Length > 6 ? subject[^6..] : subject);
    }

    private static byte[] Base64UrlDecode(string value)
    {
        string padded = value.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch { 2 => "==", 3 => "=", _ => string.Empty };
        return Convert.FromBase64String(padded);
    }
}

public sealed record OidcEndpoints(string Authorization, string Token);





