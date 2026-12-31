using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using DominoRush.Domain;
using DominoRush.Server.Auth;

namespace DominoRush.Server;

/// <summary>Spec 8.5 host modes. <c>ExternalProduction</c> is out of scope and deliberately not representable.</summary>
public enum HostMode
{
    /// <summary>Kestrel on loopback only, no domain, no TLS (the default).</summary>
    LocalPrototype,

    /// <summary>A shared server on an internal network: bearer tokens, TLS, explicit host names and rate limits (ADR-0013).</summary>
    InternalShared,
}

/// <summary>How a request names its player (ADR-0013).</summary>
public enum AuthMode
{
    /// <summary>One local player (<c>local-player.json</c>), no authentication: LocalPrototype only.</summary>
    Local,

    /// <summary>Several players on loopback, chosen by the <c>X-Dev-User</c> header: local pilots and load tests only.</summary>
    DevUsers,

    /// <summary>Bearer access tokens validated by the built-in <see cref="JwtValidator"/>.</summary>
    Jwt,

    /// <summary>Server-side OIDC authorization code + PKCE with an HttpOnly session cookie (ADR-0035).</summary>
    Oidc,
}

public static class AuthModes
{
    public const string Local = "local";
    public const string DevUsers = "dev-users";
    public const string Jwt = "jwt";
    public const string Oidc = "oidc";

    public static string Name(AuthMode mode) => mode switch
    {
        AuthMode.DevUsers => DevUsers,
        AuthMode.Jwt => Jwt,
        AuthMode.Oidc => Oidc,
        _ => Local,
    };
}

/// <summary>A start-up argument or setting that the server refuses: the process prints the message and exits, failing closed.</summary>
public sealed class ServerConfigurationException(string message) : ArgumentException(message);

/// <param name="Issuer">Compared exactly with <c>iss</c>.</param>
/// <param name="Audience">Must be one of the values of <c>aud</c>.</param>
public sealed record JwtSettings(string Issuer, string Audience)
{
    /// <summary>JSON Web Key Set file with the issuer's public signing keys (RS256, ES256); read locally, never fetched.</summary>
    public string? KeysFile { get; init; }

    /// <summary>Name of the environment variable that holds the HS256 secret (at least 32 bytes); the secret is never an argument.</summary>
    public string? Hs256SecretVariable { get; init; }

    /// <summary>Public OIDC client id for the browser authorization-code + PKCE flow.</summary>
    public string? ClientId { get; init; }

    public IReadOnlyList<string> Scopes { get; init; } = ["openid", "profile", "email"];

    public string RedirectUri { get; init; } = "/auth/callback.html";

    /// <summary>Optional explicit endpoints; without them the browser uses OIDC discovery at the issuer.</summary>
    public string? AuthorizationEndpoint { get; init; }

    public string? TokenEndpoint { get; init; }

    /// <summary>The allowlist (RS256, ES256, HS256); empty means every algorithm with configured key material.</summary>
    public IReadOnlyList<string> Algorithms { get; init; } = [];

    /// <summary>Name of the environment variable that holds the OIDC client secret (server-side exchange only; never an argument or a file).</summary>
    public string? ClientSecretVariable { get; init; }
}

public sealed partial class ServerOptions
{
    /// <summary>Per identity in InternalShared unless --rate-limit says otherwise: 10 requests per second, bursts of 30.</summary>
    public const int DefaultSharedRatePerSecond = 10;

    public HostMode HostMode { get; init; } = HostMode.LocalPrototype;

    public AuthMode Auth { get; init; } = AuthMode.Local;

    /// <summary>InternalShared: the address and port to bind (port 0 picks a free port, for the spec runner).</summary>
    public IPEndPoint? Listen { get; init; }

    /// <summary>InternalShared: the DNS names (or addresses) clients use; every other Host header is refused.</summary>
    public IReadOnlyList<string> AllowedHostNames { get; init; } = [];

    /// <summary>InternalShared TLS from the Windows certificate store (SHA-1 thumbprint, 40 hex digits).</summary>
    public string? TlsCertificateThumbprint { get; init; }

    public StoreLocation TlsCertificateStore { get; init; } = StoreLocation.LocalMachine;

    /// <summary>InternalShared TLS from a PKCS#12 file outside the repository, data, config and web root directories.</summary>
    public string? TlsPfxFile { get; init; }

