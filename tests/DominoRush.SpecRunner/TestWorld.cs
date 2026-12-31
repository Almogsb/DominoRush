using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server;
using DominoRush.Server.Http;
using Microsoft.AspNetCore.Builder;

namespace DominoRush.SpecRunner;

public static class RepoPaths
{
    private static string? _root;

    public static string Root => _root ??= Find();

    public static string ConfigDirectory => Path.Combine(Root, "config");

    public static string WebRoot => Path.Combine(Root, "src", "DominoRush.Server", "wwwroot");

    public static void Override(string root) => _root = Path.GetFullPath(root);

    private static string Find()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "DominoRush.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (DominoRush.slnx) not found; pass --repo.");
    }
}

public sealed class FakeClock(DateTimeOffset start) : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = start;

    public void Advance(TimeSpan by) => UtcNow += by;

    public void Set(DateTimeOffset value) => UtcNow = value;
}

/// <summary>Deterministic ids; shared across simulated restarts like any outside id source.</summary>
public sealed class SequentialIdGenerator : IIdGenerator
{
    private int _next;

    public string NewId(string prefix) =>
        string.Create(CultureInfo.InvariantCulture, $"{prefix}_{Interlocked.Increment(ref _next):D6}");
}

/// <summary>Counts streams and bytes drawn, to prove which operations consume randomness.</summary>
public sealed class CountingRandomFactory(IRandomStreamFactory inner) : IRandomStreamFactory
{
    public int StreamsCreated { get; private set; }

    public long BytesDrawn { get; private set; }

    public IRandomStream Create(string purpose, string randomContextId)
    {
        StreamsCreated++;
        return new CountingStream(inner.Create(purpose, randomContextId), this);
    }

    private sealed class CountingStream(IRandomStream inner, CountingRandomFactory owner) : IRandomStream
    {
        public ulong NextUInt64()
        {
            owner.BytesDrawn += sizeof(ulong);
            return inner.NextUInt64();
        }

        public long NextInt64(long exclusiveMax)
        {
            owner.BytesDrawn += sizeof(ulong);
            return inner.NextInt64(exclusiveMax);
        }

        public long NextInt64Inclusive(long minInclusive, long maxInclusive)
        {
            owner.BytesDrawn += sizeof(ulong);
            return inner.NextInt64Inclusive(minInclusive, maxInclusive);
        }

        public void NextBytes(Span<byte> buffer)
        {
            owner.BytesDrawn += buffer.Length;
            inner.NextBytes(buffer);
        }
    }
}

public static class SpecJson
{
    /// <summary>The exact serializer the HTTP API uses, so byte comparisons mean what the client sees.</summary>
    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, ApiJson.Options);

    public static JsonObject LoadRepoConfig() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, "game-config.v1.json")))!.AsObject();
}

/// <summary>
/// An isolated world: temporary data and config directories, a fake clock, deterministic ids and a
/// fixed random key. <see cref="Restart"/> rebuilds every service from disk to simulate a process restart.
/// </summary>
public sealed class TestWorld : IDisposable
{
    public static readonly DateTimeOffset Epoch = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private int _keyCounter;

    private TestWorld(string root, byte[] key)
    {
        Root = root;
        DataDirectory = Path.Combine(root, "data");
        ConfigDirectory = Path.Combine(root, "config");
        Key = key;
    }

    public static byte[] DefaultKey { get; } = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    public string Root { get; }

    public string DataDirectory { get; }

    public string ConfigDirectory { get; }

    /// <summary>Dev sandbox config of this world; never the repository's config/dev file.</summary>
    public string DevConfigFile => Path.Combine(Root, "dev-config", DevSandbox.ConfigFileName);

    public byte[] Key { get; }

    public FakeClock Clock { get; } = new(Epoch);

    public SequentialIdGenerator Ids { get; } = new();

    public Action<string, AtomicWritePhase>? FaultHook { get; set; }

    public int IdempotencyRetention { get; set; } = 500;

    public List<string> Diagnostics { get; } = [];

    public LocalGameHost Host { get; private set; } = null!;

    public string PlayerId { get; private set; } = string.Empty;

    public string StatePath => Host.FileRepository!.StatePath(PlayerId);

    public static TestWorld Create(Action<JsonObject>? configure = null, byte[]? key = null, bool start = true)
    {
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        var world = new TestWorld(root, key ?? DefaultKey);
        Directory.CreateDirectory(world.ConfigDirectory);
        File.Copy(Path.Combine(RepoPaths.ConfigDirectory, FileGameConfigProvider.SchemaFileName), Path.Combine(world.ConfigDirectory, FileGameConfigProvider.SchemaFileName));
        string rewardsSource = Path.Combine(RepoPaths.ConfigDirectory, "build", "rewards.json");
        if (File.Exists(rewardsSource))
        {
            string rewardsTarget = Path.Combine(world.ConfigDirectory, "build");
            Directory.CreateDirectory(rewardsTarget);
            File.Copy(rewardsSource, Path.Combine(rewardsTarget, "rewards.json"));
        }

        string levelSource = Path.Combine(RepoPaths.ConfigDirectory, "build", "levels");
        if (Directory.Exists(levelSource))
        {
            string levelTarget = Path.Combine(world.ConfigDirectory, "build", "levels");
            Directory.CreateDirectory(levelTarget);
            foreach (string file in Directory.GetFiles(levelSource, "*.json"))
            {
                File.Copy(file, Path.Combine(levelTarget, Path.GetFileName(file)));
            }
        }
        var config = SpecJson.LoadRepoConfig();
        configure?.Invoke(config);
        world.WriteConfig(config);
        if (start)
        {
            world.Restart();
        }

        return world;
    }

