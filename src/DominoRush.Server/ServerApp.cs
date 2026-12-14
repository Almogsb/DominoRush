using System.Globalization;
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;
using DominoRush.Server.Http;
using Microsoft.AspNetCore.HostFiltering;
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

    public static ServerOptions FromArgs(string[] args)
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

public static class ServerApp
{
    public static readonly IReadOnlyList<string> AllowedHosts = ["localhost", "127.0.0.1", "[::1]"];

    public static WebApplication Build(ServerOptions options)
    {
        // Fail closed before the data directory is touched: invalid modes, a missing certificate or unusable token keys.
        options.Validate();
        var hosting = SharedHosting.Prepare(options, options.Clock ?? new SystemClock());
        bool shared = options.HostMode == HostMode.InternalShared;
        var dataLock = DataDirectoryLock.Acquire(options.DataDirectory);
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(ServerApp).Assembly.GetName().Name,
                ContentRootPath = AppContext.BaseDirectory,
                WebRootPath = Path.GetFullPath(options.WebRoot),
                EnvironmentName = Environments.Production,
            });

            // Host filtering blocks DNS-rebinding style requests that carry a foreign Host header. InternalShared accepts
            // exactly the configured names.
            IReadOnlyList<string> allowedHosts = shared ? options.AllowedHostNames : AllowedHosts;
            builder.Configuration["AllowedHosts"] = string.Join(';', allowedHosts);
            builder.Services.Configure<HostFilteringOptions>(o =>
            {
                o.AllowedHosts = [.. allowedHosts];
                o.AllowEmptyHosts = false;
                o.IncludeFailureMessage = false;
            });

            // Forwarded headers are honoured only through the explicit --behind-proxy configuration below, never because
            // an ASPNETCORE_FORWARDEDHEADERS_ENABLED variable trusts every loopback peer.
            builder.Configuration["ForwardedHeaders_Enabled"] = "false";

            // First startup filter = outermost middleware: even host-filter rejections carry the security headers.
            builder.Services.Insert(0, ServiceDescriptor.Singleton<IStartupFilter>(new SecurityHeadersStartupFilter(hsts: shared)));

            builder.WebHost.ConfigureKestrel(kestrel =>
            {
                kestrel.AddServerHeader = false;
                kestrel.Limits.MaxRequestBodySize = 256 * 1024;

                // Reviewed limits (Phase 5), pinned so a framework default change cannot widen them silently.
                kestrel.Limits.MaxRequestLineSize = 8 * 1024;
                kestrel.Limits.MaxRequestHeadersTotalSize = 32 * 1024;
                kestrel.Limits.MaxRequestHeaderCount = 100;

                if (shared)
                {
                    // InternalShared: the configured interface only; TLS 1.2/1.3 here, or plain HTTP/1.1 from the trusted proxy.
                    kestrel.Listen(options.Listen!, listen =>
                    {
                        if (hosting.Certificate is { } certificate)
                        {
                            listen.Protocols = HttpProtocols.Http1AndHttp2;
                            listen.UseHttps(https =>
                            {
                                https.ServerCertificate = certificate;
                                https.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
                            });
                        }
                        else
                        {
                            listen.Protocols = HttpProtocols.Http1;
                        }
                    });
                }
                else if (options.Port == 0)
                {
                    // LocalPrototype host mode: loopback only, no domain, no external interface.
                    kestrel.Listen(IPAddress.Loopback, 0);
                }
                else
                {
                    kestrel.ListenLocalhost(options.Port);
                }
            });

            if (options.EffectiveRateLimit is { } limit)
            {
                builder.Services.AddRateLimiter(o => RateLimits.Configure(o, limit.PerSecond, limit.Burst));
            }

            builder.Logging.ClearProviders();
            if (!options.Quiet)
            {
                builder.Logging.AddSimpleConsole(c =>
                {
                    c.SingleLine = true;
                    c.TimestampFormat = "HH:mm:ss ";
                });
                builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
            }

            var app = builder.Build();
            var loggers = app.Services.GetRequiredService<ILoggerFactory>();
            var storageLogger = loggers.CreateLogger("DominoRush.Storage");
            var hostOptions = new LocalGameHostOptions(
                options.DataDirectory,
                options.ConfigDirectory,
                options.Clock,
                options.Ids,
                options.RandomKey,
                options.FaultHook,
                message => storageLogger.LogWarning("{StorageMessage}", message),
                options.IdempotencyRetention,
                Store: options.Store,
                DatabasePath: options.DatabasePath);

            LocalGameHost host;
            string? localPlayerId = null;
            DevSandbox? sandbox = null;
            if (options.DevMode)
            {
                var devLogger = loggers.CreateLogger("DominoRush.DevSandbox");
                string devConfig = options.DevConfigFile ?? Path.Combine(options.ConfigDirectory, "dev", DevSandbox.ConfigFileName);
                sandbox = DevSandbox.StartAsync(hostOptions, devConfig, message => devLogger.LogInformation("{DevMessage}", message), CancellationToken.None)
                    .GetAwaiter().GetResult();
                host = sandbox.Host;
                localPlayerId = sandbox.PlayerId;
                devLogger.LogInformation("DEV SANDBOX: config {DevConfig}, data {DevData}. Never use it for real play.", sandbox.ConfigFile, options.DataDirectory);
            }
            else
            {
                host = new LocalGameHost(hostOptions);

                // The shared modes create each player on first use (bootstrap); only the local mode has the one local player.
                if (options.Auth == AuthMode.Local)
                {
                    localPlayerId = host.EnsureLocalPlayer.ExecuteAsync(CancellationToken.None).GetAwaiter().GetResult();
                }
            }

            var hostingLogger = loggers.CreateLogger("DominoRush.Hosting");
            RequestAuthenticator? authenticator = options.Auth == AuthMode.Local
                ? null
                : new RequestAuthenticator(options.Auth, hosting.Jwt, hostingLogger);
            var players = new PlayerResolver(host, options.Auth == AuthMode.Local ? localPlayerId : null, authenticator);
            LogModes(hostingLogger, options, hosting);

            app.Lifetime.ApplicationStopped.Register(dataLock.Dispose);

            app.UseExceptionHandler(errorApp => errorApp.Run(ApiResults.WriteUnhandledAsync));
            if (options.BehindProxy)
            {
                var guard = new ProxyGuard(options.TrustedProxies);
                app.Use(guard.RequireTrustedPeerAsync);
                app.UseForwardedHeaders(guard.ForwardedHeaders());
                app.Use(ProxyGuard.RequireHttpsAsync);
            }

            if (!options.DevMode)
            {
                app.Use(DevEndpoints.HideDevPanelAsync);
            }

            // A normal server must not serve the dev panel under any spelling of its path (//dev/, /dev./, /dev\).
            var webRoot = new PhysicalFileProvider(Path.GetFullPath(options.WebRoot));
            app.Lifetime.ApplicationStopped.Register(webRoot.Dispose);
            IFileProvider files = options.DevMode
                ? webRoot
                : new HiddenDirectoryFileProvider(webRoot, Path.Combine(webRoot.Root, DevEndpoints.PanelPath.TrimStart('/')));
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = "no-cache",
            });

            // Authentication before the rate limiter, so that the limiter counts per identity (ADR-0013).
            if (authenticator is not null)
            {
                app.Use(authenticator.InvokeAsync);
            }

            if (options.EffectiveRateLimit is not null)
            {
                app.UseRateLimiter();
            }

            // Public OIDC client configuration for the browser sign-in page; never a secret.
            app.MapGet("/auth/oidc.json", () =>
            {
                if (options.Auth != AuthMode.Jwt || options.Jwt is not { } jwt || jwt.ClientId is not { Length: > 0 } clientId)
                {
                    return Results.NotFound();
                }

                return Results.Json(new
                {
                    issuer = jwt.Issuer,
                    audience = jwt.Audience,
                    clientId = clientId,
                    scopes = jwt.Scopes,
                    redirectUri = jwt.RedirectUri,
                    authorizationEndpoint = jwt.AuthorizationEndpoint,
                    tokenEndpoint = jwt.TokenEndpoint,
                });
            });

            app.MapGet("/favicon.ico", () => Results.NoContent());
            GameEndpoints.Map(app, host, players, options.EnableDevAdmin || options.DevMode);
            HealthEndpoint.Map(app, host, host.Context.Clock.UtcNow);
            if (sandbox is not null)
            {
                DevEndpoints.Map(app, sandbox, players);
            }

            return app;
        }
        catch
        {
            dataLock.Dispose();
            throw;
        }
    }

    private static void LogModes(ILogger logger, ServerOptions options, PreparedHosting hosting)
    {
        if (options.HostMode == HostMode.LocalPrototype && options.Auth == AuthMode.Local && options.EffectiveRateLimit is null)
        {
            return;
        }

        string where = options.HostMode == HostMode.InternalShared
            ? $"{options.Listen}, hosts {string.Join(", ", options.AllowedHostNames)}" + (options.BehindProxy ? $", TLS terminated by the trusted proxies {string.Join(", ", options.TrustedProxies)}" : string.Empty)
            : "loopback only";
        string rate = options.EffectiveRateLimit is { } limit
            ? string.Create(CultureInfo.InvariantCulture, $"{limit.PerSecond} requests per second per identity, bursts of {limit.Burst}")
            : "off";
        logger.LogInformation("Host mode {HostMode} ({Where}); authentication {Auth}; rate limit {Rate}.", options.HostMode, where, AuthModes.Name(options.Auth), rate);
        foreach (string note in hosting.Notes)
        {
            logger.LogInformation("{HostingNote}", note);
        }
    }
}