    /// <summary>Name of the environment variable that holds the PFX password; the password is never an argument or a file.</summary>
    public string? TlsPfxPasswordVariable { get; init; }

    /// <summary>InternalShared TLS with an in-memory certificate (spec runner only; never from arguments).</summary>
    public X509Certificate2? TlsCertificate { get; init; }

    /// <summary>InternalShared: TLS is terminated by a trusted proxy or gateway that forwards plain HTTP from <see cref="TrustedProxies"/>.</summary>
    public bool BehindProxy { get; init; }

    public IReadOnlyList<IPAddress> TrustedProxies { get; init; } = [];

    public JwtSettings? Jwt { get; init; }

    /// <summary>Requests per second per identity (token bucket); null is the mode default (off in LocalPrototype).</summary>
    public int? RateLimitPerSecond { get; init; }

    /// <summary>Bucket size; null is three times the rate, at least 10.</summary>
    public int? RateLimitBurst { get; init; }

    /// <summary>The per-identity limit in force, or null when rate limiting is off.</summary>
    public (int PerSecond, int Burst)? EffectiveRateLimit
    {
        get
        {
            int rate = RateLimitPerSecond ?? (HostMode == HostMode.InternalShared ? DefaultSharedRatePerSecond : 0);
            return rate <= 0 ? null : (rate, RateLimitBurst ?? Math.Max(10, rate * 3));
        }
    }

    /// <summary>
    /// Refuses every combination that is not safe or not meaningful (ADR-0013): InternalShared needs <c>--auth jwt</c>,
    /// exactly one TLS option, explicit host names and a listen address, and refuses the dev sandbox and the admin
    /// endpoints; the InternalShared options are refused in LocalPrototype; dev-users never leaves LocalPrototype.
    /// </summary>
    public void Validate()
    {
        if (!Enum.IsDefined(HostMode) || !Enum.IsDefined(Auth))
        {
            throw new ServerConfigurationException("Unknown host or authentication mode.");
        }

        if (HostMode == HostMode.LocalPrototype)
        {
            RefuseOutsideShared(Listen is not null, "--listen");
            RefuseOutsideShared(AllowedHostNames.Count > 0, "--allowed-hosts");
            RefuseOutsideShared(TlsCertificateThumbprint is not null || TlsCertificate is not null, "--tls-cert-thumbprint");
            RefuseOutsideShared(TlsPfxFile is not null || TlsPfxPasswordVariable is not null, "--tls-pfx");
            RefuseOutsideShared(BehindProxy || TrustedProxies.Count > 0, "--behind-proxy and --trusted-proxy");
        }
        else
        {
            ValidateInternalShared();
        }

        if (Auth is AuthMode.Jwt or AuthMode.Oidc)
        {
            if (Jwt is null)
            {
                throw new ServerConfigurationException($"--auth {AuthModes.Name(Auth)} requires --jwt-issuer, --jwt-audience and key material (--jwt-keys or --jwt-hs256-secret-env).");
            }

            if (Jwt.KeysFile is null && Jwt.Hs256SecretVariable is null)
            {
                throw new ServerConfigurationException($"--auth {AuthModes.Name(Auth)} requires --jwt-keys (RS256, ES256) or --jwt-hs256-secret-env (HS256).");
            }

            if (Jwt.Hs256SecretVariable is { } variable && !IsVariableName(variable))
            {
                throw new ServerConfigurationException("--jwt-hs256-secret-env must name an environment variable (letters, digits and '_').");
            }

            if (Jwt.Algorithms.Any(a => !JwtAlgorithms.Supported.Contains(a)) || Jwt.Algorithms.Distinct().Count() != Jwt.Algorithms.Count)
            {
                throw new ServerConfigurationException("--jwt-algorithms accepts RS256, ES256 and HS256, each at most once.");
            }

            if (Jwt.ClientSecretVariable is { } secretVariable && !IsVariableName(secretVariable))
            {
                throw new ServerConfigurationException("--oidc-client-secret-env must name an environment variable (letters, digits and '_').");
            }

            if (Auth == AuthMode.Oidc)
            {
                if (Jwt.ClientId is not { Length: > 0 })
                {
                    throw new ServerConfigurationException("--auth oidc requires --oidc-client-id.");
                }

                if (Jwt.RedirectUri != BffPaths.CallbackPath)
                {
                    throw new ServerConfigurationException("--oidc-redirect-uri must be the local callback path /auth/callback.");
                }

                if (Jwt.AuthorizationEndpoint is null != Jwt.TokenEndpoint is null)
                {
                    throw new ServerConfigurationException("--oidc-authorize-endpoint and --oidc-token-endpoint go together; omit both to use issuer discovery.");
                }
            }
        }
        else if (Jwt is not null)
        {
            throw new ServerConfigurationException("The --jwt-* and --oidc-* options require --auth jwt or --auth oidc.");
        }

        if (RateLimitPerSecond is < 0 or > 100_000)
        {
            throw new ServerConfigurationException("--rate-limit must be between 0 (off, LocalPrototype only) and 100000 requests per second.");
        }

        if (RateLimitBurst is { } burst && (burst is < 1 or > 1_000_000 || EffectiveRateLimit is null || burst < EffectiveRateLimit.Value.PerSecond))
        {
            throw new ServerConfigurationException("--rate-limit-burst needs rate limiting and must be at least the rate (at most 1000000).");
        }
    }

