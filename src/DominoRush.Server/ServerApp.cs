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
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.FileProviders;

namespace DominoRush.Server;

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
        var assets = StaticAssets.Load(options.WebRoot);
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

            StaticHost.Add(builder.Services, assets);

            if (options.Auth == AuthMode.Oidc)
            {
                // Transaction and key material stay under the data directory (never the repository); a restart
                // mid-login simply fails that one transaction closed instead of trusting an unsigned cookie.
                string keyRing = Path.Combine(options.DataDirectory, "dp-keys");
                Directory.CreateDirectory(keyRing);
                builder.Services
                    .AddDataProtection()
                    .SetApplicationName("DominoRush")
                    .PersistKeysToFileSystem(new DirectoryInfo(keyRing));
            }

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
            ISessionStore? sessions = null;
            LoginTransactions? transactions = null;
            OidcClient? oidc = null;
            if (options.Auth == AuthMode.Oidc && options.Jwt is { } jwt)
            {
                sessions = new InMemorySessionStore(host.Context.Clock);
                transactions = new LoginTransactions(app.Services.GetRequiredService<IDataProtectionProvider>(), host.Context.Clock);
                string? clientSecret = jwt.ClientSecretVariable is { } variable ? Environment.GetEnvironmentVariable(variable) : null;
                oidc = new OidcClient(
                    jwt.Issuer,
                    jwt.ClientId,
                    clientSecret,
                    jwt.AuthorizationEndpoint,
                    jwt.TokenEndpoint,
                    hosting.Jwt!,
                    new HttpClient(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(10) },
                    hostingLogger)
                {
                    Scopes = jwt.Scopes,
                };
            }

            RequestAuthenticator? authenticator = options.Auth == AuthMode.Local
                ? null
                : new RequestAuthenticator(options.Auth, hosting.Jwt, sessions, host.Context.Clock, hostingLogger);
            var players = new PlayerResolver(host, options.Auth == AuthMode.Local ? localPlayerId : null, authenticator);
            LogModes(hostingLogger, options, hosting);

            app.Lifetime.ApplicationStopped.Register(dataLock.Dispose);

            var metrics = new RequestMetrics();
            app.UseExceptionHandler(errorApp => errorApp.Run(ApiResults.WriteUnhandledAsync));
            app.UseRequestMetrics(metrics);
            if (options.BehindProxy)
            {
                var guard = new ProxyGuard(options.TrustedProxies);
                app.Use(guard.RequireTrustedPeerAsync);
                app.UseForwardedHeaders(guard.ForwardedHeaders());
                app.Use(ProxyGuard.RequireHttpsAsync);
            }

            StaticHost.Use(app, options, assets);

            // Authentication before the rate limiter, so that the limiter counts per identity (ADR-0013).
            if (authenticator is not null)
            {
                app.Use(authenticator.InvokeAsync);
            }

            if (options.EffectiveRateLimit is not null)
            {
                app.UseRateLimiter();
            }

            AuthEndpoints.Map(app, options);
            BffEndpoints.Map(app, options, host, sessions, transactions, oidc, host.Context.Clock);
            StaticHost.MapFavicon(app, assets);
            GameEndpoints.Map(app, host, players, options.EnableDevAdmin || options.DevMode);
            HealthEndpoint.Map(app, host, options, metrics, host.Context.Clock.UtcNow);
            app.MapRequestMetrics(metrics, host.Context.Diagnostics);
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




