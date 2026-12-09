using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// Recovers the LocalPrototype player pointer (<c>local-player.json</c>). Without it, a missing or damaged
/// pointer makes the next start create a brand-new player and hide the stored progress. When exactly one
/// stored player exists it is adopted and the pointer rewritten; with several, the start is refused rather
/// than guessing. Everything else passes straight through.
/// </summary>
public sealed class LocalPlayerRecovery(IGameRepository inner, string dataDirectory, Action<string>? diagnostics = null) : IGameRepository
{
    public const string PointerFileName = "local-player.json";

    private readonly string _root = Path.GetFullPath(dataDirectory);
    private readonly Action<string> _diagnostics = diagnostics ?? (_ => { });

    public async Task<string?> GetLocalPlayerIdAsync(CancellationToken cancellationToken)
    {
        string pointer = Path.Combine(_root, PointerFileName);
        string? id;
        try
        {
            id = await inner.GetLocalPlayerIdAsync(cancellationToken);
        }
        catch (JsonException)
        {
            id = null;
        }

        if (id is not null && await HasStateAsync(id, cancellationToken))
        {
            return id;
        }

        var stored = (await inner.ListPlayerIdsAsync(cancellationToken))
            .Where(RequestValidation.IsValidEntityId)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (stored.Count == 0)
        {
            // First start, or the pointed player is gone and nothing else exists: a new player is right.
            return id;
        }

        if (stored.Count > 1)
        {
            throw new InvalidDataException(
                $"{PointerFileName} is missing or does not name a stored player, and {stored.Count} players exist in data/players. "
                + $"Restore {PointerFileName} (or the whole data backup) instead of starting a new player.");
        }

        if (File.Exists(pointer))
        {
            File.Copy(pointer, pointer + ".corrupt", overwrite: true);
        }

        await inner.SetLocalPlayerIdAsync(stored[0], cancellationToken);
        _diagnostics($"{PointerFileName} was missing or damaged; adopted the only stored player {stored[0]}.");
        return stored[0];
    }

    public Task SetLocalPlayerIdAsync(string playerId, CancellationToken cancellationToken) => inner.SetLocalPlayerIdAsync(playerId, cancellationToken);

    public Task<IReadOnlyList<string>> ListPlayerIdsAsync(CancellationToken cancellationToken) => inner.ListPlayerIdsAsync(cancellationToken);


    public Task<IReadOnlyList<string>> ListRunIdsAsync(string playerId, CancellationToken cancellationToken) =>
        inner.ListRunIdsAsync(playerId, cancellationToken);
    public Task<IAsyncDisposable> LockPlayerAsync(string playerId, CancellationToken cancellationToken) => inner.LockPlayerAsync(playerId, cancellationToken);

    public Task<PlayerDocument?> LoadAsync(string playerId, CancellationToken cancellationToken) => inner.LoadAsync(playerId, cancellationToken);

    public Task SaveAsync(PlayerDocument document, long? expectedRevision, CancellationToken cancellationToken) => inner.SaveAsync(document, expectedRevision, cancellationToken);

    public Task SaveRunAsync(ToppleRun run, CancellationToken cancellationToken) => inner.SaveRunAsync(run, cancellationToken);

    public Task<ToppleRun?> LoadRunAsync(string playerId, string runId, CancellationToken cancellationToken) => inner.LoadRunAsync(playerId, runId, cancellationToken);

    private async Task<bool> HasStateAsync(string playerId, CancellationToken cancellationToken)
    {
        try
        {
            return await inner.LoadAsync(playerId, cancellationToken) is not null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            return false;
        }
    }
}

