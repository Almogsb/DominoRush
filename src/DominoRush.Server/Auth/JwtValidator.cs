using System.Buffers.Text;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Server.Auth;

/// <summary>Why a bearer token was refused. Logged by the server; the client only learns missing, invalid or expired.</summary>
public enum JwtFailure
{
    None,

    /// <summary>Longer than <see cref="JwtValidator.MaxTokenLength"/>.</summary>
    TooLarge,

    /// <summary>Not a compact JWS of three canonical base64url parts, or invalid JSON, duplicate members or wrong header types.</summary>
    Malformed,

    /// <summary>A header that could inject a key or a key location, or that asks for critical extensions, encryption or a detached payload.</summary>
    HeaderNotAllowed,

    /// <summary>A <c>typ</c> other than JWT or at+jwt.</summary>
    UnsupportedType,

    /// <summary><c>none</c>, or any algorithm outside the configured allowlist.</summary>
    AlgorithmNotAllowed,

    /// <summary>RS256 or ES256 without a <c>kid</c>, or with one the key file does not contain.</summary>
    KeyNotFound,

    /// <summary>The key named by <c>kid</c> belongs to another algorithm (an RSA key for ES256, an EC key for RS256).</summary>
    KeyMismatch,

    SignatureInvalid,
    MissingExpiry,
    Expired,
    NotYetValid,
    IssuedInFuture,
    IssuerMismatch,
    AudienceMismatch,
    SubjectInvalid,

    /// <summary>A registered claim with the wrong JSON type (a string <c>exp</c>, a number <c>aud</c>).</summary>
    ClaimInvalid,
}

public sealed record JwtValidationResult(JwtFailure Failure, string? Subject)
{
    public bool IsValid => Failure == JwtFailure.None;
}

public static class JwtAlgorithms
{
    public const string RS256 = "RS256";
    public const string ES256 = "ES256";
    public const string HS256 = "HS256";

    public static readonly IReadOnlyList<string> Supported = [RS256, ES256, HS256];
}

/// <summary>One public verification key of the configured key file, usable for exactly one algorithm.</summary>
public sealed class JwtVerificationKey
{
    private readonly AsymmetricAlgorithm _key;
    private readonly Lock _gate = new();

    internal JwtVerificationKey(string keyId, string algorithm, AsymmetricAlgorithm key, string description)
    {
        KeyId = keyId;
        Algorithm = algorithm;
        _key = key;
        Description = description;
    }

    public string KeyId { get; }

    /// <summary><see cref="JwtAlgorithms.RS256"/> for RSA keys, <see cref="JwtAlgorithms.ES256"/> for P-256 keys.</summary>
    public string Algorithm { get; }

    /// <summary>Safe for logs: algorithm, key size or curve and kid, never key material.</summary>
    public string Description { get; }

    internal bool Verify(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        // Key objects are not documented as thread-safe: one verification at a time per key.
        lock (_gate)
        {
            return _key switch
            {
                RSA rsa => signature.Length == rsa.KeySize / 8
                    && rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
                ECDsa ec => signature.Length == 64
                    && ec.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation),
                _ => false,
            };
        }
    }
}

/// <summary>
/// A JSON Web Key Set file of public signing keys, in the format identity providers publish. RSA keys of 2048 to 8192 bits
/// (RS256) and EC P-256 keys (ES256) with a <c>kid</c> are used; keys for other uses, algorithms or curves are skipped and
/// reported. A file with private or symmetric key material, a weak or invalid signing key or a repeated <c>kid</c> is
/// refused, so a mistake is found at start-up instead of at sign-in. Keys are read from the local file only, never fetched.
/// </summary>
public sealed class JsonWebKeySet
{
    public const int MaxFileBytes = 64 * 1024;
    public const int MaxKeys = 32;
    public const int MinRsaBits = 2048;
    public const int MaxRsaBits = 8192;

