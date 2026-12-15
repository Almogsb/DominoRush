using System.Collections;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;
using DominoRush.Server.Http;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.FileProviders;

namespace DominoRush.Server;

public sealed partial class ServerOptions
{
    public const int DefaultPort = 5080;

    /// <summary>The dev sandbox has its own port, so it can run next to the normal server.</summary>
    public const int DefaultDevPort = 5081;

    public required string DataDirectory { get; init; }

    public required string ConfigDirectory { get; init; }

    public required string WebRoot { get; init; }

    /// <summary>0 selects a free loopback port (spec runner).</summary>
    public int Port { get; init; } = DefaultPort;

    /// <summary>Enables <c>POST /api/v1/admin/config/validate</c> (local development only).</summary>
    public bool EnableDevAdmin { get; init; }

    /// <summary>
    /// Development sandbox: plays with <see cref="DevConfigFile"/>, serves the <c>/dev/</c> panel and the
    /// <c>/api/v1/dev</c> endpoints, and implies <see cref="EnableDevAdmin"/>. Never set for normal play.
    /// </summary>
    public bool DevMode { get; init; }

    /// <summary>Dev sandbox config; null means <c>&lt;ConfigDirectory&gt;/dev/game-config.dev.json</c>.</summary>
    public string? DevConfigFile { get; init; }

    public bool Quiet { get; init; }

    public int IdempotencyRetention { get; init; } = 500;
    /// <summary>Player store: the file layout (default) or the SQLite database.</summary>
    public PlayerStoreKind Store { get; init; } = PlayerStoreKind.File;
    /// <summary>SQLite database path; null means &lt;DataDirectory&gt;/dominorush.db.</summary>
    public string? DatabasePath { get; init; }

    public IClock? Clock { get; init; }

    public IIdGenerator? Ids { get; init; }

    public byte[]? RandomKey { get; init; }

    public Action<string, AtomicWritePhase>? FaultHook { get; init; }

    public static ServerOptions FromArgs(string[] args) => FromArgs(args, ProcessEnvironment());

    /// <summary>
    /// The same parsing with an explicit environment, for hosts and specs. Each <c>DOMINORUSH_*</c> setting becomes
    /// the matching option, so it passes exactly the same fail-closed validation; a command-line option always wins
    /// over its environment setting.
    /// </summary>
    public static ServerOptions FromArgs(string[] args, IReadOnlyDictionary<string, string?> environment)
    {
        var all = new List<string>(args.Length + 40);
        AddEnvironmentArguments(all, args, environment);
        all.AddRange(args);
        return Parse([.. all], EnvironmentRandomKey(environment));
    }

