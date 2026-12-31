using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server;
using DominoRush.Server.Auth;
using Microsoft.AspNetCore.Builder;

namespace DominoRush.SpecRunner;

/// <summary>An identity provider for the Phase 6 specs (ADR-0013): signing keys that exist in memory only, and compact JWS tokens.</summary>
internal sealed class TestIssuer : IDisposable
{
    public const string Issuer = "spec-issuer";
    public const string Audience = "domino-rush-spec";
    public const string SecretVariable = "DOMINORUSH_SPEC_HS256_SECRET";

    public RSA Rsa { get; } = RSA.Create(2048);

    public ECDsa Ec { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>40 ASCII characters, as an operator would put an HS256 secret into an environment variable.</summary>
    public string Secret { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));

    public static string B64(byte[] bytes) => Base64Url.EncodeToString(bytes);

    public static string B64(string text) => B64(Encoding.UTF8.GetBytes(text));

    /// <summary>Claims of a token that is valid at <paramref name="now"/> for ten minutes.</summary>
    public static JsonObject Claims(DateTimeOffset now, string subject = "user-1") => new()
    {
        ["iss"] = Issuer,
        ["aud"] = Audience,
        ["sub"] = subject,
        ["iat"] = now.ToUnixTimeSeconds(),
        ["exp"] = now.AddMinutes(10).ToUnixTimeSeconds(),
    };

    public static string Compact(string headerJson, string payloadJson, Func<byte[], byte[]> sign)
    {
        string input = B64(headerJson) + "." + B64(payloadJson);
        return input + "." + B64(sign(Encoding.ASCII.GetBytes(input)));
    }

    public JsonObject Jwks()
    {
        var rsa = Rsa.ExportParameters(false);
        var ec = Ec.ExportParameters(false);
        return new JsonObject
        {
            ["keys"] = new JsonArray
            {
                new JsonObject { ["kty"] = "RSA", ["kid"] = "rsa-1", ["use"] = "sig", ["alg"] = "RS256", ["n"] = B64(rsa.Modulus!), ["e"] = B64(rsa.Exponent!) },
                new JsonObject { ["kty"] = "EC", ["kid"] = "ec-1", ["crv"] = "P-256", ["x"] = B64(ec.Q.X!), ["y"] = B64(ec.Q.Y!) },
            },
        };
    }

    public string WriteJwks(string directory)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "jwks.json");
        File.WriteAllText(path, Jwks().ToJsonString());
        return path;
    }

    public JwtValidator Validator(IClock clock, IReadOnlyList<string>? algorithms = null, bool withSecret = true) =>
        new(Issuer, Audience, JsonWebKeySet.Parse(Encoding.UTF8.GetBytes(Jwks().ToJsonString()), "spec-jwks.json").Keys,
            withSecret ? Encoding.UTF8.GetBytes(Secret) : null, algorithms ?? [], clock);

    /// <summary>Server settings with this issuer's key file and, through <see cref="SecretVariable"/>, its HS256 secret.</summary>
    public JwtSettings Settings(string keysFile, bool withSecret = false) =>
        new(Issuer, Audience) { KeysFile = keysFile, Hs256SecretVariable = withSecret ? SecretVariable : null };

    /// <summary>A token signed with this issuer's key for <paramref name="algorithm"/>; <paramref name="header"/> may edit the header first.</summary>
    public string Sign(string algorithm, JsonObject claims, Action<JsonObject>? header = null)
    {
        var fields = new JsonObject { ["alg"] = algorithm, ["typ"] = "JWT" };
        if (algorithm is JwtAlgorithms.RS256 or JwtAlgorithms.ES256)
        {
            fields["kid"] = algorithm == JwtAlgorithms.RS256 ? "rsa-1" : "ec-1";
        }

        header?.Invoke(fields);
        return Compact(fields.ToJsonString(), claims.ToJsonString(), input => SignBytes(algorithm, input));
    }

    public byte[] SignBytes(string algorithm, byte[] input) => algorithm switch
    {
        JwtAlgorithms.RS256 => Rsa.SignData(input, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
        JwtAlgorithms.ES256 => Ec.SignData(input, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation),
        _ => HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), input),
    };

    public void Dispose()
    {
        Rsa.Dispose();
        Ec.Dispose();
    }
}

internal static class TestCertificates
{
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";
    private const string ClientAuthentication = "1.3.6.1.5.5.7.3.2";

    /// <summary>A self-signed TLS certificate for <paramref name="host"/>, in memory only: nothing is added to a certificate store.</summary>
    public static X509Certificate2 Create(string host, bool serverAuth = true, DateTimeOffset? notBefore = null, DateTimeOffset? notAfter = null)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=" + host, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(host);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid(serverAuth ? ServerAuthentication : ClientAuthentication) }, false));
        using var created = request.CreateSelfSigned(notBefore ?? DateTimeOffset.UtcNow.AddMinutes(-5), notAfter ?? DateTimeOffset.UtcNow.AddDays(2));

