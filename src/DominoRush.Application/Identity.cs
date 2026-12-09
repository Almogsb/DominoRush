using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>
/// Who plays, as an authentication mode proved it (ADR-0013): a provider, which is the namespace of the subject
/// (<c>dev</c> for dev users, <c>jwt-…</c> derived from a token issuer), and the subject within it. The client never
/// names a player id: the server maps the identity to its player through <see cref="IPlayerDirectory"/>.
/// </summary>
public sealed record PlayerIdentity
{
    public const int MaxProviderLength = 40;

    /// <summary>The OpenID Connect limit for <c>sub</c>.</summary>
    public const int MaxSubjectLength = 255;

    public PlayerIdentity(string provider, string subject)
    {
        if (!IsValidProvider(provider))
        {
            throw new ArgumentException("An identity provider is 1-40 characters of a-z, 0-9 and '-', starting with a letter or digit.", nameof(provider));
        }

        if (!IsValidSubject(subject))
        {
            throw new ArgumentException("An identity subject is 1-255 visible ASCII characters.", nameof(subject));
        }

        Provider = provider;
        Subject = subject;
        SubjectHash = HashOf(provider, subject);
    }

    public string Provider { get; }

    /// <summary>Kept in memory only; it is never written to a file or a log (see <see cref="SubjectHash"/>).</summary>
    public string Subject { get; }

    /// <summary>
    /// Hex SHA-256 of the domain-separated pair (provider, subject): the only form of the subject that is stored or
    /// logged. The prefix makes it specific to this application, so it cannot be matched against plain hashes elsewhere.
    /// </summary>
    public string SubjectHash { get; }

    public static bool IsValidProvider(string? provider) =>
        provider is { Length: >= 1 and <= MaxProviderLength }
        && (char.IsAsciiLetterLower(provider[0]) || char.IsAsciiDigit(provider[0]))
        && provider.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');

    /// <summary>Visible ASCII only: no spaces, control characters or other scripts that could hide a second identity.</summary>
    public static bool IsValidSubject(string? subject) =>
        subject is { Length: >= 1 and <= MaxSubjectLength } && subject.All(c => c is >= '!' and <= '~');

    /// <summary>The formula is part of the storage format: <c>SHA-256("DominoRush player identity v1\n" + provider + "\n" + subject)</c>.</summary>
    public static string HashOf(string provider, string subject) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"DominoRush player identity v1\n{provider}\n{subject}")));

    /// <summary>Safe for logs: the provider and a prefix of the hash, never the subject.</summary>
    public override string ToString() => $"{Provider}:{SubjectHash[..12]}";
}

/// <summary>
/// Identity to player mapping of the shared modes, kept apart from <see cref="IGameRepository"/> so that a database
/// adapter can implement it with a unique key. A binding is created once and never replaced or reassigned.
/// </summary>
public interface IPlayerDirectory
{
    /// <summary>The player bound to <paramref name="identity"/>, or null when it has none yet.</summary>
    Task<string?> FindPlayerAsync(PlayerIdentity identity, CancellationToken cancellationToken);

    /// <summary>
    /// Insert-if-absent: binds the identity to <paramref name="candidatePlayerId"/> unless a binding exists, and returns the
    /// player bound now, which is the candidate or the winner of an earlier or concurrent bind. Concurrent first requests of
    /// one identity therefore all end on the same player.
    /// </summary>
    Task<string> BindPlayerAsync(PlayerIdentity identity, string candidatePlayerId, CancellationToken cancellationToken);
}

/// <summary>
/// The player of an authenticated identity, created on first use (bootstrap). Idempotent and crash-safe: the identity
/// is bound first (insert-if-absent), then the player document is created with the create-only save
/// (<c>expectedRevision: null</c>). A crash in between leaves a binding without a document, which the next call completes;
/// a document is never created without its binding, so no player can be orphaned.
/// </summary>
public sealed class EnsurePlayer(GameContext context, IPlayerDirectory directory)
{
    // Player documents are never deleted while the server runs (a restore needs it stopped), so a player seen once stays.
    private readonly ConcurrentDictionary<string, bool> _ready = new(StringComparer.Ordinal);

    public async Task<string> ExecuteAsync(PlayerIdentity identity, CancellationToken cancellationToken)
    {
        string playerId = await directory.FindPlayerAsync(identity, cancellationToken)
            ?? await directory.BindPlayerAsync(identity, context.Ids.NewId("player"), cancellationToken);
        if (!RequestValidation.IsValidEntityId(playerId))
        {
            throw new InvalidDataException("The identity binding names an invalid player id.");
        }

        if (!_ready.ContainsKey(playerId))
        {
            await CreateIfMissingAsync(playerId, cancellationToken);
            _ready[playerId] = true;
        }

        return playerId;
    }

    private async Task CreateIfMissingAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        if (await context.Repository.LoadAsync(playerId, cancellationToken) is not null)
        {
            return;
        }

        var active = context.Configs.Active;
        var created = PlayerFactory.Create(playerId, context.Ids.NewId("seq"), active, context.Clock.UtcNow);
        var state = PerfectTargets.Ensure(created, active, context.Random);
        InvariantGuard.Ensure(state);
        try
        {
            await context.Repository.SaveAsync(new PlayerDocument(PlayerDocument.CurrentSchemaVersion, state, []), expectedRevision: null, cancellationToken);
        }
        catch (PlayerConflictException)
        {
            // Another server sharing the store created the document first: the player exists, which is all that is needed.
        }
    }
}