    private static ServerOptions Parse(string[] args, byte[]? randomKey)
    {
        string? data = null;
        string? config = null;
        string? webRoot = null;
        string? devConfig = null;
        string? store = null;
        string? database = null;
        int? port = null;
        bool devAdmin = false;
        bool dev = false;
        var shared = new SharedHostArguments();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--data": data = Value(args, ref i); break;
                case "--config": config = Value(args, ref i); break;
                case "--webroot": webRoot = Value(args, ref i); break;
                case "--port":
                    port = int.TryParse(Value(args, ref i), NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) && parsed <= 65535
                        ? parsed
                        : throw new ServerConfigurationException("--port must be a TCP port between 0 (a free loopback port) and 65535.");
                    break;
                case "--dev-admin": devAdmin = true; break;
                case "--dev": dev = true; break;
                case "--dev-config": devConfig = Value(args, ref i); break;
                case "--store": store = Value(args, ref i); break;
                case "--database" or "--store-path": database = Value(args, ref i); break;
                default:
                    if (shared.TryParse(args, ref i))
                    {
                        break;
                    }

                    throw new ServerConfigurationException($"Unknown argument '{args[i]}'. Use --data, --config, --webroot, --port, --dev-admin, --dev, --dev-config, --store file|sqlite|postgres, --database (or --store-path), {SharedHostArguments.Usage}.");
            }
        }

        if (devConfig is not null && !dev)
        {
            throw new ServerConfigurationException("--dev-config requires --dev.");
        }

        PlayerStoreKind storeKind = store?.ToLowerInvariant() switch
        {
            null or "file" => PlayerStoreKind.File,
            "sqlite" => PlayerStoreKind.Sqlite,
            "postgres" or "postgresql" => PlayerStoreKind.Postgres,
            _ => throw new ServerConfigurationException("--store must be file, sqlite or postgres."),
        };
        if (storeKind == PlayerStoreKind.File && database is not null)
        {
            throw new ServerConfigurationException("--database requires --store sqlite or postgres.");
        }
        if (storeKind == PlayerStoreKind.Postgres && string.IsNullOrWhiteSpace(database))
        {
            throw new ServerConfigurationException("--database is required for --store postgres.");
        }

        shared.CheckCommandLine(portGiven: port is not null);

        string Root() => FindRepositoryRoot(AppContext.BaseDirectory) ?? FindRepositoryRoot(Directory.GetCurrentDirectory())
            ?? throw new ServerConfigurationException("Repository root not found; pass --data, --config and --webroot explicitly.");

        var options = new ServerOptions
        {
            // The sandbox never shares the real player's data directory.
            DataDirectory = data ?? (dev ? Path.Combine(Root(), "data", "dev") : Path.Combine(Root(), "data")),
            ConfigDirectory = config ?? Path.Combine(Root(), "config"),
            WebRoot = webRoot ?? Path.Combine(Root(), "src", "DominoRush.Server", "wwwroot"),
            Port = port ?? (dev ? DefaultDevPort : DefaultPort),
            EnableDevAdmin = devAdmin || dev,
            DevMode = dev,
            DevConfigFile = devConfig,
            Store = storeKind,
            DatabasePath = database,
            RandomKey = randomKey,
            HostMode = shared.HostMode,
            Auth = shared.Auth,
            Listen = shared.Listen,
            AllowedHostNames = [.. shared.AllowedHosts],
            TlsCertificateThumbprint = shared.Thumbprint,
            TlsCertificateStore = shared.Store ?? StoreLocation.LocalMachine,
            TlsPfxFile = shared.Pfx,
            TlsPfxPasswordVariable = shared.PfxPasswordVariable,
            BehindProxy = shared.BehindProxy,
            TrustedProxies = [.. shared.TrustedProxies],
            Jwt = shared.JwtSettings(),
            RateLimitPerSecond = shared.RateLimit,
            RateLimitBurst = shared.RateLimitBurst,
        };
        options.Validate();
        return options;
    }

    private static Dictionary<string, string?> ProcessEnvironment()
    {
        var environment = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string name)
            {
                environment[name] = entry.Value as string;
            }
        }

        return environment;
    }

    /// <summary>
    /// Translates the container/platform settings to options. A setting that the command line already gives is
    /// skipped, so the command line wins; an empty setting counts as absent.
    /// </summary>
    private static void AddEnvironmentArguments(List<string> target, string[] args, IReadOnlyDictionary<string, string?> environment)
    {
        void Option(string variable, string option, params string[] aliases)
        {
            if (args.Contains(option, StringComparer.Ordinal) || aliases.Any(alias => args.Contains(alias, StringComparer.Ordinal)))
            {
                return;
            }

            if (Setting(environment, variable) is { } value)
            {
                target.Add(option);
                target.Add(value);
            }
        }

        void Flag(string variable, string option)
        {
            if (args.Contains(option, StringComparer.Ordinal) || Setting(environment, variable) is not { } value)
            {
                return;
            }

            if (FlagValue(variable, value))
            {
                target.Add(option);
            }
        }

        Option("DOMINORUSH_DATA", "--data");
        Option("DOMINORUSH_CONFIG", "--config");
        Option("DOMINORUSH_WEBROOT", "--webroot");
        Option("DOMINORUSH_PORT", "--port");
        Option("DOMINORUSH_STORE", "--store");
        Option("DOMINORUSH_DATABASE", "--database", "--store-path");
        Option("DOMINORUSH_HOST_MODE", "--host-mode");
        Option("DOMINORUSH_AUTH", "--auth");
        Option("DOMINORUSH_LISTEN", "--listen");
        Option("DOMINORUSH_ALLOWED_HOSTS", "--allowed-hosts");
        Option("DOMINORUSH_TLS_CERT_THUMBPRINT", "--tls-cert-thumbprint");
        Option("DOMINORUSH_TLS_CERT_STORE", "--tls-cert-store");
        Option("DOMINORUSH_TLS_PFX", "--tls-pfx");
        Option("DOMINORUSH_TLS_PFX_PASSWORD_ENV", "--tls-pfx-password-env");
        Flag("DOMINORUSH_BEHIND_PROXY", "--behind-proxy");
        Option("DOMINORUSH_TRUSTED_PROXIES", "--trusted-proxy");
        Option("DOMINORUSH_JWT_ISSUER", "--jwt-issuer");
        Option("DOMINORUSH_JWT_AUDIENCE", "--jwt-audience");
        Option("DOMINORUSH_JWT_KEYS", "--jwt-keys");
        Option("DOMINORUSH_JWT_HS256_SECRET_ENV", "--jwt-hs256-secret-env");
        Option("DOMINORUSH_JWT_ALGORITHMS", "--jwt-algorithms");
        Option("DOMINORUSH_OIDC_CLIENT_ID", "--oidc-client-id");
        Option("DOMINORUSH_OIDC_SCOPES", "--oidc-scopes");
        Option("DOMINORUSH_OIDC_REDIRECT_URI", "--oidc-redirect-uri");
        Option("DOMINORUSH_OIDC_AUTHORIZE_ENDPOINT", "--oidc-authorize-endpoint");
        Option("DOMINORUSH_OIDC_TOKEN_ENDPOINT", "--oidc-token-endpoint");
        Option("DOMINORUSH_OIDC_CLIENT_SECRET_ENV", "--oidc-client-secret-env");
        Option("DOMINORUSH_RATE_LIMIT", "--rate-limit");
        Option("DOMINORUSH_RATE_LIMIT_BURST", "--rate-limit-burst");
    }

    private static string? Setting(IReadOnlyDictionary<string, string?> environment, string variable) =>
        environment.TryGetValue(variable, out string? value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static bool FlagValue(string variable, string value) => value.Trim().ToLowerInvariant() switch
    {
        "1" or "true" or "yes" or "on" => true,
        "0" or "false" or "no" or "off" => false,
        _ => throw new ServerConfigurationException($"{variable} must be 1/0, true/false, yes/no or on/off."),
    };

    /// <summary>
    /// The random-stream key from the environment: a portable alternative to the per-host key file, required when
    /// the data directory is ephemeral or on a host whose OS key store cannot protect it (a Linux container).
    /// </summary>
    private static byte[]? EnvironmentRandomKey(IReadOnlyDictionary<string, string?> environment)
    {
        if (Setting(environment, "DOMINORUSH_RNG_KEY") is not { } encoded)
        {
            return null;
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(encoded);
        }
        catch (FormatException)
        {
            throw new ServerConfigurationException("DOMINORUSH_RNG_KEY must be base64-encoded random bytes.");
        }

        if (key.Length != HmacRandomStreamFactory.KeyLength)
        {
            throw new ServerConfigurationException($"DOMINORUSH_RNG_KEY must be exactly {HmacRandomStreamFactory.KeyLength} random bytes, base64-encoded.");
        }

        return key;
    }

    private static string Value(string[] args, ref int index) =>
        ++index < args.Length ? args[index] : throw new ServerConfigurationException($"Missing value for {args[index - 1]}.");

    private static string? FindRepositoryRoot(string start)
    {
        for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "DominoRush.slnx")))
            {
                return directory.FullName;
            }
        }

        return null;
    }
}
