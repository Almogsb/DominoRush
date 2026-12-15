using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Infrastructure;
using DominoRush.Server;
using DominoRush.Server.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace DominoRush.SpecRunner;

/// <summary>Phase 6 identity (ADR-0013): the built-in token validator, the shared authentication modes and the player directory.</summary>
internal static class IdentitySpecs
{
    private const string Bootstrap = "/api/v1/bootstrap";

    [Spec("AUTH-01", "JWT validator accepts RS256, ES256 and HS256 tokens of the configured keys; the issuer maps to a stable provider id")]
    public static void TokensOfConfiguredKeys()
    {
        using var issuer = new TestIssuer();
        var clock = new FakeClock(TestWorld.Epoch);
        var validator = issuer.Validator(clock);
        Check.Equal("ES256, HS256, RS256", string.Join(", ", validator.Algorithms.Order(StringComparer.Ordinal)), "every algorithm with key material is allowed by default");
        foreach (string algorithm in new[] { JwtAlgorithms.RS256, JwtAlgorithms.ES256, JwtAlgorithms.HS256 })
        {
            var result = validator.Validate(issuer.Sign(algorithm, TestIssuer.Claims(clock.UtcNow, "user-" + algorithm)));
            Check.True(result.IsValid, $"{algorithm} token: {result.Failure}");
            Check.Equal("user-" + algorithm, result.Subject, algorithm + " subject");
        }

        var claims = TestIssuer.Claims(clock.UtcNow);
        claims["aud"] = new JsonArray("another-api", TestIssuer.Audience);
        Check.True(validator.Validate(issuer.Sign(JwtAlgorithms.RS256, claims, h => h["typ"] = "at+jwt")).IsValid, "an access token (typ at+jwt) with an audience list");
        Check.True(validator.Validate(issuer.Sign(JwtAlgorithms.ES256, TestIssuer.Claims(clock.UtcNow), h => h.Remove("typ"))).IsValid, "a token without typ");

        Check.Equal(JwtValidator.ProviderFor(TestIssuer.Issuer), validator.Provider, "the provider id is derived from the issuer");
        Check.True(validator.Provider.Length == 20 && validator.Provider.StartsWith("jwt-", StringComparison.Ordinal) && PlayerIdentity.IsValidProvider(validator.Provider), "provider id format: " + validator.Provider);
        Check.False(validator.Provider.Contains("spec", StringComparison.Ordinal), "the issuer itself never appears in the provider id, which names a folder");
        Check.NotEqual(validator.Provider, JwtValidator.ProviderFor("another-issuer"), "another issuer is another provider");

        var rsaOnly = issuer.Validator(clock, [JwtAlgorithms.RS256]);
        Check.Equal(JwtFailure.AlgorithmNotAllowed, rsaOnly.Validate(issuer.Sign(JwtAlgorithms.ES256, TestIssuer.Claims(clock.UtcNow))).Failure, "an allowlist narrows the algorithms");
        Check.Equal(JwtFailure.AlgorithmNotAllowed, rsaOnly.Validate(issuer.Sign(JwtAlgorithms.HS256, TestIssuer.Claims(clock.UtcNow))).Failure, "HS256 outside the allowlist");
    }