    private void ValidateInternalShared()
    {
        if (Auth is not (AuthMode.Jwt or AuthMode.Oidc))
        {
            throw new ServerConfigurationException("InternalShared requires --auth jwt or --auth oidc: 'local' and 'dev-users' do not authenticate anyone and are for LocalPrototype on loopback only.");
        }

        if (DevMode || EnableDevAdmin || DevConfigFile is not null)
        {
            throw new ServerConfigurationException("InternalShared refuses --dev, --dev-admin and --dev-config: the dev sandbox and the admin endpoints are local development tools.");
        }

        if (Listen is null)
        {
            throw new ServerConfigurationException("InternalShared requires --listen <address>:<port> (the interface clients or the proxy connect to).");
        }

        if (AllowedHostNames.Count == 0)
        {
            throw new ServerConfigurationException("InternalShared requires --allowed-hosts with the server's DNS name(s); every other Host header is refused.");
        }

        foreach (string host in AllowedHostNames)
        {
            if (!IsHostName(host))
            {
                throw new ServerConfigurationException($"--allowed-hosts: '{Shorten(host)}' is not a host name; give exact DNS names or addresses without ports or wildcards.");
            }
        }

        int tlsOptions = (TlsCertificateThumbprint is not null ? 1 : 0) + (TlsPfxFile is not null ? 1 : 0) + (TlsCertificate is not null ? 1 : 0) + (BehindProxy ? 1 : 0);
        if (tlsOptions != 1)
        {
            throw new ServerConfigurationException(
                "InternalShared requires exactly one way to provide TLS: --tls-cert-thumbprint (Windows certificate store), --tls-pfx with --tls-pfx-password-env, "
                + "or --behind-proxy with --trusted-proxy (TLS terminated by an approved gateway).");
        }

        if (TlsCertificateThumbprint is { } thumbprint && !(thumbprint.Length == 40 && thumbprint.All(char.IsAsciiHexDigit)))
        {
            throw new ServerConfigurationException("--tls-cert-thumbprint must be the 40 hexadecimal digits of the certificate's SHA-1 thumbprint.");
        }

        if (TlsPfxFile is not null != TlsPfxPasswordVariable is not null)
        {
            throw new ServerConfigurationException("--tls-pfx and --tls-pfx-password-env go together: the PFX password is read only from that environment variable.");
        }

        if (TlsPfxPasswordVariable is { } variable && !IsVariableName(variable))
        {
            throw new ServerConfigurationException("--tls-pfx-password-env must name an environment variable (letters, digits and '_').");
        }

        if (BehindProxy != TrustedProxies.Count > 0)
        {
            throw new ServerConfigurationException("--behind-proxy and --trusted-proxy go together: forwarded headers are accepted only from the listed proxy addresses.");
        }

        if (RateLimitPerSecond == 0)
        {
            throw new ServerConfigurationException("InternalShared always limits requests per identity; --rate-limit must be at least 1.");
        }
    }

    private static void RefuseOutsideShared(bool given, string option)
    {
        if (given)
        {
            throw new ServerConfigurationException($"{option} requires --host-mode InternalShared; LocalPrototype listens on loopback only.");
        }
    }