    public void WriteConfig(JsonObject config)
    {
        string version = config["configVersion"]!.GetValue<string>();
        File.WriteAllText(Path.Combine(ConfigDirectory, $"game-config.{version}.json"), config.ToJsonString());
    }

    /// <summary>Simulates a process restart: only the disk and the outside world (clock, ids) survive.</summary>
    public void Restart()
    {
        Host = new LocalGameHost(new LocalGameHostOptions(
            DataDirectory,
            ConfigDirectory,
            Clock,
            Ids,
            Key,
            (path, phase) => FaultHook?.Invoke(path, phase),
            Diagnostics.Add,
            IdempotencyRetention));
        PlayerId = Host.EnsureLocalPlayer.ExecuteAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <summary>Arms a one-shot crash at <paramref name="phase"/> for files whose path ends with <paramref name="fileSuffix"/>.</summary>
    public void CrashOnce(string fileSuffix, AtomicWritePhase phase)
    {
        FaultHook = (path, current) =>
        {
            if (current == phase && path.EndsWith(fileSuffix, StringComparison.OrdinalIgnoreCase))
            {
                FaultHook = null;
                throw new SimulatedCrashException($"Simulated crash at {phase} for {Path.GetFileName(path)}.");
            }
        };
    }

    public string NextKey(string label) =>
        string.Create(CultureInfo.InvariantCulture, $"{label}-{Interlocked.Increment(ref _keyCounter):D6}");

    public PlayerDocument Document() =>
        Host.Repository.LoadAsync(PlayerId, CancellationToken.None).GetAwaiter().GetResult()
        ?? throw new InvalidOperationException("No player document.");

    public PlayerState State() => Document().State;

    public byte[] StateBytes() => File.ReadAllBytes(StatePath);

    public Task<GameResult<PlaceResponse>> PlaceAsync(string? key = null, long? expectedRevision = null) =>
        Host.PlaceStone.ExecuteAsync(PlayerId, new PlaceCommand(key ?? NextKey("place"), expectedRevision ?? State().Revision), CancellationToken.None);

    public async Task PlaceManyAsync(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Check.Ok(await PlaceAsync(), $"place #{i + 1}");
        }
    }

    public Task<GameResult<ToppleResponse>> ToppleAsync(string? key = null, string mode = AnimationModes.Normal, long? expectedRevision = null, string? sequenceId = null)
    {
        var state = State();
        return Host.ToppleSequence.ExecuteAsync(
            PlayerId,
            new ToppleCommand(key ?? NextKey("topple"), expectedRevision ?? state.Revision, sequenceId ?? state.ActiveSequence.SequenceId, mode),
            CancellationToken.None);
    }

    public async Task<BootstrapResponse> BootstrapAsync() =>
        Check.Ok(await Host.GetBootstrapState.ExecuteAsync(PlayerId, CancellationToken.None), "bootstrap");

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: a temp folder left behind does not affect other worlds.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>The real Kestrel server on a free loopback port, wired to a <see cref="TestWorld"/>.</summary>
public sealed class TestServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private TestServer(WebApplication app, HttpClient client)
    {
        _app = app;
        Client = client;
    }

    public HttpClient Client { get; }

    public static async Task<TestServer> StartAsync(TestWorld world, bool devAdmin = false, bool devMode = false)
    {
        var app = ServerApp.Build(new ServerOptions
        {
            DataDirectory = world.DataDirectory,
            ConfigDirectory = world.ConfigDirectory,
            WebRoot = RepoPaths.WebRoot,
            Port = 0,
            EnableDevAdmin = devAdmin,
            DevMode = devMode,
            DevConfigFile = devMode ? world.DevConfigFile : null,
            Quiet = true,
            Clock = world.Clock,
            Ids = world.Ids,
            RandomKey = world.Key,
            FaultHook = (path, phase) => world.FaultHook?.Invoke(path, phase),
        });
        await app.StartAsync();
        var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(app.Urls.First()),
            Timeout = TimeSpan.FromSeconds(30),
        };
        return new TestServer(app, client);
    }

    public Task<HttpResponseMessage> PostAsync(string path, string? json, string? idempotencyKey, string contentType = "application/json")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8);
            request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        }

        if (idempotencyKey is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        return Client.SendAsync(request);
    }

    public async Task<(int Status, string Body, HttpResponseMessage Response)> SendAsync(Func<Task<HttpResponseMessage>> send)
    {
        var response = await send();
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(), response);
    }

    public async Task<JsonObject> BootstrapAsync()
    {
        var response = await Client.GetAsync("/api/v1/bootstrap");
        string body = await response.Content.ReadAsStringAsync();
        Check.Equal(200, (int)response.StatusCode, "bootstrap status " + body);
        return JsonNode.Parse(body)!.AsObject();
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