    private static readonly string[] PrivateMembers = ["d", "p", "q", "dp", "dq", "qi", "oth", "k"];

    // NIST P-256 (FIPS 186-4 D.1.2.3): the field prime and the curve constant b, for the on-curve check.
    private static readonly BigInteger P256Prime = BigInteger.Parse("0FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF", NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    private static readonly BigInteger P256B = BigInteger.Parse("05AC635D8AA3A93E7B3EBBD55769886BC651D06B0CC53B0F63BCE3C3E27D2604B", NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private JsonWebKeySet(IReadOnlyList<JwtVerificationKey> keys, IReadOnlyList<string> skipped)
    {
        Keys = keys;
        Skipped = skipped;
    }

    public IReadOnlyList<JwtVerificationKey> Keys { get; }

    /// <summary>Keys that were ignored and why (encryption keys, other algorithms or curves), for the start-up log.</summary>
    public IReadOnlyList<string> Skipped { get; }

    public static JsonWebKeySet Load(string path)
    {
        string full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            throw new ServerConfigurationException($"The JWT key file '{full}' does not exist.");
        }

        if (new FileInfo(full).Length > MaxFileBytes)
        {
            throw new ServerConfigurationException($"The JWT key file '{full}' is larger than {MaxFileBytes / 1024} KiB.");
        }

        return Parse(File.ReadAllBytes(full), Path.GetFileName(full));
    }

    public static JsonWebKeySet Parse(ReadOnlySpan<byte> json, string source)
    {
        if (!JwtJson.TryParseObject(json.ToArray(), out var root)
            || !root.TryGetValue("keys", out var keys)
            || keys.ValueKind != JsonValueKind.Array)
        {
            throw Refuse(source, "must be a JSON object with a \"keys\" array and no duplicate members");
        }

        int count = keys.GetArrayLength();
        if (count is < 1 or > MaxKeys)
        {
            throw Refuse(source, $"must contain 1 to {MaxKeys} keys");
        }

        var usable = new List<JwtVerificationKey>();
        var skipped = new List<string>();
        int index = 0;
        foreach (var element in keys.EnumerateArray())
        {
            string where = string.Create(CultureInfo.InvariantCulture, $"{source} keys[{index++}]");
            var key = ParseKey(element, where, out string? skipReason);
            if (key is null)
            {
                skipped.Add($"{where}: {skipReason}");
                continue;
            }

            if (usable.Any(k => string.Equals(k.KeyId, key.KeyId, StringComparison.Ordinal)))
            {
                throw Refuse(source, $"names the kid '{key.KeyId}' twice");
            }

            usable.Add(key);
        }

        if (usable.Count == 0)
        {
            throw Refuse(source, "has no usable RS256 or ES256 signature key (" + string.Join("; ", skipped) + ")");
        }

        return new JsonWebKeySet(usable, skipped);
    }

    private static JwtVerificationKey? ParseKey(JsonElement element, string where, out string? skipReason)
    {
        skipReason = null;
        if (element.ValueKind != JsonValueKind.Object || !JwtJson.TryGetUniqueMembers(element, out var members))
        {
            throw Refuse(where, "must be a JSON object without duplicate members");
        }

        if (PrivateMembers.FirstOrDefault(members.ContainsKey) is { } secret)
        {
            throw Refuse(where, $"contains private or symmetric key material ('{secret}'); the key file must hold public keys only");
        }

        string kty = RequiredString(members, "kty", where);
        if (kty == "oct")
        {
            throw Refuse(where, "is a symmetric key; an HS256 secret comes from an environment variable, never from a key file");
        }

        string? algorithm = kty switch
        {
            "RSA" => JwtAlgorithms.RS256,
            "EC" => JwtAlgorithms.ES256,
            _ => null,
        };
        if (algorithm is null)
        {
            skipReason = $"key type '{Shorten(kty)}' is not supported (RSA and EC P-256 only)";
            return null;
        }

        if (members.TryGetValue("use", out var use) && !(use.ValueKind == JsonValueKind.String && use.GetString() == "sig"))
        {
            skipReason = "not a signature key (use)";
            return null;
        }

        if (members.TryGetValue("key_ops", out var ops)
            && !(ops.ValueKind == JsonValueKind.Array && ops.EnumerateArray().Any(o => o.ValueKind == JsonValueKind.String && o.GetString() == "verify")))
        {
            skipReason = "key_ops does not allow verify";
            return null;
        }

        if (members.TryGetValue("alg", out var alg) && !(alg.ValueKind == JsonValueKind.String && alg.GetString() == algorithm))
        {
            skipReason = $"algorithm '{Shorten(alg.ToString())}' is not {algorithm}";
            return null;
        }

        if (algorithm == JwtAlgorithms.ES256 && RequiredString(members, "crv", where) != "P-256")
        {
            skipReason = "curve is not P-256";
            return null;
        }

        if (!members.TryGetValue("kid", out var kidElement))
        {
            skipReason = "no kid, so no token can name it";
            return null;
        }

        string kid = kidElement.ValueKind == JsonValueKind.String ? kidElement.GetString() ?? string.Empty : string.Empty;
        if (kid.Length is < 1 or > 128 || !kid.All(c => c is >= '!' and <= '~'))
        {
            throw Refuse(where, "has a kid that is not 1-128 visible ASCII characters");
        }

        return algorithm == JwtAlgorithms.RS256 ? RsaKey(members, kid, where) : EcKey(members, kid, where);
    }

    private static JwtVerificationKey RsaKey(Dictionary<string, JsonElement> members, string kid, string where)
    {
        byte[] modulus = RequiredBytes(members, "n", where).SkipWhile(b => b == 0).ToArray();
        byte[] exponent = RequiredBytes(members, "e", where).SkipWhile(b => b == 0).ToArray();
        int bits = modulus.Length == 0 ? 0 : (modulus.Length * 8) - (BitOperations.LeadingZeroCount((uint)modulus[0]) - 24);
        if (bits is < MinRsaBits or > MaxRsaBits)
        {
            throw Refuse(where, string.Create(CultureInfo.InvariantCulture, $"is a {bits}-bit RSA key; {MinRsaBits} to {MaxRsaBits} bits are required"));
        }

        if (exponent.Length is 0 or > 4 || (exponent[^1] & 1) == 0 || (exponent.Length == 1 && exponent[0] < 3))
        {
            throw Refuse(where, "has an invalid RSA exponent");
        }

        var rsa = RSA.Create();
        try
        {
            rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = exponent });
        }
        catch (CryptographicException)
        {
            rsa.Dispose();
            throw Refuse(where, "is not a valid RSA public key");
        }