    internal static bool IsVariableName(string name) =>
        name is { Length: >= 1 and <= 128 } && (char.IsAsciiLetter(name[0]) || name[0] == '_') && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>A DNS name, an IPv4 address or a bracketed IPv6 address; no port, no wildcard.</summary>
    internal static bool IsHostName(string host)
    {
        if (host.Length is 0 or > 253 || host.Contains('*', StringComparison.Ordinal))
        {
            return false;
        }

        if (host.StartsWith('[') && host.EndsWith(']'))
        {
            return Uri.CheckHostName(host[1..^1]) == UriHostNameType.IPv6;
        }

        return Uri.CheckHostName(host) is UriHostNameType.Dns or UriHostNameType.IPv4;
    }

    private static string Shorten(string text) => text.Length > 60 ? text[..60] : text;
}

/// <summary>The InternalShared and authentication arguments of <see cref="ServerOptions.FromArgs"/>.</summary>
internal sealed class SharedHostArguments
{
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

    public HostMode HostMode { get; private set; } = HostMode.LocalPrototype;

    public AuthMode Auth { get; private set; } = AuthMode.Local;

    public IPEndPoint? Listen { get; private set; }

    public List<string> AllowedHosts { get; } = [];

    public string? Thumbprint { get; private set; }

    public StoreLocation? Store { get; private set; }

    public string? Pfx { get; private set; }

    public string? PfxPasswordVariable { get; private set; }

    public bool BehindProxy { get; private set; }
    public string? OidcClientId { get; private set; }
    public List<string> OidcScopes { get; } = [];
    public string? OidcRedirectUri { get; private set; }
    public string? OidcAuthorizeEndpoint { get; private set; }
    public string? OidcTokenEndpoint { get; private set; }
    public string? OidcClientSecretVariable { get; private set; }

    public List<IPAddress> TrustedProxies { get; } = [];

    public string? JwtIssuer { get; private set; }

    public string? JwtAudience { get; private set; }

    public string? JwtKeys { get; private set; }

    public string? JwtSecretVariable { get; private set; }

    public List<string> JwtAlgorithms { get; } = [];

    public int? RateLimit { get; private set; }

    public int? RateLimitBurst { get; private set; }

    public const string Usage =
        "--host-mode LocalPrototype|InternalShared, --auth local|dev-users|jwt|oidc, --listen, --allowed-hosts, --tls-cert-thumbprint, --tls-cert-store, "
        + "--tls-pfx, --tls-pfx-password-env, --behind-proxy, --trusted-proxy, --jwt-issuer, --jwt-audience, --jwt-keys, --jwt-hs256-secret-env, "
        + "--jwt-algorithms, --oidc-client-id, --oidc-scopes, --oidc-redirect-uri, --oidc-authorize-endpoint, --oidc-token-endpoint, --oidc-client-secret-env, --rate-limit or --rate-limit-burst";

