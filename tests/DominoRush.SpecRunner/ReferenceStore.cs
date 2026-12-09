using System.Collections.Concurrent;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.SpecRunner;

/// <summary>
/// The shared-database contract of ADR-0011, modelled in memory. Several server instances use one store at the same
/// time, each through its own <see cref="ReferenceRepository"/> with its own player locks, as separate processes would:
/// only the store's compare-and-swap keeps them consistent. Player documents are replaced whole and runs are
/// insert-only; both are immutable records, so instances never share mutable state.
/// </summary>
internal sealed class ReferenceStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, PlayerDocument> _players = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ToppleRun> _runs = new(StringComparer.Ordinal);
    private string? _localPlayerId;
    private int _conflicts;

    /// <summary>Saves that found another writer's revision and changed nothing.</summary>
    public int Conflicts => Volatile.Read(ref _conflicts);

    /// <summary>
    /// Called with (instance, step) after every player load ("loaded") and around every save ("saving", "saved"), so
    /// specs can force an exact interleaving of two instances.
    /// </summary>
    public Func<string, string, Task>? Hook { get; set; }

    public string? LocalPlayerId
    {
        get
        {
            lock (_gate)
            {
                return _localPlayerId;
            }
        }

        set
        {
            lock (_gate)
            {
                _localPlayerId = value;
            }
        }
    }

    public PlayerDocument? Player(string playerId)
    {
        lock (_gate)
        {
            return _players.GetValueOrDefault(playerId);
        }
    }

    /// <summary>The compare-and-swap of <see cref="IGameRepository.SaveAsync"/>: one atomic check and replace.</summary>
    public void Save(PlayerDocument document, long? expectedRevision)
    {
        string playerId = document.State.PlayerId;
        lock (_gate)
        {
            long? stored = _players.TryGetValue(playerId, out var current) ? current.State.Revision : null;
            if (stored != expectedRevision)
            {
                _conflicts++;
                throw new PlayerConflictException(playerId, expectedRevision, stored);
            }

            _players[playerId] = document;
        }
    }

    public void InsertRun(ToppleRun run)
    {
        lock (_gate)
        {
            if (!_runs.TryAdd(RunKey(run.PlayerId, run.RunId), run))
            {
                throw new IOException($"Topple run {run.RunId} already exists; runs are immutable.");
            }
        }
    }

    public ToppleRun? Run(string playerId, string runId)
    {
        lock (_gate)
        {
            return _runs.GetValueOrDefault(RunKey(playerId, runId));
        }
    }

    public IReadOnlyList<string> RunIds(string playerId)
    {
        lock (_gate)
        {
            return _runs.Values.Where(r => r.PlayerId == playerId).Select(r => r.RunId).Order(StringComparer.Ordinal).ToList();
        }
    }

    public IReadOnlyList<string> PlayerIds()
    {
        lock (_gate)
        {
            return _players.Keys.Order(StringComparer.Ordinal).ToList();
        }
    }

    public Task OnAsync(string instance, string step) => Hook?.Invoke(instance, step) ?? Task.CompletedTask;

    private static string RunKey(string playerId, string runId) => playerId + "/" + runId;
}

/// <summary>One server instance's connection to a <see cref="ReferenceStore"/>; its player locks are its own.</summary>
internal sealed class ReferenceRepository(ReferenceStore store, string instance) : IGameRepository
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    public async Task<IAsyncDisposable> LockPlayerAsync(string playerId, CancellationToken cancellationToken)
    {
        var gate = _locks.GetOrAdd(playerId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        return new Releaser(gate);
    }

    public async Task<PlayerDocument?> LoadAsync(string playerId, CancellationToken cancellationToken)
    {
        var document = store.Player(playerId);
        await store.OnAsync(instance, "loaded");
        return document;
    }

    public async Task SaveAsync(PlayerDocument document, long? expectedRevision, CancellationToken cancellationToken)
    {
        await store.OnAsync(instance, "saving");
        store.Save(document, expectedRevision);
        await store.OnAsync(instance, "saved");
    }

    public Task SaveRunAsync(ToppleRun run, CancellationToken cancellationToken)
    {
        store.InsertRun(run);
        return Task.CompletedTask;
    }

    public Task<ToppleRun?> LoadRunAsync(string playerId, string runId, CancellationToken cancellationToken) =>
        Task.FromResult(store.Run(playerId, runId));

    public Task<string?> GetLocalPlayerIdAsync(CancellationToken cancellationToken) => Task.FromResult(store.LocalPlayerId);

    public Task SetLocalPlayerIdAsync(string playerId, CancellationToken cancellationToken)
    {
        store.LocalPlayerId = playerId;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListPlayerIdsAsync(CancellationToken cancellationToken) => Task.FromResult(store.PlayerIds());

    public Task<IReadOnlyList<string>> ListRunIdsAsync(string playerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(store.RunIds(playerId).Order(StringComparer.Ordinal).ToList());

    private sealed class Releaser(SemaphoreSlim gate) : IAsyncDisposable
    {
        private int _released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                gate.Release();
            }

            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Write-once config snapshots shared by every instance, like the database's snapshot table.</summary>
internal sealed class ReferenceSnapshotStore(IGameConfigProvider configs) : IConfigSnapshotStore
{
    private readonly ConcurrentDictionary<string, ConfigSnapshot> _snapshots = new(StringComparer.Ordinal);

    public Task SaveAsync(ConfigSnapshot snapshot, CancellationToken cancellationToken)
    {
        _snapshots.TryAdd(snapshot.Fingerprint, snapshot);
        return Task.CompletedTask;
    }

    public Task<GameConfig?> LoadAsync(string fingerprint, CancellationToken cancellationToken)
    {
        var config = _snapshots.TryGetValue(fingerprint, out var snapshot) ? configs.Find(snapshot.ConfigVersion) : null;
        return Task.FromResult(config is not null && configs.SnapshotOf(config).Fingerprint == fingerprint ? config : null);
    }
}