        return new JwtVerificationKey(kid, JwtAlgorithms.RS256, rsa, string.Create(CultureInfo.InvariantCulture, $"RS256 RSA {bits}-bit kid {kid}"));
    }

    private static JwtVerificationKey EcKey(Dictionary<string, JsonElement> members, string kid, string where)
    {
        byte[] x = RequiredBytes(members, "x", where);
        byte[] y = RequiredBytes(members, "y", where);
        if (x.Length != 32 || y.Length != 32 || !OnP256(x, y))
        {
            throw Refuse(where, "is not a valid P-256 public key (32-byte coordinates of a point on the curve)");
        }

        try
        {
            var parameters = new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = x, Y = y } };
            parameters.Validate();
            return new JwtVerificationKey(kid, JwtAlgorithms.ES256, ECDsa.Create(parameters), $"ES256 EC P-256 kid {kid}");
        }
        catch (CryptographicException)
        {
            throw Refuse(where, "is not a valid P-256 public key");
        }
    }

    /// <summary>y^2 = x^3 - 3x + b (mod p), with both coordinates below p, checked here rather than left to the platform.</summary>
    private static bool OnP256(byte[] x, byte[] y)
    {
        var bx = new BigInteger(x, isUnsigned: true, isBigEndian: true);
        var by = new BigInteger(y, isUnsigned: true, isBigEndian: true);
        if (bx >= P256Prime || by >= P256Prime)
        {
            return false;
        }

        var left = BigInteger.ModPow(by, 2, P256Prime);
        var right = (BigInteger.ModPow(bx, 3, P256Prime) - (3 * bx) + P256B) % P256Prime;
        if (right.Sign < 0)
        {
            right += P256Prime;
        }

        return left == right;
    }

    private static string RequiredString(Dictionary<string, JsonElement> members, string name, string where) =>
        members.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : throw Refuse(where, $"needs the string member \"{name}\"");

    private static byte[] RequiredBytes(Dictionary<string, JsonElement> members, string name, string where) =>
        Base64UrlStrict.TryDecode(RequiredString(members, name, where), out byte[] bytes)
            ? bytes
            : throw Refuse(where, $"has a member \"{name}\" that is not canonical base64url");

    private static string Shorten(string text) => text.Length > 20 ? text[..20] : text;

    private static ServerConfigurationException Refuse(string where, string problem) =>
        new($"The JWT key file {where} {problem}.");
}

