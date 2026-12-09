using System.Collections.Concurrent;
using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>One identity binding: <c>identities/{provider}/{subjectHash}.json</c>. The raw subject is never stored.</summary>
public sealed record IdentityBinding(int Format, string Provider, string SubjectHash, string PlayerId, DateTimeOffset CreatedAt);

/// <summary>
/// File implementation of <see cref="IPlayerDirectory"/> for the shared authentication modes (ADR-0013). Layout under the
/// data directory: <c>identities/{provider}/{subjectHash}.json</c>, one immutable file per identity, named by
/// <see cref="PlayerIdentity.SubjectHash"/> so that no subject (a user name, an e-mail-like id) appears in a path or a file.
/// A binding is committed by renaming a flushed temporary file onto its name <em>without</em> overwrite: the rename is
/// atomic and create-only, so concurrent binds of one identity (threads, or another process) end on the first one, and a
/// binding is never replaced. The <c>identities</c> directory is created only by the first binding, so the
/// <c>local</c> mode leaves the data directory exactly as before.
/// </summary>
public sealed class FilePlayerDirectory : IPlayerDirectory
{
    public const string DirectoryName = "identities";
    public const int CurrentFormat = 1;

    private static readonly JsonSerializerOptions Json = PersistenceJson.Options;

    private readonly string _root;
    private readonly IClock _clock;
    private readonly AtomicFileWriter _writer;

    // Bindings are immutable, so a binding read or written once is cached for the life of the process.
    private readonly ConcurrentDictionary<string, string> _bound = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);

    public FilePlayerDirectory(string dataDirectory, IClock clock, Action<string, AtomicWritePhase>? faultHook = null)
    {
        _root = Path.Combine(Path.GetFullPath(dataDirectory), DirectoryName);
        _clock = clock;
        _writer = new AtomicFileWriter(faultHook);
    }

    public string PathFor(PlayerIdentity identity)
    {
        string path = Path.GetFullPath(Path.Combine(_root, identity.Provider, identity.SubjectHash + ".json"));

        // Defense in depth on top of the provider charset and the hex hash: the binding must stay under identities/.
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("An identity path escapes the identities directory.", nameof(identity));
        }

        return path;
    }

    public Task<string?> FindPlayerAsync(PlayerIdentity identity, CancellationToken cancellationToken)
    {
        string key = KeyOf(identity);
        if (_bound.TryGetValue(key, out string? cached))
        {
            return Task.FromResult<string?>(cached);
        }

        string path = PathFor(identity);
        if (!File.Exists(path))
        {
            return Task.FromResult<string?>(null);
        }

        string playerId = Read(path, identity);
        _bound[key] = playerId;
        return Task.FromResult<string?>(playerId);
    }

    public async Task<string> BindPlayerAsync(PlayerIdentity identity, string candidatePlayerId, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidEntityId(candidatePlayerId))
        {
            throw new ArgumentException("Invalid player id.", nameof(candidatePlayerId));
        }

        string key = KeyOf(identity);
        var gate = _gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await FindPlayerAsync(identity, cancellationToken).ConfigureAwait(false) is { } existing)
            {
                return existing;
            }

            string path = PathFor(identity);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var binding = new IdentityBinding(CurrentFormat, identity.Provider, identity.SubjectHash, candidatePlayerId, _clock.UtcNow);
            string winner = _writer.WriteOnce(path, JsonSerializer.SerializeToUtf8Bytes(binding, Json))
                ? candidatePlayerId
                : Read(path, identity);
            _bound[key] = winner;
            return winner;
        }
        finally
        {
            gate.Release();
        }
    }

    private static string KeyOf(PlayerIdentity identity) => identity.Provider + "/" + identity.SubjectHash;

    /// <summary>A damaged binding fails closed: creating another player would hide the stored progress (restore a backup).</summary>
    private static string Read(string path, PlayerIdentity identity)
    {
        IdentityBinding? binding;
        try
        {
            binding = JsonSerializer.Deserialize<IdentityBinding>(File.ReadAllBytes(path), Json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Identity binding {Path.GetFileName(path)} is unreadable; restore it from a backup.", ex);
        }

        if (binding is null
            || binding.Format != CurrentFormat
            || !string.Equals(binding.Provider, identity.Provider, StringComparison.Ordinal)
            || !string.Equals(binding.SubjectHash, identity.SubjectHash, StringComparison.Ordinal)
            || !RequestValidation.IsValidEntityId(binding.PlayerId))
        {
            throw new InvalidDataException($"Identity binding {Path.GetFileName(path)} does not match its location or format; restore it from a backup.");
        }

        return binding.PlayerId;
    }
}