    public bool TryParse(string[] args, ref int index)
    {
        string option = args[index];
        switch (option)
        {
            case "--host-mode":
                HostMode = Value(args, ref index) switch
                {
                    "LocalPrototype" => HostMode.LocalPrototype,
                    "InternalShared" => HostMode.InternalShared,
                    var other => throw new ServerConfigurationException($"--host-mode must be LocalPrototype or InternalShared, not '{Shorten(other)}'. ExternalProduction is out of scope."),
                };
                break;
            case "--auth":
                Auth = Value(args, ref index) switch
                {
                    AuthModes.Local => AuthMode.Local,
                    AuthModes.DevUsers => AuthMode.DevUsers,
                    AuthModes.Jwt => AuthMode.Jwt,
                    AuthModes.Oidc => AuthMode.Oidc,
                    var other => throw new ServerConfigurationException($"--auth must be local, dev-users, jwt or oidc, not '{Shorten(other)}'."),
                };
                break;
            case "--listen":
                string listen = Value(args, ref index);
                Listen = IPEndPoint.TryParse(listen, out var endPoint) && endPoint.Port is >= 1 and <= 65535 && IsCanonicalEndPoint(listen, endPoint)
                    ? endPoint
                    : throw new ServerConfigurationException($"--listen must be <IP address>:<port> (for example 10.0.0.5:443 or [fd00::5]:443), not '{Shorten(listen)}'.");
                break;
            case "--allowed-hosts":
                AllowedHosts.AddRange(Split(Value(args, ref index)).Select(h => h.ToLowerInvariant()));
                return true;
            case "--tls-cert-thumbprint":
                Thumbprint = Value(args, ref index).ToUpperInvariant();
                break;
            case "--tls-cert-store":
                Store = Value(args, ref index) switch
                {
                    "LocalMachine" => StoreLocation.LocalMachine,
                    "CurrentUser" => StoreLocation.CurrentUser,
                    var other => throw new ServerConfigurationException($"--tls-cert-store must be LocalMachine or CurrentUser, not '{Shorten(other)}'."),
                };
                break;
            case "--tls-pfx":
                Pfx = Value(args, ref index);
                break;
            case "--tls-pfx-password-env":
                PfxPasswordVariable = Value(args, ref index);
                break;
            case "--behind-proxy":
                BehindProxy = true;
                break;
            case "--trusted-proxy":
                foreach (string address in Split(Value(args, ref index)))
                {
                    TrustedProxies.Add(IPAddress.TryParse(address, out var ip) && IsCanonicalAddress(address, ip)
                        ? ip
                        : throw new ServerConfigurationException($"--trusted-proxy must list IP addresses, not '{Shorten(address)}'."));
                }

                return true;
            case "--jwt-issuer":
                JwtIssuer = Value(args, ref index);
                break;
            case "--jwt-audience":
                JwtAudience = Value(args, ref index);
                break;
            case "--jwt-keys":
                JwtKeys = Value(args, ref index);
                break;
            case "--jwt-hs256-secret-env":
                JwtSecretVariable = Value(args, ref index);
                break;
            case "--jwt-algorithms":
                JwtAlgorithms.AddRange(Split(Value(args, ref index)));
                break;
            case "--oidc-client-id":
                OidcClientId = Value(args, ref index);
                break;
            case "--oidc-scopes":
                OidcScopes.AddRange(Split(Value(args, ref index)));
                break;
            case "--oidc-redirect-uri":
                OidcRedirectUri = Value(args, ref index);
                break;
            case "--oidc-authorize-endpoint":
                OidcAuthorizeEndpoint = Value(args, ref index);
                break;
            case "--oidc-token-endpoint":
                OidcTokenEndpoint = Value(args, ref index);
                break;
            case "--oidc-client-secret-env":
                OidcClientSecretVariable = Value(args, ref index);
                break;
            case "--rate-limit":
                RateLimit = Number(args, ref index);
                break;
            case "--rate-limit-burst":
                RateLimitBurst = Number(args, ref index);
                break;
            default:
                return false;
        }

        if (!_seen.Add(option))
        {
            throw new ServerConfigurationException($"{option} is given more than once.");
        }

        return true;
    }

    /// <summary>Checks that only the command line can get wrong; <see cref="ServerOptions.Validate"/> checks the rest.</summary>
    public void CheckCommandLine(bool portGiven)
    {
        if (HostMode == HostMode.InternalShared && portGiven)
        {
            throw new ServerConfigurationException("InternalShared binds the address and port of --listen; --port is for LocalPrototype.");
        }

        if (Store is not null && Thumbprint is null)
        {
            throw new ServerConfigurationException("--tls-cert-store requires --tls-cert-thumbprint.");
        }

        bool anyJwt = JwtIssuer is not null || JwtAudience is not null || JwtKeys is not null || JwtSecretVariable is not null || JwtAlgorithms.Count > 0;
        if (anyJwt && (JwtIssuer is null || JwtAudience is null))
        {
            throw new ServerConfigurationException("--jwt-issuer and --jwt-audience are both required with --auth jwt or --auth oidc.");
        }
        if (OidcClientId is not null && (JwtIssuer is null || JwtAudience is null))
        {
            throw new ServerConfigurationException("--oidc-client-id requires --jwt-issuer and --jwt-audience (with --auth oidc).");
        }
        if ((OidcScopes.Count > 0 || OidcRedirectUri is not null || OidcAuthorizeEndpoint is not null || OidcTokenEndpoint is not null) && Auth is not (AuthMode.Jwt or AuthMode.Oidc))
        {
            throw new ServerConfigurationException("--oidc-* options require --auth jwt or --auth oidc.");
        }
    }