/// <summary>
/// Strict, provider-neutral validation of bearer access tokens with the approved runtime only (System.Security.Cryptography
/// and System.Text.Json; no package). It accepts the standard JWT access tokens of an organisational OpenID Connect identity
/// provider as well as those of a managed authentication service: keys come from a local key file or an environment
/// variable and are never fetched. Rules (ADR-0013): JWS compact serialisation only; algorithms from an allowlist of RS256,
/// ES256 and HS256, never <c>none</c>; the key is chosen by <c>kid</c> and must belong to the token's algorithm, and only the
/// configured secret is ever an HMAC key; <c>jku</c>, <c>x5u</c>, <c>jwk</c>, <c>x5c</c>, <c>crit</c> and encryption headers
/// are refused; canonical base64url; at most <see cref="MaxTokenLength"/> characters; the signature is verified before any
/// claim is read; required <c>exp</c> and optional <c>nbf</c>/<c>iat</c> with at most <see cref="ClockSkew"/> of leeway;
/// exact <c>iss</c>; <c>aud</c> containing the configured audience; required <c>sub</c> of 1-255 visible ASCII characters.
/// </summary>
public sealed class JwtValidator
{
    public const int MaxTokenLength = 8 * 1024;
    public const int MinHs256SecretBytes = 32;
    public const int MaxIssuerLength = 512;
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(60);

    // Key or key-location injection, critical extensions, unencoded payloads, compression and JWE members: never honoured.
    private static readonly HashSet<string> ForbiddenHeaders = new(StringComparer.Ordinal)
    {
        "jku", "x5u", "jwk", "x5c", "crit", "b64", "zip", "enc", "cty", "epk", "apu", "apv", "iv", "tag", "p2s", "p2c",
    };

    private static readonly string[] AllowedTypes = ["JWT", "at+jwt", "application/at+jwt"];

    private readonly string _issuer;
    private readonly string _audience;
    private readonly IReadOnlyList<JwtVerificationKey> _keys;
    private readonly byte[]? _secret;
    private readonly HashSet<string> _algorithms;
    private readonly IClock _clock;

