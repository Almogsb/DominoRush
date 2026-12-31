using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>
/// The server-side OIDC sign-in endpoints (ADR-0035): /auth/login starts the authorization-code + PKCE
/// flow, /auth/callback exchanges the code and sets the HttpOnly session, /auth/logout revokes it. The
/// browser never receives a token; a failure always returns to the board with a generic notice.
/// </summary>
public static class BffEndpoints
{
    public const string FailedReturn = "/?auth=failed";
    public const string SignOutReturn = "/?auth=signed-out";

    public static void Map(
        WebApplication app,
        ServerOptions options,
        LocalGameHost host,
        ISessionStore? sessions,
        LoginTransactions? transactions,
        OidcClient? oidc,
        IClock clock)
    {
        app.MapGet("/auth/login", async (HttpContext http) =>
        {
            if (options.Auth != AuthMode.Oidc || sessions is null || transactions is null || oidc is null || options.Jwt is not { } jwt)
            {
                return Results.NotFound();
            }

            string redirectUri = AbsoluteCallback(http, jwt.RedirectUri);
            http.Response.Headers.CacheControl = "no-store";
            LoginRedirect redirect = await oidc.BeginAsync(redirectUri, http.Request.Query["returnUrl"], http.RequestAborted);
            var cookie = new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/auth",
                IsEssential = true,
                MaxAge = LoginTransactions.Lifetime,
            };
            http.Response.Cookies.Append(LoginTransactions.CookieName, transactions.Protect(redirect.Transaction), cookie);
            return Results.Redirect(redirect.AuthorizeUrl);
        });

        app.MapGet("/auth/callback", async (HttpContext http) =>
        {
            if (options.Auth != AuthMode.Oidc || sessions is null || transactions is null || oidc is null || options.Jwt is not { } jwt)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "no-store";
            LoginTransaction? transaction = transactions.Unprotect(http.Request.Cookies[LoginTransactions.CookieName]);
            ClearTransaction(http);
            if (transaction is null || !CsrfTokens.Matches(transaction.State, http.Request.Query["state"]) || http.Request.Query["code"] is not { Count: 1 } code || string.IsNullOrEmpty(code[0]))
            {
                return Results.Redirect(FailedReturn);
            }

            string redirectUri = AbsoluteCallback(http, jwt.RedirectUri);
            OidcSignIn? signIn;
            try
            {
                signIn = await oidc.CompleteAsync(code[0]!, redirectUri, transaction, http.RequestAborted);
            }
            catch (Exception ex)
            {
                app.Logger.LogError(ex, "OIDC sign-in failed (correlation id {CorrelationId}).", http.TraceIdentifier);
                return Results.Redirect(FailedReturn);
            }

            if (signIn is null)
            {
                return Results.Redirect(FailedReturn);
            }

            await host.EnsurePlayer.ExecuteAsync(new PlayerIdentity(JwtValidator.ProviderFor(jwt.Issuer), signIn.Subject), http.RequestAborted);
            var grant = sessions.Create(new PlayerIdentity(JwtValidator.ProviderFor(jwt.Issuer), signIn.Subject), signIn.DisplayName);
            SessionCookies.Write(http, grant, clock.UtcNow);
            return Results.Redirect(BffPaths.ReturnUrlOrRoot(transaction.ReturnUrl));
        });

        app.MapPost("/auth/logout", async (HttpContext http) =>
        {
            if (options.Auth != AuthMode.Oidc || sessions is null)
            {
                return Results.NotFound();
            }

            string? id = SessionCookies.SessionId(http);
            var read = id is null ? default : sessions.Read(id);
            string? token = http.Request.Headers["X-CSRF-Token"].Count == 1 ? http.Request.Headers["X-CSRF-Token"][0] : null;
            if (read.Record is not { } record || !CsrfTokens.Matches(record.CsrfToken, token))
            {
                return Results.Json(
                    new ErrorEnvelope(new ErrorBody("CsrfRequired", "The CSRF token of this session is missing or wrong.", http.TraceIdentifier, null)),
                    ApiJson.Options,
                    statusCode: StatusCodes.Status403Forbidden);
            }

            sessions.Remove(id!);
            SessionCookies.Clear(http);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Redirect(SignOutReturn);
        });
    }

    private static string AbsoluteCallback(HttpContext http, string path) =>
        $"{http.Request.Scheme}://{http.Request.Host}{path}";

    private static void ClearTransaction(HttpContext http)
    {
        http.Response.Cookies.Append(LoginTransactions.CookieName, string.Empty, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/auth",
            IsEssential = true,
            MaxAge = TimeSpan.Zero,
        });
    }
}