    [Spec("AUTH-02", "JWT validator refuses alg none, unlisted algorithms, HMAC with a public key, key-injection headers, unknown or mismatched kid, malformed, duplicate-member and oversized tokens")]
    public static void RefusedTokens()
    {
        using var issuer = new TestIssuer();
        using var stranger = new TestIssuer();
        var clock = new FakeClock(TestWorld.Epoch);
        var validator = issuer.Validator(clock);
        var withoutSecret = issuer.Validator(clock, withSecret: false);
        var claims = TestIssuer.Claims(clock.UtcNow);
        string payload = claims.ToJsonString();
        string valid = issuer.Sign(JwtAlgorithms.RS256, claims);
        Check.True(validator.Validate(valid).IsValid, "the baseline token is valid");
        string[] parts = valid.Split('.');
        string RsaSigned(string header, string body) => TestIssuer.Compact(header, body, input => issuer.SignBytes(JwtAlgorithms.RS256, input));
        string HmacWith(byte[] key) => TestIssuer.Compact("{\"alg\":\"HS256\",\"typ\":\"JWT\",\"kid\":\"rsa-1\"}", payload, input => HMACSHA256.HashData(key, input));
        var tampered = TestIssuer.Claims(clock.UtcNow, "admin");
        var padded = TestIssuer.Claims(clock.UtcNow);
        padded["pad"] = new string('a', JwtValidator.MaxTokenLength);

        var cases = new (string What, string Token, JwtFailure Expected, JwtValidator Validator)[]
        {
            ("alg none", TestIssuer.Compact("{\"alg\":\"none\",\"typ\":\"JWT\"}", payload, _ => []), JwtFailure.AlgorithmNotAllowed, validator),
            ("alg NONE", TestIssuer.Compact("{\"alg\":\"NONE\"}", payload, _ => []), JwtFailure.AlgorithmNotAllowed, validator),
            ("alg in lower case", RsaSigned("{\"alg\":\"rs256\",\"kid\":\"rsa-1\"}", payload), JwtFailure.AlgorithmNotAllowed, validator),
            ("an unsupported algorithm", issuer.Sign("HS512", claims), JwtFailure.AlgorithmNotAllowed, validator),
            ("HMAC keyed with the RSA public key (DER)", HmacWith(issuer.Rsa.ExportSubjectPublicKeyInfo()), JwtFailure.SignatureInvalid, validator),
            ("HMAC keyed with the RSA public key (PEM)", HmacWith(Encoding.UTF8.GetBytes(issuer.Rsa.ExportSubjectPublicKeyInfoPem())), JwtFailure.SignatureInvalid, validator),
            ("HMAC keyed with the key file", HmacWith(Encoding.UTF8.GetBytes(issuer.Jwks().ToJsonString())), JwtFailure.SignatureInvalid, validator),
            ("HS256 without a configured secret", HmacWith(issuer.Rsa.ExportSubjectPublicKeyInfo()), JwtFailure.AlgorithmNotAllowed, withoutSecret),
            ("jku header", issuer.Sign(JwtAlgorithms.RS256, claims, h => h["jku"] = "attacker-keys"), JwtFailure.HeaderNotAllowed, validator),
            ("x5u header", issuer.Sign(JwtAlgorithms.RS256, claims, h => h["x5u"] = "attacker-certificate"), JwtFailure.HeaderNotAllowed, validator),
            ("embedded jwk", issuer.Sign(JwtAlgorithms.RS256, claims, h => h["jwk"] = stranger.Jwks()["keys"]![0]!.DeepClone()), JwtFailure.HeaderNotAllowed, validator),
            ("x5c chain", issuer.Sign(JwtAlgorithms.RS256, claims, h => h["x5c"] = new JsonArray("MIIB")), JwtFailure.HeaderNotAllowed, validator),
            ("crit", issuer.Sign(JwtAlgorithms.RS256, claims, h => h["crit"] = new JsonArray("exp")), JwtFailure.HeaderNotAllowed, validator),
            ("typ JWE", issuer.Sign(JwtAlgorithms.RS256, claims, h => h["typ"] = "JWE"), JwtFailure.UnsupportedType, validator),
            ("RS256 without kid", issuer.Sign(JwtAlgorithms.RS256, claims, h => h.Remove("kid")), JwtFailure.KeyNotFound, validator),
            ("unknown kid", issuer.Sign(JwtAlgorithms.RS256, claims, h => h["kid"] = "rsa-2"), JwtFailure.KeyNotFound, validator),
            ("kid of the EC key on RS256", issuer.Sign(JwtAlgorithms.RS256, claims, h => h["kid"] = "ec-1"), JwtFailure.KeyMismatch, validator),
            ("kid that is not a string", RsaSigned("{\"alg\":\"RS256\",\"kid\":1}", payload), JwtFailure.Malformed, validator),
            ("RS256 of another key with the same kid", stranger.Sign(JwtAlgorithms.RS256, claims), JwtFailure.SignatureInvalid, validator),
            ("ES256 of another key with the same kid", stranger.Sign(JwtAlgorithms.ES256, claims), JwtFailure.SignatureInvalid, validator),
            ("HS256 with another secret", stranger.Sign(JwtAlgorithms.HS256, claims), JwtFailure.SignatureInvalid, validator),
            ("claims changed after signing", parts[0] + "." + TestIssuer.B64(tampered.ToJsonString()) + "." + parts[2], JwtFailure.SignatureInvalid, validator),
            ("signature removed", parts[0] + "." + parts[1] + ".", JwtFailure.Malformed, validator),
            ("two parts", parts[0] + "." + parts[1], JwtFailure.Malformed, validator),
            ("five parts (JWE)", valid + ".AAAA.AAAA", JwtFailure.Malformed, validator),
            ("base64 padding", parts[0] + "=." + parts[1] + "." + parts[2], JwtFailure.Malformed, validator),
            ("standard base64 alphabet", valid.Replace('-', '+').Replace('_', '/') + "+", JwtFailure.Malformed, validator),
            ("surrounding space", " " + valid, JwtFailure.Malformed, validator),
            ("empty", string.Empty, JwtFailure.Malformed, validator),
            ("header that is not an object", RsaSigned("[\"RS256\"]", payload), JwtFailure.Malformed, validator),
            ("duplicate header member", RsaSigned("{\"alg\":\"RS256\",\"kid\":\"rsa-1\",\"alg\":\"none\"}", payload), JwtFailure.Malformed, validator),
            ("duplicate claim", RsaSigned("{\"alg\":\"RS256\",\"kid\":\"rsa-1\"}", payload.Replace("\"sub\":\"user-1\"", "\"sub\":\"user-1\",\"sub\":\"admin\"", StringComparison.Ordinal)), JwtFailure.Malformed, validator),
            ("oversized", issuer.Sign(JwtAlgorithms.RS256, padded), JwtFailure.TooLarge, validator),
        };

        foreach (var c in cases)
        {
            var result = c.Validator.Validate(c.Token);
            Check.Equal(c.Expected, result.Failure, c.What);
            Check.True(result.Subject is null, c.What + ": a refused token names no subject");
        }
    }