    /// <param name="algorithms">The allowlist; empty means every algorithm for which key material is configured.</param>
    public JwtValidator(string issuer, string audience, IReadOnlyList<JwtVerificationKey> keys, byte[]? hs256Secret, IReadOnlyList<string> algorithms, IClock clock)
    {
        CheckSetting(issuer, "issuer");
        CheckSetting(audience, "audience");
        if (hs256Secret is not null && hs256Secret.Length < MinHs256SecretBytes)
        {
            throw new ServerConfigurationException($"The HS256 secret must be at least {MinHs256SecretBytes} bytes.");
        }

        var available = new List<string>();
        if (keys.Any(k => k.Algorithm == JwtAlgorithms.RS256))
        {
            available.Add(JwtAlgorithms.RS256);
        }

        if (keys.Any(k => k.Algorithm == JwtAlgorithms.ES256))
        {
            available.Add(JwtAlgorithms.ES256);
        }

        if (hs256Secret is not null)
        {
            available.Add(JwtAlgorithms.HS256);
        }

        foreach (string algorithm in algorithms)
        {
            if (!JwtAlgorithms.Supported.Contains(algorithm))
            {
                throw new ServerConfigurationException($"The JWT algorithm '{algorithm}' is not supported; use RS256, ES256 or HS256.");
            }

            if (!available.Contains(algorithm))
            {
                throw new ServerConfigurationException(algorithm == JwtAlgorithms.HS256
                    ? "HS256 is allowed but no HS256 secret is configured (--jwt-hs256-secret-env)."
                    : $"{algorithm} is allowed but the key file has no {algorithm} key (--jwt-keys).");
            }
        }

        _algorithms = new HashSet<string>(algorithms.Count > 0 ? algorithms : available, StringComparer.Ordinal);
        if (_algorithms.Count == 0)
        {
            throw new ServerConfigurationException("--auth jwt needs key material: --jwt-keys (RS256, ES256) or --jwt-hs256-secret-env (HS256).");
        }

        _issuer = issuer;
        _audience = audience;
        _keys = keys.Where(k => _algorithms.Contains(k.Algorithm)).ToList();
        _secret = _algorithms.Contains(JwtAlgorithms.HS256) ? hs256Secret!.ToArray() : null;
        _clock = clock;
        Provider = ProviderFor(issuer);
    }

    /// <summary>The identity provider id of this issuer: the same subject from another issuer is another identity.</summary>
    public string Provider { get; }

    public IReadOnlyCollection<string> Algorithms => _algorithms;

    public IReadOnlyList<JwtVerificationKey> Keys => _keys;

    /// <summary><c>jwt-</c> and 16 hex digits of the SHA-256 of the issuer, so that an issuer never appears in a path.</summary>
    public static string ProviderFor(string issuer) =>
        "jwt-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(issuer)))[..16];

