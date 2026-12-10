using DominoRush.Server;

namespace DominoRush.SpecRunner;

/// <summary>The browser sign-in gets only public OIDC client configuration, never a secret.</summary>
internal static class OidcSpecs
{
    [Spec("AUTH-08", "OIDC configuration is public only when a client id is set: issuer, audience, client id, scopes, redirect and endpoints; no secret; 404 otherwise")]
    public static async Task ConfigurationEndpoint()
    {
        using var issuer = new TestIssuer();
        using var world = TestWorld.Create(start: false);
        string keys = issuer.WriteJwks(Path.Combine(world.Root, "keys"));
        var settings = issuer.Settings(keys, withSecret: false) with
        {
            ClientId = "client-1",
            Scopes = ["openid", "profile", "email"],
            RedirectUri = "/auth/callback.html",
            AuthorizationEndpoint = "https://id.example/authorize",
            TokenEndpoint = "https://id.example/token",
        };

        await using (var server = await SharedServer.StartAsync(SharedServer.Options(world, AuthMode.Jwt, jwt: settings)))
        {
            var body = (await server.SendAsync(HttpMethod.Get, "/auth/oidc.json")).Ok("OIDC configuration");
            Check.Equal("client-1", body["clientId"]!.GetValue<string>(), "client id");
            Check.Equal(TestIssuer.Issuer, body["issuer"]!.GetValue<string>(), "issuer");
            Check.Equal("openid profile email", body["scopes"]!.AsArray().Select(s => s!.GetValue<string>()).Aggregate((a, b) => a + " " + b), "scopes");
            Check.Equal("/auth/callback.html", body["redirectUri"]!.GetValue<string>(), "redirect");
            Check.Equal("https://id.example/token", body["tokenEndpoint"]!.GetValue<string>(), "token endpoint");
            Check.False(body.AsObject().Any(p => p.Key.Contains("secret", StringComparison.OrdinalIgnoreCase)), "no secret in the public body");
        }

        using var withoutClient = TestWorld.Create(start: false);
        string keys2 = issuer.WriteJwks(Path.Combine(withoutClient.Root, "keys"));
        await using var plain = await SharedServer.StartAsync(SharedServer.Options(withoutClient, AuthMode.Jwt, jwt: issuer.Settings(keys2, withSecret: false)));
        Check.Equal(404, (await plain.SendAsync(HttpMethod.Get, "/auth/oidc.json")).Status, "no client id means no browser sign-in endpoint");
    }
}
