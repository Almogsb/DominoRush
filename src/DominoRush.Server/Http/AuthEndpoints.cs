namespace DominoRush.Server.Http;

/// <summary>
/// The public authentication configuration endpoints. They expose client settings only, never a secret:
/// the browser sign-in page and the BFF both read the same document. L1 owns this file.
/// </summary>
public static class AuthEndpoints
{
    public static void Map(WebApplication app, ServerOptions options)
    {
        // Public OIDC client configuration; 404 when no client id is configured.
        app.MapGet("/auth/oidc.json", () =>
        {
            if (options.Auth != AuthMode.Jwt || options.Jwt is not { } jwt || jwt.ClientId is not { Length: > 0 } clientId)
            {
                return Results.NotFound();
            }

            return Results.Json(new
            {
                issuer = jwt.Issuer,
                audience = jwt.Audience,
                clientId = clientId,
                scopes = jwt.Scopes,
                redirectUri = jwt.RedirectUri,
                authorizationEndpoint = jwt.AuthorizationEndpoint,
                tokenEndpoint = jwt.TokenEndpoint,
            });
        });
    }
}