        // Windows TLS cannot use the ephemeral key of CreateSelfSigned; a PKCS#12 round trip gives the key a temporary
        // container that is deleted again when the certificate is disposed.
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12, "spec"), "spec", X509KeyStorageFlags.Exportable);
    }
}

internal sealed record Reply(int Status, string Body, IReadOnlyDictionary<string, string> Headers)
{
    public JsonObject Json => JsonNode.Parse(Body)!.AsObject();

    public string? Header(string name) => Headers.TryGetValue(name, out string? value) ? value : null;

    public string ErrorCode => Json["error"]!["code"]!.GetValue<string>();

    public JsonObject Ok(string what)
    {
        Check.Equal(200, Status, what + ": " + Body);
        return Json;
    }
}

/// <summary>
/// A Phase 6 server (ADR-0013) in a chosen host and authentication mode on a free loopback port. Its client reaches an
/// InternalShared server as <see cref="HostName"/>, as the DNS name of a pilot server would be reached.
/// </summary>
internal sealed class SharedServer : IAsyncDisposable
{
    public const string HostName = "pilot.test";

    private readonly WebApplication _app;

    private SharedServer(WebApplication app, HttpClient client, int port)
    {
        _app = app;
        Client = client;
        Port = port;
    }

    public HttpClient Client { get; }

    public int Port { get; }

    public static ServerOptions Options(
        TestWorld world,
        AuthMode auth,
        HostMode hostMode = HostMode.LocalPrototype,
        JwtSettings? jwt = null,
        int? rateLimit = null,
        int? rateLimitBurst = null,
        X509Certificate2? certificate = null,
        IReadOnlyList<IPAddress>? trustedProxies = null,
        bool devMode = false,
        PlayerStoreKind store = PlayerStoreKind.File,
        string? database = null)
    {
        bool shared = hostMode == HostMode.InternalShared;
        return new ServerOptions
        {
            DataDirectory = world.DataDirectory,
            ConfigDirectory = world.ConfigDirectory,
            WebRoot = RepoPaths.WebRoot,
            Port = 0,
            Store = store,
            DatabasePath = database,
            DevMode = devMode,
            DevConfigFile = devMode ? world.DevConfigFile : null,
            Quiet = true,
            Clock = world.Clock,
            Ids = world.Ids,
            RandomKey = world.Key,
            // Only when a spec arms it before the start: a hook adds a flush to every audit append, which a real server never does.
            FaultHook = world.FaultHook is null ? null : (path, phase) => world.FaultHook?.Invoke(path, phase),
            HostMode = hostMode,
            Auth = auth,
            Jwt = jwt,
            RateLimitPerSecond = rateLimit,
            RateLimitBurst = rateLimitBurst,
            Listen = shared ? new IPEndPoint(IPAddress.Loopback, 0) : null,
            AllowedHostNames = shared ? [HostName] : [],
            TlsCertificate = certificate,
            BehindProxy = trustedProxies is { Count: > 0 },
            TrustedProxies = trustedProxies ?? [],
        };
    }

    public static async Task<SharedServer> StartAsync(ServerOptions options)
    {
        var app = ServerApp.Build(options);
        await app.StartAsync();
        int port = new Uri(app.Urls.First()).Port;
        var certificate = options.TlsCertificate;
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,

            // Every host name leads to the server's loopback port, as the pilot's DNS name would lead to its server.
            ConnectCallback = async (_, cancellationToken) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, presented, _, _) =>
            certificate is not null && presented is not null && presented.GetCertHashString() == certificate.GetCertHashString();
        string host = options.HostMode == HostMode.InternalShared ? HostName : "127.0.0.1";
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri($"{(certificate is null ? "http" : "https")}://{host}:{port}/"),
            Timeout = TimeSpan.FromSeconds(60),
        };
        return new SharedServer(app, client, port);
    }

    public async Task<Reply> SendAsync(
        HttpMethod method,
        string path,
        string? devUser = null,
        string? bearer = null,
        string? json = null,
        string? key = null,
        Action<HttpRequestMessage>? edit = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (devUser is not null)
        {
            request.Headers.TryAddWithoutValidation(RequestAuthenticator.DevUserHeader, devUser);
        }

        if (bearer is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearer);
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        edit?.Invoke(request);
        using var response = await Client.SendAsync(request);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in response.Headers.Concat(response.Content.Headers))
        {
            headers[header.Key] = string.Join(", ", header.Value);
        }

        return new Reply((int)response.StatusCode, await response.Content.ReadAsStringAsync(), headers);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}

internal static class StoredData
{
    /// <summary>Fails when any file under <paramref name="directory"/> contains one of <paramref name="secrets"/>.</summary>
    public static void ExpectAbsent(string directory, IEnumerable<string> secrets, string what)
    {
        var files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
        Check.True(files.Length > 0, what + ": the data directory holds files");
        foreach (string file in files)
        {
            string text = Encoding.UTF8.GetString(File.ReadAllBytes(file));
            foreach (string secret in secrets)
            {
                Check.False(text.Contains(secret, StringComparison.Ordinal), $"{what}: {Path.GetRelativePath(directory, file)} contains '{secret[..Math.Min(8, secret.Length)]}...'");
            }
        }
    }
}