    [Spec("AUTH-03", "JWT claims: exp required; exp, nbf and iat with 60 s skew; exact iss; aud string or array; sub 1-255 visible ASCII")]
    public static void TokenClaims()
    {
        using var issuer = new TestIssuer();
        var clock = new FakeClock(TestWorld.Epoch);
        var validator = issuer.Validator(clock);
        long now = clock.UtcNow.ToUnixTimeSeconds();
        JwtFailure Outcome(Action<JsonObject> edit)
        {
            var claims = TestIssuer.Claims(clock.UtcNow);
            edit(claims);
            return validator.Validate(issuer.Sign(JwtAlgorithms.HS256, claims)).Failure;
        }

        var cases = new (string What, Action<JsonObject> Edit, JwtFailure Expected)[]
        {
            ("no exp", c => c.Remove("exp"), JwtFailure.MissingExpiry),
            ("expired 61 s ago", c => c["exp"] = now - 61, JwtFailure.Expired),
            ("expired exactly the skew ago", c => c["exp"] = now - 60, JwtFailure.Expired),
            ("expired 59 s ago (within the skew)", c => c["exp"] = now - 59, JwtFailure.None),
            ("exp as a string", c => c["exp"] = (now + 600).ToString(System.Globalization.CultureInfo.InvariantCulture), JwtFailure.ClaimInvalid),
            ("negative exp", c => c["exp"] = -1, JwtFailure.ClaimInvalid),
            ("exp beyond the year 9999", c => c["exp"] = 1e300, JwtFailure.ClaimInvalid),
            ("nbf 61 s ahead", c => c["nbf"] = now + 61, JwtFailure.NotYetValid),
            ("nbf 59 s ahead (within the skew)", c => c["nbf"] = now + 59, JwtFailure.None),
            ("iat 61 s ahead", c => c["iat"] = now + 61, JwtFailure.IssuedInFuture),
            ("iat as a string", c => c["iat"] = "now", JwtFailure.ClaimInvalid),
            ("another issuer", c => c["iss"] = "another-issuer", JwtFailure.IssuerMismatch),
            ("issuer in another case", c => c["iss"] = TestIssuer.Issuer.ToUpperInvariant(), JwtFailure.IssuerMismatch),
            ("no issuer", c => c.Remove("iss"), JwtFailure.IssuerMismatch),
            ("another audience", c => c["aud"] = "another-api", JwtFailure.AudienceMismatch),
            ("no audience", c => c.Remove("aud"), JwtFailure.AudienceMismatch),
            ("audience list without ours", c => c["aud"] = new JsonArray("a", "b"), JwtFailure.AudienceMismatch),
            ("audience list with ours", c => c["aud"] = new JsonArray("a", TestIssuer.Audience), JwtFailure.None),
            ("empty audience list", c => c["aud"] = new JsonArray(), JwtFailure.ClaimInvalid),
            ("numeric audience", c => c["aud"] = 5, JwtFailure.ClaimInvalid),
            ("no subject", c => c.Remove("sub"), JwtFailure.SubjectInvalid),
            ("empty subject", c => c["sub"] = string.Empty, JwtFailure.SubjectInvalid),
            ("subject with a space", c => c["sub"] = "two words", JwtFailure.SubjectInvalid),
            ("subject outside ASCII", c => c["sub"] = "user\u00e9", JwtFailure.SubjectInvalid),
            ("subject with a line break", c => c["sub"] = "user\nadmin", JwtFailure.SubjectInvalid),
            ("numeric subject", c => c["sub"] = 42, JwtFailure.SubjectInvalid),
            ("256-character subject", c => c["sub"] = new string('s', 256), JwtFailure.SubjectInvalid),
            ("255-character subject", c => c["sub"] = new string('s', 255), JwtFailure.None),
        };

        foreach (var c in cases)
        {
            Check.Equal(c.Expected, Outcome(c.Edit), c.What);
        }

        string token = issuer.Sign(JwtAlgorithms.RS256, TestIssuer.Claims(clock.UtcNow));
        clock.Advance(TimeSpan.FromSeconds(659));
        Check.True(validator.Validate(token).IsValid, "valid until the skew after exp");
        clock.Advance(TimeSpan.FromSeconds(1));
        Check.Equal(JwtFailure.Expired, validator.Validate(token).Failure, "expired once the skew has passed");
    }