    public JwtValidationResult Validate(string token)
    {
        if (token.Length > MaxTokenLength)
        {
            return Fail(JwtFailure.TooLarge);
        }

        if (!token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
        {
            return Fail(JwtFailure.Malformed);
        }

        int first = token.IndexOf('.');
        int second = first < 0 ? -1 : token.IndexOf('.', first + 1);
        if (first <= 0 || second < 0 || token.IndexOf('.', second + 1) >= 0)
        {
            // Not three parts: a JWE (five parts), an unsigned fragment or garbage.
            return Fail(JwtFailure.Malformed);
        }

        if (!Base64UrlStrict.TryDecode(token.AsSpan(0, first), out byte[] headerBytes)
            || !JwtJson.TryParseObject(headerBytes, out var header))
        {
            return Fail(JwtFailure.Malformed);
        }

        if (header.Keys.Any(ForbiddenHeaders.Contains))
        {
            return Fail(JwtFailure.HeaderNotAllowed);
        }

        if (!TryGetString(header, "alg", out string? algorithm, required: true)
            || !TryGetString(header, "kid", out string? keyId, required: false)
            || !TryGetString(header, "typ", out string? type, required: false))
        {
            return Fail(JwtFailure.Malformed);
        }

        if (type is not null && !AllowedTypes.Contains(type, StringComparer.OrdinalIgnoreCase))
        {
            return Fail(JwtFailure.UnsupportedType);
        }

        if (!_algorithms.Contains(algorithm!))
        {
            return Fail(JwtFailure.AlgorithmNotAllowed);
        }

        if (!Base64UrlStrict.TryDecode(token.AsSpan(second + 1), out byte[] signature))
        {
            return Fail(JwtFailure.Malformed);
        }

        var signatureCheck = VerifySignature(algorithm!, keyId, Encoding.ASCII.GetBytes(token[..second]), signature);
        if (signatureCheck != JwtFailure.None)
        {
            return Fail(signatureCheck);
        }

        if (!Base64UrlStrict.TryDecode(token.AsSpan(first + 1, second - first - 1), out byte[] payloadBytes)
            || !JwtJson.TryParseObject(payloadBytes, out var claims))
        {
            return Fail(JwtFailure.Malformed);
        }

        return CheckClaims(claims);
    }

    private JwtFailure VerifySignature(string algorithm, string? keyId, byte[] signingInput, byte[] signature)
    {
        if (algorithm == JwtAlgorithms.HS256)
        {
            // Only the configured secret is ever an HMAC key: a public key can never be misused as one.
            Span<byte> expected = stackalloc byte[HMACSHA256.HashSizeInBytes];
            HMACSHA256.HashData(_secret!, signingInput, expected);
            return signature.Length == expected.Length && CryptographicOperations.FixedTimeEquals(expected, signature)
                ? JwtFailure.None
                : JwtFailure.SignatureInvalid;
        }

        if (keyId is null)
        {
            return JwtFailure.KeyNotFound;
        }

        var key = _keys.FirstOrDefault(k => string.Equals(k.KeyId, keyId, StringComparison.Ordinal));
        if (key is null)
        {
            return JwtFailure.KeyNotFound;
        }

        if (key.Algorithm != algorithm)
        {
            return JwtFailure.KeyMismatch;
        }

        return key.Verify(signingInput, signature) ? JwtFailure.None : JwtFailure.SignatureInvalid;
    }

    private JwtValidationResult CheckClaims(Dictionary<string, JsonElement> claims)
    {
        if (!claims.TryGetValue("exp", out var expElement))
        {
            return Fail(JwtFailure.MissingExpiry);
        }

        double? nbf = null;
        double? iat = null;
        if (!TryNumericDate(expElement, out double exp)
            || !TryOptionalNumericDate(claims, "nbf", out nbf)
            || !TryOptionalNumericDate(claims, "iat", out iat))
        {
            return Fail(JwtFailure.ClaimInvalid);
        }

        double now = _clock.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        double skew = ClockSkew.TotalSeconds;
        if (now >= exp + skew)
        {
            return Fail(JwtFailure.Expired);
        }

        if (nbf is { } notBefore && now + skew < notBefore)
        {
            return Fail(JwtFailure.NotYetValid);
        }

        if (iat is { } issuedAt && issuedAt > now + skew)
        {
            return Fail(JwtFailure.IssuedInFuture);
        }

        if (!claims.TryGetValue("iss", out var iss) || iss.ValueKind != JsonValueKind.String || !string.Equals(iss.GetString(), _issuer, StringComparison.Ordinal))
        {
            return Fail(JwtFailure.IssuerMismatch);
        }

        var audience = CheckAudience(claims);
        if (audience != JwtFailure.None)
        {
            return Fail(audience);
        }

        if (!claims.TryGetValue("sub", out var sub) || sub.ValueKind != JsonValueKind.String || !PlayerIdentity.IsValidSubject(sub.GetString()))
        {
            return Fail(JwtFailure.SubjectInvalid);
        }

        return new JwtValidationResult(JwtFailure.None, sub.GetString());
    }

    private JwtFailure CheckAudience(Dictionary<string, JsonElement> claims)
    {
        if (!claims.TryGetValue("aud", out var aud))
        {
            return JwtFailure.AudienceMismatch;
        }

        switch (aud.ValueKind)
        {
            case JsonValueKind.String:
                return string.Equals(aud.GetString(), _audience, StringComparison.Ordinal) ? JwtFailure.None : JwtFailure.AudienceMismatch;
            case JsonValueKind.Array:
                if (aud.GetArrayLength() is 0 or > 32 || aud.EnumerateArray().Any(a => a.ValueKind != JsonValueKind.String))
                {
                    return JwtFailure.ClaimInvalid;
                }

                return aud.EnumerateArray().Any(a => string.Equals(a.GetString(), _audience, StringComparison.Ordinal))
                    ? JwtFailure.None
                    : JwtFailure.AudienceMismatch;
            default:
                return JwtFailure.ClaimInvalid;
        }
    }

    private static bool TryOptionalNumericDate(Dictionary<string, JsonElement> claims, string name, out double? value)
    {
        value = null;
        if (!claims.TryGetValue(name, out var element))
        {
            return true;
        }

        if (!TryNumericDate(element, out double seconds))
        {
            return false;
        }

        value = seconds;
        return true;
    }

    /// <summary>A NumericDate: a JSON number of seconds since 1970, finite and within the range of dates.</summary>
    private static bool TryNumericDate(JsonElement element, out double seconds)
    {
        seconds = 0;
        return element.ValueKind == JsonValueKind.Number
            && element.TryGetDouble(out seconds)
            && double.IsFinite(seconds)
            && seconds is >= 0 and <= 253_402_300_799;
    }

    private static bool TryGetString(Dictionary<string, JsonElement> members, string name, out string? value, bool required)
    {
        value = null;
        if (!members.TryGetValue(name, out var element))
        {
            return !required;
        }

        if (element.ValueKind != JsonValueKind.String || element.GetString() is not { Length: > 0 and <= 256 } text)
        {
            return false;
        }

        value = text;
        return true;
    }

    private static void CheckSetting(string value, string what)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxIssuerLength || value.Any(char.IsControl) || value.Trim().Length != value.Length)
        {
            throw new ServerConfigurationException($"The JWT {what} must be 1-{MaxIssuerLength} characters without control characters or surrounding spaces.");
        }
    }

    private static JwtValidationResult Fail(JwtFailure failure) => new(failure, null);
}

