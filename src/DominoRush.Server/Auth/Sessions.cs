using System.Security.Cryptography;
using System.Text;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Server.Auth;

/// <summary>
/// One signed-in session. It carries only what the server needs to answer a cookie: the player it is bound to
/// (provider + subject, never a token), the display name, the CSRF token and the times. A token or refresh
/// token never reaches the store (ADR-0035).
/// </summary>
public sealed record SessionRecord(
    string Provider,
    string Subject,
    string DisplayName,
    string CsrfToken,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt,
    DateTimeOffset ExpiresAt);

/// <summary>A session id and its record; the id is the only value the cookie carries.</summary>
public sealed record SessionGrant(string Id, SessionRecord Record);

/// <summary>The result of reading a session id: the record, and a new id when the session was rotated.</summary>
public readonly record struct SessionRead(SessionRecord? Record, string? RotatedId);

/// <summary>
/// The session contract. A production deployment uses a shared implementation (Redis) so a restart or a second
/// instance keeps every session; the in-process store is the default for local development and the spec runner.
/// Ids and CSRF tokens are 256-bit random values, never derived from a player.
/// </summary>
public interface ISessionStore
{
    TimeSpan Lifetime { get; }

    SessionGrant Create(PlayerIdentity identity, string displayName);

    /// <summary>Reads a session, slides its expiry, and rotates its id once per rotation window (ADR-0035).</summary>
    SessionRead Read(string id);

    bool Remove(string id);

    /// <summary>Active (unexpired) sessions; diagnostics and specs only.</summary>
    int Count { get; }
}

public static class SessionSecrets
{
    /// <summary>32 random bytes, base64url. 43 characters, URL and cookie safe.</summary>
    public static string New() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string Base64Url(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public static class CsrfTokens
{
    /// <summary>Constant-time comparison; a missing or different-length value is never equal.</summary>
    public static bool Matches(string? expected, string? provided)
    {
        if (expected is not { Length: > 0 } || provided is not { Length: > 0 })
        {
            return false;
        }

        byte[] left = Encoding.UTF8.GetBytes(expected);
        byte[] right = Encoding.UTF8.GetBytes(provided);
        return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
    }
}

/// <summary>
/// In-process <see cref="ISessionStore"/>: a single instance, ideal for local development and tests. Entries are
/// pruned on access, so a long-idle server does not accumulate expired sessions.
/// </summary>
public sealed class InMemorySessionStore(IClock clock, TimeSpan? lifetime = null, TimeSpan? rotateAfter = null) : ISessionStore
{
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(7);
    public static readonly TimeSpan DefaultRotateAfter = TimeSpan.FromHours(24);

    private readonly Dictionary<string, Entry> _sessions = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public TimeSpan Lifetime { get; } = lifetime ?? DefaultLifetime;

    private TimeSpan RotateAfter { get; } = rotateAfter ?? DefaultRotateAfter;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                Prune(clock.UtcNow);
                return _sessions.Count;
            }
        }
    }

    public SessionGrant Create(PlayerIdentity identity, string displayName)
    {
        DateTimeOffset now = clock.UtcNow;
        string csrf = SessionSecrets.New();
        var record = new SessionRecord(
            identity.Provider,
            identity.Subject,
            displayName,
            csrf,
            now,
            now,
            now + Lifetime);
        lock (_gate)
        {
            Prune(now);
            string id = NewId();
            _sessions[id] = new Entry(record, now + RotateAfter);
            return new SessionGrant(id, record);
        }
    }

    public SessionRead Read(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64)
        {
            return new SessionRead(null, null);
        }

        DateTimeOffset now = clock.UtcNow;
        lock (_gate)
        {
            if (!_sessions.TryGetValue(id, out Entry? entry))
            {
                Prune(now);
                return new SessionRead(null, null);
            }

            if (entry.Record.ExpiresAt <= now)
            {
                _sessions.Remove(id);
                return new SessionRead(null, null);
            }

            if (now >= entry.RotateAt)
            {
                // Rolling renewal: a fresh id and CSRF token, the same player and creation time.
                string rotated = NewId();
                var renewed = entry.Record with
                {
                    CsrfToken = SessionSecrets.New(),
                    LastSeenAt = now,
                    ExpiresAt = now + Lifetime,
                };
                _sessions.Remove(id);
                _sessions[rotated] = new Entry(renewed, now + RotateAfter);
                return new SessionRead(renewed, rotated);
            }

            var seen = entry.Record with { LastSeenAt = now };
            _sessions[id] = entry with { Record = seen };
            return new SessionRead(seen, null);
        }
    }

    public bool Remove(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        lock (_gate)
        {
            return _sessions.Remove(id);
        }
    }

    private string NewId()
    {
        string id = SessionSecrets.New();
        while (_sessions.ContainsKey(id))
        {
            id = SessionSecrets.New();
        }

        return id;
    }

    private void Prune(DateTimeOffset now)
    {
        foreach (string expired in _sessions.Where(pair => pair.Value.Record.ExpiresAt <= now).Select(pair => pair.Key).ToList())
        {
            _sessions.Remove(expired);
        }
    }

    private sealed record Entry(SessionRecord Record, DateTimeOffset RotateAt);
}

/// <summary>The two cookies of a BFF session (ADR-0035): an opaque HttpOnly session id and a readable CSRF token.</summary>
public static class SessionCookies
{
    public const string SessionName = "dr_session";
    public const string CsrfName = "dr_csrf";

    public static string? SessionId(HttpContext http) => http.Request.Cookies[SessionName];

    public static string? Csrf(HttpContext http) => http.Request.Cookies[CsrfName];

    public static void Write(HttpContext http, SessionGrant grant, DateTimeOffset now)
    {
        var session = new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            IsEssential = true,
            MaxAge = grant.Record.ExpiresAt - now,
        };
        http.Response.Cookies.Append(SessionName, grant.Id, session);

        var csrf = new CookieOptions
        {
            HttpOnly = false,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            IsEssential = true,
            MaxAge = grant.Record.ExpiresAt - now,
        };
        http.Response.Cookies.Append(CsrfName, grant.Record.CsrfToken, csrf);
    }

    public static void Clear(HttpContext http)
    {
        var session = new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            IsEssential = true,
            MaxAge = TimeSpan.Zero,
        };
        http.Response.Cookies.Append(SessionName, string.Empty, session);

        var csrf = new CookieOptions
        {
            HttpOnly = false,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            IsEssential = true,
            MaxAge = TimeSpan.Zero,
        };
        http.Response.Cookies.Append(CsrfName, string.Empty, csrf);
    }
}