    [Spec("AUTH-04", "JWKS key file: public keys only, RSA 2048-8192 bits, P-256 points on the curve; unusable keys skipped with a note; bad files refuse the start")]
    public static void KeyFiles()
    {
        using var issuer = new TestIssuer();
        string modulus = issuer.Jwks()["keys"]![0]!["n"]!.GetValue<string>();
        JsonObject Edited(Action<JsonArray> edit)
        {
            var jwks = issuer.Jwks();
            edit(jwks["keys"]!.AsArray());
            return jwks;
        }

        JsonWebKeySet Parse(string json) => JsonWebKeySet.Parse(Encoding.UTF8.GetBytes(json), "spec-jwks.json");

        var set = Parse(issuer.Jwks().ToJsonString());
        Check.Equal("RS256 RSA 2048-bit kid rsa-1|ES256 EC P-256 kid ec-1", string.Join("|", set.Keys.Select(k => k.Description)), "key descriptions (never key material)");
        Check.Empty(set.Skipped, "nothing skipped");

        var mixed = Parse(Edited(keys =>
        {
            keys.Add(new JsonObject { ["kty"] = "RSA", ["kid"] = "enc-1", ["use"] = "enc", ["n"] = modulus, ["e"] = "AQAB" });
            keys.Add(new JsonObject { ["kty"] = "OKP", ["kid"] = "ed-1", ["crv"] = "Ed25519", ["x"] = "AAAA" });
            keys.Add(new JsonObject { ["kty"] = "RSA", ["kid"] = "ps-1", ["alg"] = "PS256", ["n"] = modulus, ["e"] = "AQAB" });
            keys.Add(new JsonObject { ["kty"] = "EC", ["kid"] = "p384", ["crv"] = "P-384", ["x"] = "AAAA", ["y"] = "AAAA" });
            keys.Add(new JsonObject { ["kty"] = "RSA", ["n"] = modulus, ["e"] = "AQAB" });
        }).ToJsonString());
        Check.Equal(2, mixed.Keys.Count, "the usable keys are kept");
        foreach (string reason in new[] { "not a signature key", "'OKP' is not supported", "is not RS256", "curve is not P-256", "no kid" })
        {
            Check.True(mixed.Skipped.Any(s => s.Contains(reason, StringComparison.Ordinal)), $"skipped with '{reason}': {string.Join("; ", mixed.Skipped)}");
        }

        using var weak = RSA.Create(1024);
        var weakKey = weak.ExportParameters(false);
        var ec = issuer.Ec.ExportParameters(false);
        byte[] offCurve = ec.Q.Y!.ToArray();
        offCurve[^1] ^= 1;
        var refused = new (string What, string Json, string Message)[]
        {
            ("a private RSA member", Edited(k => k[0]!["d"] = "AAAA").ToJsonString(), "private or symmetric key material ('d')"),
            ("a symmetric key", Edited(k => k.Add(new JsonObject { ["kty"] = "oct", ["kid"] = "h-1" })).ToJsonString(), "is a symmetric key"),
            ("a symmetric secret", Edited(k => k.Add(new JsonObject { ["kty"] = "oct", ["kid"] = "h-1", ["k"] = "AAAA" })).ToJsonString(), "private or symmetric key material ('k')"),
            ("a 1024-bit RSA key", Edited(k => k[0] = new JsonObject { ["kty"] = "RSA", ["kid"] = "weak", ["n"] = TestIssuer.B64(weakKey.Modulus!), ["e"] = TestIssuer.B64(weakKey.Exponent!) }).ToJsonString(), "1024-bit RSA key"),
            ("an even RSA exponent", Edited(k => k[0]!["e"] = "AQAC").ToJsonString(), "invalid RSA exponent"),
            ("an EC point off the curve", Edited(k => k[1]!["y"] = TestIssuer.B64(offCurve)).ToJsonString(), "not a valid P-256 public key"),
            ("a repeated kid", Edited(k => k.Add(k[0]!.DeepClone())).ToJsonString(), "names the kid 'rsa-1' twice"),
            ("non-canonical base64url", Edited(k => k[0]!["n"] = modulus + "=").ToJsonString(), "not canonical base64url"),
            ("only unusable keys", "{\"keys\":[{\"kty\":\"RSA\",\"kid\":\"enc-1\",\"use\":\"enc\",\"n\":\"" + modulus + "\",\"e\":\"AQAB\"}]}", "has no usable RS256 or ES256 signature key"),
            ("no keys", "{\"keys\":[]}", "must contain 1 to 32 keys"),
            ("not JSON", "keys", "must be a JSON object with a \"keys\" array"),
            ("a duplicate member", "{\"keys\":[{\"kty\":\"RSA\",\"kty\":\"EC\"}]}", "without duplicate members"),
        };
        foreach (var c in refused)
        {
            var error = Check.Throws<ServerConfigurationException>(() => Parse(c.Json), c.What);
            Check.True(error.Message.Contains(c.Message, StringComparison.Ordinal), $"{c.What}: {error.Message}");
        }

        using var world = TestWorld.Create(start: false);
        string keysDirectory = Path.Combine(world.Root, "keys");
        Directory.CreateDirectory(keysDirectory);
        string large = Path.Combine(keysDirectory, "large.json");
        File.WriteAllText(large, "{\"keys\":[]}" + new string(' ', JsonWebKeySet.MaxFileBytes));
        Check.True(Check.Throws<ServerConfigurationException>(() => JsonWebKeySet.Load(large), "a large key file").Message.Contains("larger than 64 KiB", StringComparison.Ordinal), "the size limit");
        Check.True(Check.Throws<ServerConfigurationException>(() => JsonWebKeySet.Load(Path.Combine(keysDirectory, "missing.json")), "a missing key file").Message.Contains("does not exist", StringComparison.Ordinal), "a missing file");

        var keys = set.Keys;
        var clock = new FakeClock(TestWorld.Epoch);
        var settings = new (string What, Func<JwtValidator> Create, string Message)[]
        {
            ("a 31-byte secret", () => new JwtValidator(TestIssuer.Issuer, TestIssuer.Audience, [], new byte[31], [], clock), "at least 32 bytes"),
            ("ES256 without an EC key", () => new JwtValidator(TestIssuer.Issuer, TestIssuer.Audience, keys.Where(k => k.Algorithm == JwtAlgorithms.RS256).ToList(), null, [JwtAlgorithms.ES256], clock), "has no ES256 key"),
            ("HS256 without a secret", () => new JwtValidator(TestIssuer.Issuer, TestIssuer.Audience, keys, null, [JwtAlgorithms.HS256], clock), "no HS256 secret is configured"),
            ("PS256", () => new JwtValidator(TestIssuer.Issuer, TestIssuer.Audience, keys, null, ["PS256"], clock), "is not supported"),
            ("no key material", () => new JwtValidator(TestIssuer.Issuer, TestIssuer.Audience, [], null, [], clock), "needs key material"),
            ("an issuer with spaces", () => new JwtValidator(" spec-issuer", TestIssuer.Audience, keys, null, [], clock), "without control characters or surrounding spaces"),
        };
        foreach (var c in settings)
        {
            var error = Check.Throws<ServerConfigurationException>(() => c.Create(), c.What);
            Check.True(error.Message.Contains(c.Message, StringComparison.Ordinal), $"{c.What}: {error.Message}");
        }

        // A bad key file or a missing secret refuses the start before anything is written.
        string privateFile = Path.Combine(keysDirectory, "private.json");
        File.WriteAllText(privateFile, Edited(k => k[0]!["d"] = "AAAA").ToJsonString());
        string goodFile = issuer.WriteJwks(keysDirectory);
        Environment.SetEnvironmentVariable(TestIssuer.SecretVariable, "too-short");
        try
        {
            var starts = new (string What, JwtSettings Jwt, string Message)[]
            {
                ("a key file with a private key", new JwtSettings(TestIssuer.Issuer, TestIssuer.Audience) { KeysFile = privateFile }, "public keys only"),
                ("an unset secret variable", new JwtSettings(TestIssuer.Issuer, TestIssuer.Audience) { KeysFile = goodFile, Hs256SecretVariable = "DOMINORUSH_SPEC_UNSET_SECRET" }, "is not set"),
                ("a short secret", new JwtSettings(TestIssuer.Issuer, TestIssuer.Audience) { KeysFile = goodFile, Hs256SecretVariable = TestIssuer.SecretVariable }, "has 9 bytes"),
            };
            foreach (var c in starts)
            {
                var error = Check.Throws<ServerConfigurationException>(() => ServerApp.Build(SharedServer.Options(world, AuthMode.Jwt, jwt: c.Jwt)), c.What);
                Check.True(error.Message.Contains(c.Message, StringComparison.Ordinal), $"{c.What}: {error.Message}");
                Check.False(Directory.Exists(world.DataDirectory), c.What + ": nothing is written, not even the data directory");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(TestIssuer.SecretVariable, null);
        }
    }

    [Spec("AUTH-05", "dev-users over HTTP: each name is its own player (case-insensitive); missing or invalid header 401 with a challenge; loopback only; session in bootstrap")]
    public static async Task DevUsersOverHttp()
    {
        using var world = TestWorld.Create(start: false);
        await using (var server = await SharedServer.StartAsync(SharedServer.Options(world, AuthMode.DevUsers)))
        {
            ExpectUnauthenticated(await server.SendAsync(HttpMethod.Get, Bootstrap), "dev-users", "missing", "DevUser realm=\"domino-rush\"", "no X-Dev-User");
            foreach (string bad in new[] { "two words", "a/b", new string('x', 33), "alice;bob" })
            {
                ExpectUnauthenticated(await server.SendAsync(HttpMethod.Get, Bootstrap, devUser: bad), "dev-users", "invalid", "DevUser realm=\"domino-rush\"", $"X-Dev-User '{bad}'");
            }

            var alice = (await server.SendAsync(HttpMethod.Get, Bootstrap, devUser: "Alice")).Ok("alice's first bootstrap");
            Check.Equal("dev-users", alice["session"]!["authMode"]!.GetValue<string>(), "session mode");
            Check.Equal("alice", alice["session"]!["displayName"]!.GetValue<string>(), "names are stored and shown in lower case");
            Check.Equal(Sequence(alice), Sequence((await server.SendAsync(HttpMethod.Get, Bootstrap, devUser: "ALICE")).Ok("ALICE")), "ALICE is alice");
            var bob = (await server.SendAsync(HttpMethod.Get, Bootstrap, devUser: "bob")).Ok("bob");
            Check.NotEqual(Sequence(alice), Sequence(bob), "bob is another player");

            var placed = await server.SendAsync(HttpMethod.Post, "/api/v1/place", devUser: "alice", json: $"{{\"expectedRevision\":{Revision(alice)}}}", key: "auth05-place-0001");
            Check.Equal(200, placed.Status, "alice places: " + placed.Body);
            Check.Equal(Revision(alice) + 1, Revision((await server.SendAsync(HttpMethod.Get, Bootstrap, devUser: "alice")).Ok("alice after PLACE")), "alice's revision");
            Check.Equal(Revision(bob), Revision((await server.SendAsync(HttpMethod.Get, Bootstrap, devUser: "bob")).Ok("bob after alice's PLACE")), "bob is untouched");

            var early = await server.SendAsync(HttpMethod.Post, "/api/v1/place", devUser: "carol", json: "{\"expectedRevision\":1}", key: "auth05-place-0002");
            Check.Equal(404, early.Status, "a mutation before the first bootstrap: " + early.Body);
            Check.Equal(2, Directory.GetFiles(Path.Combine(world.DataDirectory, FilePlayerDirectory.DirectoryName, RequestAuthenticator.DevProvider)).Length, "only alice and bob are bound");

            Check.Equal(200, (await server.SendAsync(HttpMethod.Get, "/api/v1/health")).Status, "health needs no identity");
            Check.Equal(200, (await server.SendAsync(HttpMethod.Get, "/")).Status, "the game page needs no identity");
        }

        // The header proves nothing, so it counts only from this machine.
        var authenticator = new RequestAuthenticator(AuthMode.DevUsers, null, null, new FakeClock(TestWorld.Epoch), NullLogger.Instance);
        foreach (var (address, expected) in new[] { ("10.0.0.7", AuthReasons.Invalid), ("192.168.1.20", AuthReasons.Invalid), ("fd00::5", AuthReasons.Invalid), ("127.0.0.1", AuthReasons.Ok), ("::1", AuthReasons.Ok), ("::ffff:127.0.0.1", AuthReasons.Ok) })
        {
            var http = new DefaultHttpContext();
            http.Request.Path = Bootstrap;
            http.Request.Headers[RequestAuthenticator.DevUserHeader] = "alice";
            http.Connection.RemoteIpAddress = IPAddress.Parse(address);
            Check.Equal(expected, authenticator.Authenticate(http).Reason, "X-Dev-User from " + address);
        }

        // The dev sandbox acts on the requesting dev user's player.
        using var devWorld = TestWorld.Create(start: false);
        await using (var dev = await SharedServer.StartAsync(SharedServer.Options(devWorld, AuthMode.DevUsers, devMode: true)))
        {
            Check.Equal(401, (await dev.SendAsync(HttpMethod.Get, "/api/v1/dev/state")).Status, "dev state without a dev user");
            var dana = (await dev.SendAsync(HttpMethod.Get, Bootstrap, devUser: "dana")).Ok("dana in the sandbox");
            var refill = await dev.SendAsync(HttpMethod.Post, "/api/v1/dev/player/place-many", devUser: "dana", json: $"{{\"expectedRevision\":{Revision(dana)},\"count\":3}}");
            Check.Equal(200, refill.Status, "dana's dev shortcut: " + refill.Body);
            Check.Equal(3, (await dev.SendAsync(HttpMethod.Get, Bootstrap, devUser: "dana")).Ok("dana")["activeSequence"]!["stones"]!.AsArray().Count, "the shortcut placed dana's stones");
            Check.Equal(0, (await dev.SendAsync(HttpMethod.Get, Bootstrap, devUser: "eve")).Ok("eve")["activeSequence"]!["stones"]!.AsArray().Count, "eve is untouched");
        }

        // The local mode is unchanged: no session in bootstrap.
        using var localWorld = TestWorld.Create(start: false);
        await using var local = await TestServer.StartAsync(localWorld);
        Check.True((await local.BootstrapAsync())["session"] is null, "the local bootstrap has no session");
        Check.False(Directory.Exists(Path.Combine(localWorld.DataDirectory, FilePlayerDirectory.DirectoryName)), "the local mode creates no identities folder");
    }

    [Spec("AUTH-06", "jwt over HTTP: missing, expired or invalid token 401 with a Bearer challenge; a valid token creates the player once and reuses it; a token in the URL is ignored")]
    public static async Task BearerTokensOverHttp()
    {
        using var issuer = new TestIssuer();
        using var stranger = new TestIssuer();
        using var world = TestWorld.Create(start: false);
        string keys = issuer.WriteJwks(Path.Combine(world.Root, "keys"));
        var now = world.Clock.UtcNow;
        string token = issuer.Sign(JwtAlgorithms.RS256, TestIssuer.Claims(now, "user-42"));
        Environment.SetEnvironmentVariable(TestIssuer.SecretVariable, issuer.Secret);
        try
        {
            await using var server = await SharedServer.StartAsync(SharedServer.Options(world, AuthMode.Jwt, jwt: issuer.Settings(keys, withSecret: true)));
            const string challenge = "Bearer realm=\"domino-rush\"";
            const string invalid = challenge + ", error=\"invalid_token\"";
            var missing = await server.SendAsync(HttpMethod.Get, Bootstrap);
            ExpectUnauthenticated(missing, "jwt", "missing", challenge, "no token");
            Check.Equal(challenge, missing.Header("WWW-Authenticate"), "a request without a token gets the plain challenge (RFC 6750)");
            var expired = await server.SendAsync(HttpMethod.Get, Bootstrap, bearer: issuer.Sign(JwtAlgorithms.RS256, TestIssuer.Claims(now.AddHours(-2), "user-42")));
            ExpectUnauthenticated(expired, "jwt", "expired", invalid, "an expired token");
            Check.True(expired.Header("WWW-Authenticate")!.Contains("error_description=\"The access token expired\"", StringComparison.Ordinal), "the expiry is described");
            ExpectUnauthenticated(await server.SendAsync(HttpMethod.Get, Bootstrap, bearer: stranger.Sign(JwtAlgorithms.RS256, TestIssuer.Claims(now, "user-42"))), "jwt", "invalid", invalid, "a token of another key");
            ExpectUnauthenticated(await server.SendAsync(HttpMethod.Get, Bootstrap, edit: r => r.Headers.TryAddWithoutValidation("Authorization", "Basic YWxpY2U6c2VjcmV0")), "jwt", "invalid", invalid, "Basic credentials");
            ExpectUnauthenticated(await server.SendAsync(HttpMethod.Get, Bootstrap + "?access_token=" + token), "jwt", "missing", challenge, "a token in the query string");
            Check.Equal(401, (await server.SendAsync(HttpMethod.Get, Bootstrap, devUser: "alice")).Status, "X-Dev-User means nothing in the jwt mode");

            var first = (await server.SendAsync(HttpMethod.Get, Bootstrap, bearer: token)).Ok("the first bootstrap of user-42");
            Check.Equal("jwt", first["session"]!["authMode"]!.GetValue<string>(), "session mode");
            string display = first["session"]!["displayName"]!.GetValue<string>();
            Check.True(display.StartsWith("Player ", StringComparison.Ordinal) && !display.Contains("42", StringComparison.Ordinal), "the display name never shows a token claim: " + display);
            foreach (string algorithm in new[] { JwtAlgorithms.ES256, JwtAlgorithms.HS256 })
            {
                var again = (await server.SendAsync(HttpMethod.Get, Bootstrap, bearer: issuer.Sign(algorithm, TestIssuer.Claims(now, "user-42")))).Ok(algorithm + " token of user-42");
                Check.Equal(Sequence(first), Sequence(again), $"the same subject is the same player, whichever key ({algorithm}) signed the token");
            }

            var other = (await server.SendAsync(HttpMethod.Get, Bootstrap, bearer: issuer.Sign(JwtAlgorithms.RS256, TestIssuer.Claims(now, "user-43")))).Ok("user-43");
            Check.NotEqual(Sequence(first), Sequence(other), "another subject is another player");
            var placed = await server.SendAsync(HttpMethod.Post, "/api/v1/place", bearer: token, json: $"{{\"expectedRevision\":{Revision(first)}}}", key: "auth06-place-0001");
            Check.Equal(200, placed.Status, "user-42 places: " + placed.Body);
            Check.Equal(2, Directory.GetFiles(Path.Combine(world.DataDirectory, FilePlayerDirectory.DirectoryName, JwtValidator.ProviderFor(TestIssuer.Issuer)), "*.json").Length, "two identities are bound under the issuer's provider id");
        }
        finally
        {
            Environment.SetEnvironmentVariable(TestIssuer.SecretVariable, null);
        }

        StoredData.ExpectAbsent(world.DataDirectory, ["user-42", "user-43", TestIssuer.Issuer, token.Split('.')[2], issuer.Secret], "AUTH-06");
    }

    [Spec("AUTH-07", "Player directory: concurrent first binds converge on one player across instances; files hold only the subject hash; a damaged binding fails closed; a binding without a document is completed")]
    public static async Task PlayerDirectoryBindings()
    {
        using var world = TestWorld.Create();
        var none = CancellationToken.None;
        Check.False(Directory.Exists(Path.Combine(world.DataDirectory, FilePlayerDirectory.DirectoryName)), "the local mode creates no identities folder");

        var erin = new PlayerIdentity("dev", "erin");
        var first = new FilePlayerDirectory(world.DataDirectory, world.Clock);
        var second = new FilePlayerDirectory(world.DataDirectory, world.Clock);
        Check.True(await first.FindPlayerAsync(erin, none) is null, "an unbound identity has no player");
        string[] winners = await Task.WhenAll(Enumerable.Range(0, 24).Select(i => Task.Run(() => (i % 2 == 0 ? first : second).BindPlayerAsync(erin, $"player_race{i:D2}", none))));
        Check.Equal(1, winners.Distinct().Count(), "concurrent first binds through two directories end on one player: " + string.Join(", ", winners.Distinct()));
        string path = first.PathFor(erin);
        Check.Equal(erin.SubjectHash + ".json", Path.GetFileName(path), "the binding is named by the subject hash");
        Check.Equal(1, Directory.GetFiles(Path.GetDirectoryName(path)!).Length, "one binding file and no temporary leftovers");
        Check.False(File.ReadAllText(path).Contains("erin", StringComparison.Ordinal), "the binding never holds the subject");
        Check.Equal(winners[0], await new FilePlayerDirectory(world.DataDirectory, world.Clock).FindPlayerAsync(erin, none), "a restarted directory finds the binding");
        Check.Equal(winners[0], await second.BindPlayerAsync(erin, "player_late", none), "a binding is never replaced");
        Check.NotEqual(erin.SubjectHash, new PlayerIdentity("jwt-0123456789abcdef", "erin").SubjectHash, "the same subject at another provider is another identity");
        Check.Throws<ArgumentException>(() => new PlayerIdentity("dev", "two words"), "an invalid subject");
        Check.Throws<ArgumentException>(() => new PlayerIdentity("../dev", "erin"), "an invalid provider");

        var frank = new PlayerIdentity("dev", "frank");
        string[] players = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => world.Host.EnsurePlayer.ExecuteAsync(frank, none))));
        Check.Equal(1, players.Distinct().Count(), "concurrent first requests create one player");
        Check.True(await world.Host.Repository.LoadAsync(players[0], none) is not null, "and its document");

        var gina = new PlayerIdentity("dev", "gina");
        string bound = await world.Host.PlayerDirectory.BindPlayerAsync(gina, "player_gina01", none);
        Check.True(await world.Host.Repository.LoadAsync(bound, none) is null, "a crash after the bind leaves only the binding");
        Check.Equal(bound, await world.Host.EnsurePlayer.ExecuteAsync(gina, none), "the next request uses the bound player");
        Check.True(await world.Host.Repository.LoadAsync(bound, none) is not null, "and creates its document");

        var hank = new PlayerIdentity("dev", "hank");
        File.WriteAllText(first.PathFor(hank), "{ not json");
        await Check.ThrowsAsync<InvalidDataException>(() => new FilePlayerDirectory(world.DataDirectory, world.Clock).FindPlayerAsync(hank, none), "an unreadable binding");
        await Check.ThrowsAsync<InvalidDataException>(() => new EnsurePlayer(world.Host.Context, new FilePlayerDirectory(world.DataDirectory, world.Clock)).ExecuteAsync(hank, none), "a player for an unreadable binding");
        var ivan = new PlayerIdentity("dev", "ivan");
        File.Copy(path, first.PathFor(ivan));
        await Check.ThrowsAsync<InvalidDataException>(() => new FilePlayerDirectory(world.DataDirectory, world.Clock).FindPlayerAsync(ivan, none), "erin's binding under ivan's name");
        Check.Equal(5, Directory.GetFiles(Path.GetDirectoryName(path)!).Length, "failing closed binds nobody new (erin, frank, gina, the damaged hank, the misplaced ivan)");
        Check.Equal("{ not json", File.ReadAllText(first.PathFor(hank)), "a damaged binding is never overwritten");
    }

    [Spec("SEC-06", "Player isolation: one player cannot read another's runs or change its state; idempotency keys are per player; no subject or token is written to disk")]
    public static async Task PlayerIsolation()
    {
        using var world = TestWorld.Create(start: false);
        await using (var server = await SharedServer.StartAsync(SharedServer.Options(world, AuthMode.DevUsers)))
        {
            var alice = (await server.SendAsync(HttpMethod.Get, Bootstrap, devUser: "alice")).Ok("alice");
            var bob = (await server.SendAsync(HttpMethod.Get, Bootstrap, devUser: "bob")).Ok("bob");
            long revision = Revision(alice);
            for (int i = 0; i < 3; i++)
            {
                var placed = await server.SendAsync(HttpMethod.Post, "/api/v1/place", devUser: "alice", json: $"{{\"expectedRevision\":{revision}}}", key: $"sec06-a-place-{i}");
                revision = placed.Ok("alice's PLACE " + i)["revision"]!.GetValue<long>();
            }

            var topple = (await server.SendAsync(HttpMethod.Post, "/api/v1/topple", devUser: "alice", json: $"{{\"expectedRevision\":{revision},\"sequenceId\":\"{Sequence(alice)}\",\"animationMode\":\"Skip\"}}", key: "sec06-a-topple")).Ok("alice's TOPPLE");
            string run = topple["runId"]!.GetValue<string>();
            revision = topple["revision"]!.GetValue<long>();
            Check.Equal(200, (await server.SendAsync(HttpMethod.Get, "/api/v1/topples/" + run, devUser: "alice")).Status, "alice replays her run");
            var stolen = await server.SendAsync(HttpMethod.Get, "/api/v1/topples/" + run, devUser: "bob");
            Check.Equal(404, stolen.Status, "bob cannot read alice's run: " + stolen.Body);
            Check.False(stolen.Body.Contains("ledger", StringComparison.OrdinalIgnoreCase), "nothing of the run is disclosed");

            var bobPlaced = (await server.SendAsync(HttpMethod.Post, "/api/v1/place", devUser: "bob", json: $"{{\"expectedRevision\":{Revision(bob)}}}", key: "sec06-a-place-0")).Ok("bob reuses alice's idempotency key");
            Check.Equal(Revision(bob) + 1, bobPlaced["revision"]!.GetValue<long>(), "the key is a new intent for bob, not alice's stored answer");
            Check.Equal(revision, Revision((await server.SendAsync(HttpMethod.Get, Bootstrap, devUser: "alice")).Ok("alice at the end")), "bob's requests never changed alice");
            var stale = await server.SendAsync(HttpMethod.Post, "/api/v1/place", devUser: "bob", json: $"{{\"expectedRevision\":{revision}}}", key: "sec06-b-place-1");
            Check.Equal(409, stale.Status, "bob's revision check uses bob's own state, not alice's revision: " + stale.Body);
        }

        StoredData.ExpectAbsent(world.DataDirectory, ["alice", "bob"], "SEC-06");
    }

    internal static void ExpectUnauthenticated(Reply reply, string mode, string reason, string challengePrefix, string what)
    {
        Check.Equal(401, reply.Status, what + ": " + reply.Body);
        string challenge = reply.Header("WWW-Authenticate") ?? string.Empty;
        Check.True(challenge.StartsWith(challengePrefix, StringComparison.Ordinal), $"{what}: challenge '{challenge}'");
        Check.Equal("Unauthenticated", reply.ErrorCode, what + ": error code");
        var details = reply.Json["error"]!["details"]!;
        Check.Equal(mode, details["authMode"]!.GetValue<string>(), what + ": mode");
        Check.Equal(reason, details["reason"]!.GetValue<string>(), what + ": reason");
        Check.Equal("nosniff", reply.Header("X-Content-Type-Options"), what + ": security headers");
    }

    internal static string Sequence(JsonObject boot) => boot["activeSequence"]!["sequenceId"]!.GetValue<string>();

    internal static long Revision(JsonObject boot) => boot["revision"]!.GetValue<long>();
}

