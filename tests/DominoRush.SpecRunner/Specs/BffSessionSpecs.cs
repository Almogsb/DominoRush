using System.Text.RegularExpressions;
using DominoRush.Application;
using DominoRush.Server;
using DominoRush.Server.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace DominoRush.SpecRunner;

/// <summary>
/// The BFF session contract (ADR-0035, WP2): opaque ids, rolling expiry, rotation, removal and the cookie
/// flags. The HTTP flow (AUTH-09..AUTH-14) plugs its sign-in into this store; the store itself must be
/// correct under concurrency and time before any endpoint is exposed.
/// </summary>
internal static class BffSessionSpecs
{
    private static readonly PlayerIdentity Alice = new("oidc-test", "alice");

    [Spec("AUTH-15", "A BFF session id and CSRF token are 256-bit URL-safe secrets; sessions roll, rotate, expire and are removed; the cookie carries HttpOnly/Secure/Lax")]
    public static void SessionStoreAndCookies()
    {
        var clock = new FakeClock(TestWorld.Epoch);
        var store = new InMemorySessionStore(clock);
        Check.Equal(TimeSpan.FromDays(7), store.Lifetime, "a seven-day lifetime");

        var grant = store.Create(Alice, "Alice");
        Check.Equal(43, grant.Id.Length, "a 43-character base64url id");
        Check.True(Regex.IsMatch(grant.Id, "^[A-Za-z0-9_-]{43}$"), "the id is URL and cookie safe");
        Check.Equal(43, grant.Record.CsrfToken.Length, "a 43-character CSRF token");
        Check.True(grant.Id != grant.Record.CsrfToken, "the CSRF token is not the session id");
        Check.Equal("oidc-test", grant.Record.Provider, "the provider");
        Check.Equal("alice", grant.Record.Subject, "the subject");
        Check.Equal("Alice", grant.Record.DisplayName, "the display name");
        Check.Equal(TestWorld.Epoch, grant.Record.CreatedAt, "created at");
        Check.Equal(TestWorld.Epoch + TimeSpan.FromDays(7), grant.Record.ExpiresAt, "expires after the lifetime");
        Check.Equal(1, store.Count, "one active session");

        var ids = Enumerable.Range(0, 500).Select(i => store.Create(new PlayerIdentity("oidc-test", "user-" + i), "User " + i)).ToList();
        Check.Equal(500, ids.Select(g => g.Id).Distinct(StringComparer.Ordinal).Count(), "500 sessions get distinct ids");
        Check.Equal(500, ids.Select(g => g.Record.CsrfToken).Distinct(StringComparer.Ordinal).Count(), "and distinct CSRF tokens");
        Check.Equal(501, store.Count, "all are active");

        clock.Advance(TimeSpan.FromHours(2));
        var read = store.Read(grant.Id);
        Check.Equal("alice", read.Record?.Subject, "a valid session is found");
        Check.True(read.RotatedId is null, "it is not rotated before the window");
        Check.Equal(clock.UtcNow, read.Record!.LastSeenAt, "reading slides the last-seen time");

        clock.Advance(TimeSpan.FromHours(23));
        var rotated = store.Read(grant.Id);
        Check.True(rotated.RotatedId is not null, "a day-old session rotates");
        Check.Equal(null, store.Read(grant.Id).Record, "the old id is dead after rotation");
        Check.NotEqual(grant.Id, rotated.RotatedId, "the new id differs");
        Check.NotEqual(grant.Record.CsrfToken, rotated.Record!.CsrfToken, "the CSRF token rotates too");
        Check.Equal(grant.Record.CreatedAt, rotated.Record!.CreatedAt, "the creation time survives");
        Check.Equal(clock.UtcNow + TimeSpan.FromDays(7), rotated.Record.ExpiresAt, "rotation extends the expiry");
        Check.Equal("alice", rotated.Record.Subject, "the same player");

        clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromSeconds(1));
        Check.Equal(null, store.Read(rotated.RotatedId!).Record, "an expired session is not found");
        Check.Equal(0, store.Count, "expired sessions are pruned on access");

        var removed = store.Create(new PlayerIdentity("oidc-test", "bob"), "Bob");
        Check.True(store.Remove(removed.Id), "a session can be removed (logout)");
        Check.False(store.Remove(removed.Id), "a second removal is a no-op");
        Check.Equal(null, store.Read(removed.Id).Record, "the removed session is refused");

        var concurrent = new InMemorySessionStore(new FakeClock(TestWorld.Epoch));
        var created = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 2000, i =>
        {
            var g = concurrent.Create(new PlayerIdentity("oidc-test", "p-" + (i % 50)), "P" + (i % 50));
            if (concurrent.Read(g.Id).Record is null)
            {
                created.Add("missing");
            }

            if (i % 7 == 0)
            {
                concurrent.Remove(g.Id);
            }
        });
        Check.Equal(0, created.Count, "a session created concurrently is always readable");
        Check.True(concurrent.Count >= 2000 - (2000 / 7 + 1), "removals are the only losses");

        Check.True(CsrfTokens.Matches("token-value", "token-value"), "the CSRF comparison accepts the same token");
        Check.False(CsrfTokens.Matches("token-value", "token-valuE"), "a different token is refused");
        Check.False(CsrfTokens.Matches(null, "token-value"), "no expected token is refused");
        Check.False(CsrfTokens.Matches("token-value", null), "no provided token is refused");
        Check.False(CsrfTokens.Matches("token-value", "token-value "), "a length difference is refused");

        var http = new DefaultHttpContext();
        SessionCookies.Write(http, grant, TestWorld.Epoch);
        var cookies = SetCookieHeaderValue.ParseList(http.Response.Headers.SetCookie.Select(v => v ?? string.Empty).ToList()).ToDictionary(c => c.Name.ToString(), StringComparer.Ordinal);
        Check.True(cookies.ContainsKey(SessionCookies.SessionName) && cookies.ContainsKey(SessionCookies.CsrfName), "both cookies are written");

        var session = cookies[SessionCookies.SessionName];
        Check.Equal(grant.Id, session.Value.ToString(), "the session cookie carries the id");
        Check.True(session.HttpOnly == true, "the session cookie is HttpOnly");
        Check.True(session.Secure == true, "the session cookie is Secure");
        Check.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Lax, session.SameSite, "Lax survives the provider redirect");
        Check.Equal("/", session.Path.ToString(), "the cookie is scoped to the site");
        Check.Equal(TimeSpan.FromDays(7), session.MaxAge!.Value, "the cookie lives as long as the session");

        var csrf = cookies[SessionCookies.CsrfName];
        Check.True(csrf.HttpOnly == false, "the CSRF cookie is readable by the page (double submit)");
        Check.Equal(grant.Record.CsrfToken, csrf.Value.ToString(), "the CSRF cookie carries the token");
        Check.True(csrf.Secure == true, "the CSRF cookie is Secure");

        var clearedHttp = new DefaultHttpContext();
        SessionCookies.Clear(clearedHttp);
        var cleared = SetCookieHeaderValue.ParseList(clearedHttp.Response.Headers.SetCookie.Select(v => v ?? string.Empty).ToList()).ToDictionary(c => c.Name.ToString(), StringComparer.Ordinal);
        Check.Equal(string.Empty, cleared[SessionCookies.SessionName].Value.ToString(), "logout clears the session cookie");
        Check.Equal(TimeSpan.Zero, cleared[SessionCookies.SessionName].MaxAge, "logout expires it at once");
        Check.Equal(string.Empty, cleared[SessionCookies.CsrfName].Value.ToString(), "logout clears the CSRF cookie");
    }
}