    public JwtSettings? JwtSettings() =>
        JwtIssuer is null || JwtAudience is null
            ? null
            : new JwtSettings(JwtIssuer, JwtAudience)
            {
                KeysFile = JwtKeys,
                Hs256SecretVariable = JwtSecretVariable,
                Algorithms = [.. JwtAlgorithms],
                ClientId = OidcClientId,
                Scopes = OidcScopes.Count > 0 ? [.. OidcScopes] : ["openid", "profile", "email"],
                RedirectUri = OidcRedirectUri ?? (Auth == AuthMode.Oidc ? BffPaths.CallbackPath : "/auth/callback.html"),
                ClientSecretVariable = OidcClientSecretVariable,
                AuthorizationEndpoint = OidcAuthorizeEndpoint,
                TokenEndpoint = OidcTokenEndpoint,
            };

    private static IEnumerable<string> Split(string value)
    {
        var items = value.Split([',', ';'], StringSplitOptions.TrimEntries);
        return items.Any(i => i.Length == 0)
            ? throw new ServerConfigurationException($"'{Shorten(value)}' contains an empty list item.")
            : items;
    }

    // IPAddress.TryParse also accepts shorthand such as "10.1" or "1": only the canonical dotted quad or an IPv6 literal counts.
    private static bool IsCanonicalAddress(string text, IPAddress address) =>
        address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
            ? string.Equals(address.ToString(), text, StringComparison.Ordinal)
            : text.Contains(':', StringComparison.Ordinal) && !text.Contains('%', StringComparison.Ordinal);

    private static bool IsCanonicalEndPoint(string text, IPEndPoint endPoint) =>
        endPoint.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
            ? string.Equals(endPoint.ToString(), text, StringComparison.Ordinal)
            : text.StartsWith('[') && !text.Contains('%', StringComparison.Ordinal);

    private static int Number(string[] args, ref int index)
    {
        string text = Value(args, ref index);
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            ? value
            : throw new ServerConfigurationException($"{args[index - 1]} must be a whole number, not '{Shorten(text)}'.");
    }

    private static string Value(string[] args, ref int index) =>
        ++index < args.Length && !string.IsNullOrWhiteSpace(args[index]) && !args[index].StartsWith("--", StringComparison.Ordinal)
            ? args[index]
            : throw new ServerConfigurationException($"Missing value for {args[index - 1]}.");

    private static string Shorten(string text) => text.Length > 60 ? text[..60] : text;
}

/// <summary>What <see cref="SharedHosting.Prepare"/> loaded: refused before the data directory is touched.</summary>
public sealed record PreparedHosting(X509Certificate2? Certificate, JwtValidator? Jwt, IReadOnlyList<string> Notes);

/// <summary>Loads the certificate and the token keys of the configured modes, failing closed with a clear message.</summary>
public static class SharedHosting
{
    private const string ServerAuthenticationOid = "1.3.6.1.5.5.7.3.1";

    public static PreparedHosting Prepare(ServerOptions options, IClock clock)
    {
        var notes = new List<string>();
        X509Certificate2? certificate = null;
        if (options.HostMode == HostMode.InternalShared && !options.BehindProxy)
        {
            certificate = LoadCertificate(options);
            notes.Add($"TLS certificate {certificate.Subject} (thumbprint {certificate.Thumbprint}), valid until {certificate.NotAfter.ToUniversalTime():yyyy-MM-dd} UTC; TLS 1.2 and 1.3 only; HSTS on.");
            if (certificate.NotAfter.ToUniversalTime() < DateTime.UtcNow.AddDays(30))
            {
                notes.Add("WARNING: the TLS certificate expires within 30 days.");
            }
        }

        JwtValidator? jwt = null;
        if ((options.Auth is AuthMode.Jwt or AuthMode.Oidc) && options.Jwt is { } settings)
        {
            var keySet = settings.KeysFile is { } file ? JsonWebKeySet.Load(file) : null;
            byte[]? secret = null;
            if (settings.Hs256SecretVariable is { } variable)
            {
                string? value = Environment.GetEnvironmentVariable(variable);
                if (string.IsNullOrEmpty(value))
                {
                    throw new ServerConfigurationException($"The environment variable {variable} (the HS256 secret) is not set.");
                }

                secret = Encoding.UTF8.GetBytes(value);
                if (secret.Length < JwtValidator.MinHs256SecretBytes)
                {
                    throw new ServerConfigurationException(string.Create(CultureInfo.InvariantCulture, $"The HS256 secret in {variable} has {secret.Length} bytes; at least {JwtValidator.MinHs256SecretBytes} are required."));
                }
            }

            jwt = new JwtValidator(settings.Issuer, settings.Audience, keySet?.Keys ?? [], secret, settings.Algorithms, clock);
            notes.Add($"JWT: issuer '{settings.Issuer}' (identity provider {jwt.Provider}), audience '{settings.Audience}', algorithms {string.Join(", ", jwt.Algorithms.Order(StringComparer.Ordinal))}"
                + (jwt.Keys.Count > 0 ? "; keys " + string.Join(", ", jwt.Keys.Select(k => k.Description)) : string.Empty) + ".");
            notes.AddRange((keySet?.Skipped ?? []).Select(s => "JWT key skipped: " + s + "."));
        }

        return new PreparedHosting(certificate, jwt, notes);
    }