/// <summary>Base64url as RFC 7515 uses it: the URL-safe alphabet, no padding, no whitespace, canonical last character.</summary>
public static class Base64UrlStrict
{
    public static bool TryDecode(ReadOnlySpan<char> text, out byte[] bytes)
    {
        bytes = [];
        if (text.IsEmpty || text.Length % 4 == 1)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            {
                return false;
            }
        }

        try
        {
            bytes = Base64Url.DecodeFromChars(text);
        }
        catch (FormatException)
        {
            return false;
        }

        // Unused low bits of the last character must be zero: one byte sequence has exactly one encoding.
        return Base64Url.EncodeToString(bytes).AsSpan().SequenceEqual(text);
    }

    public static string Encode(ReadOnlySpan<byte> bytes) => Base64Url.EncodeToString(bytes);
}

internal static class JwtJson
{
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 16 };

    /// <summary>A JSON object whose member names are unique; the members are cloned so that the document can be released.</summary>
    public static bool TryParseObject(byte[] utf8, out Dictionary<string, JsonElement> members)
    {
        members = [];
        try
        {
            using var document = JsonDocument.Parse(utf8, Options);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !TryGetUniqueMembers(document.RootElement, out var found))
            {
                return false;
            }

            members = found.ToDictionary(p => p.Key, p => p.Value.Clone(), StringComparer.Ordinal);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>System.Text.Json keeps duplicate members; a token or a key with two values for one name is refused.</summary>
    public static bool TryGetUniqueMembers(JsonElement element, out Dictionary<string, JsonElement> members)
    {
        members = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!members.TryAdd(property.Name, property.Value))
            {
                return false;
            }
        }

        return true;
    }
}