    private static X509Certificate2 LoadCertificate(ServerOptions options)
    {
        X509Certificate2 certificate;
        if (options.TlsCertificate is { } given)
        {
            certificate = given;
        }
        else if (options.TlsCertificateThumbprint is { } thumbprint)
        {
            using var store = new X509Store(StoreName.My, options.TlsCertificateStore);
            try
            {
                store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            }
            catch (CryptographicException)
            {
                throw new ServerConfigurationException($"The certificate store {options.TlsCertificateStore}\\My cannot be opened.");
            }

            var found = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false);
            if (found.Count != 1)
            {
                throw new ServerConfigurationException($"No certificate with thumbprint {thumbprint} is in {options.TlsCertificateStore}\\My.");
            }

            certificate = found[0];
        }
        else
        {
            certificate = LoadPfx(options);
        }

        if (!certificate.HasPrivateKey)
        {
            throw new ServerConfigurationException($"The TLS certificate {certificate.Thumbprint} has no private key this account can use.");
        }

        var now = DateTime.Now;
        if (now < certificate.NotBefore || now > certificate.NotAfter)
        {
            throw new ServerConfigurationException($"The TLS certificate {certificate.Thumbprint} is not valid now (valid {certificate.NotBefore:yyyy-MM-dd} to {certificate.NotAfter:yyyy-MM-dd}).");
        }

        foreach (var usage in certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>())
        {
            if (!usage.EnhancedKeyUsages.Cast<Oid>().Any(o => o.Value == ServerAuthenticationOid))
            {
                throw new ServerConfigurationException($"The TLS certificate {certificate.Thumbprint} is not issued for server authentication.");
            }
        }

        return certificate;
    }

    private static X509Certificate2 LoadPfx(ServerOptions options)
    {
        string path = Path.GetFullPath(options.TlsPfxFile!);
        if (!File.Exists(path))
        {
            throw new ServerConfigurationException($"The PFX file '{path}' does not exist.");
        }

        // A private key must not sit where it is served, shipped, backed up or committed.
        foreach (var (directory, what) in new[] { (options.WebRoot, "web root"), (options.ConfigDirectory, "config directory"), (options.DataDirectory, "data directory") })
        {
            if (IsInside(path, directory))
            {
                throw new ServerConfigurationException($"The PFX file must not be inside the {what}; keep it in a directory only the server account can read.");
            }
        }

        for (var parent = new FileInfo(path).Directory; parent is not null; parent = parent.Parent)
        {
            if (File.Exists(Path.Combine(parent.FullName, "DominoRush.slnx")))
            {
                throw new ServerConfigurationException("The PFX file must not be inside a source repository; keep it in a directory only the server account can read.");
            }
        }

        string? password = Environment.GetEnvironmentVariable(options.TlsPfxPasswordVariable!);
        if (string.IsNullOrEmpty(password))
        {
            throw new ServerConfigurationException($"The environment variable {options.TlsPfxPasswordVariable} (the PFX password) is not set; a PFX without a password is refused.");
        }

        try
        {
            return X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.DefaultKeySet);
        }
        catch (CryptographicException)
        {
            throw new ServerConfigurationException($"The PFX file '{path}' could not be read: wrong password or not a PKCS#12 file.");
        }
    }

    private static bool IsInside(string path, string directory)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        return path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}





