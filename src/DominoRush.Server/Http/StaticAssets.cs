using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Net.Http.Headers;

namespace DominoRush.Server.Http;

/// <summary>
/// Content versions for the static assets (D-07). Every css, js, visual and icon file gets a short
/// SHA-256 fingerprint; the game page is served with <c>?v=</c> appended to those URLs, and only the
/// matching URL may be cached as immutable. HTML, the manifest and the service worker stay no-cache,
/// so a release is visible on the next request without a stale shell.
/// </summary>
public sealed partial class StaticAssets
{
    public const string ImmutableCache = "public, max-age=31536000, immutable";
    public const string NoCache = "no-cache";

    private static readonly string[] VersionedDirectories = ["/css/", "/js/", "/visual/", "/icons/"];

    private readonly Dictionary<string, string> _versions;
    private readonly string _indexHtml;
    private readonly string _serviceWorker;
    private readonly string _faviconPath;

    private StaticAssets(Dictionary<string, string> versions, string indexHtml, string serviceWorker, string faviconPath)
    {
        _versions = versions;
        _indexHtml = indexHtml;
        _serviceWorker = serviceWorker;
        _faviconPath = faviconPath;
    }

    public string IndexHtml => _indexHtml;

    /// <summary>The service worker with a build-derived cache version and the exact versioned shell URLs.</summary>
    public string ServiceWorkerSource => _serviceWorker;

    public string FaviconPath => _faviconPath;

    public static StaticAssets Load(string webRoot)
    {
        var versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string directory in VersionedDirectories)
        {
            string physical = Path.Combine(webRoot, directory.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(physical))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(physical, "*", SearchOption.AllDirectories))
            {
                string relative = "/" + Path.GetRelativePath(webRoot, file).Replace(Path.DirectorySeparatorChar, '/');
                versions[relative] = Fingerprint(file);
            }
        }

        string indexPath = Path.Combine(webRoot, "index.html");
        string html = File.Exists(indexPath) ? VersionedHtml(File.ReadAllText(indexPath), versions) : string.Empty;

        // The worker cache is keyed by the build, not a hand-edited string: a release that changes any
        // asset or the worker template installs a fresh cache and deletes the old one (PX-11/G-38).
        string workerPath = Path.Combine(webRoot, "sw.js");
        string worker = File.Exists(workerPath) ? VersionedServiceWorker(File.ReadAllText(workerPath), versions) : string.Empty;
        return new StaticAssets(versions, html, worker, Path.Combine(webRoot, "icons", "favicon.ico"));
    }

    /// <summary>The fingerprint in the page, or null when the path is not a versioned asset.</summary>
    public string? VersionOf(string path) => _versions.GetValueOrDefault(path);

    public bool MatchesVersion(PathString path, string? version) =>
        version is { Length: > 0 } && _versions.TryGetValue(path.Value ?? string.Empty, out string? current)
        && string.Equals(current, version, StringComparison.Ordinal);

    /// <summary>Immutable only for the current fingerprint of a versioned asset; everything else revalidates.</summary>
    public string CacheControlFor(PathString path, string? version)
    {
        string value = path.Value ?? string.Empty;
        if (value.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
            || value is "/" or "/sw.js" or "/manifest.webmanifest" or "/offline.html")
        {
            return NoCache;
        }

        return MatchesVersion(path, version) ? ImmutableCache : NoCache;
    }

    public static bool IsVersionedPath(string path) =>
        VersionedDirectories.Any(directory => path.StartsWith(directory, StringComparison.Ordinal));

    private static string Fingerprint(string file)
    {
        byte[] hash = SHA256.HashData(File.ReadAllBytes(file));
        return Convert.ToHexStringLower(hash)[..10];
    }

    private static string VersionedHtml(string html, Dictionary<string, string> versions)
    {
        return AssetReference().Replace(html, match =>
        {
            string path = match.Groups["path"].Value;
            return versions.TryGetValue(path, out string? version)
                ? $"{match.Groups["attribute"].Value}{path}?v={version}{match.Groups["quote"].Value}"
                : match.Value;
        });
    }

    /// <summary>
    /// Replaces the worker's fixed cache version with a build hash and puts the current fingerprint on
    /// every css/js/visual shell URL, so the precache holds exactly the bytes the page requests.
    /// </summary>
    private static string VersionedServiceWorker(string source, Dictionary<string, string> versions)
    {
        var material = new StringBuilder();
        foreach (var pair in versions.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            material.Append(pair.Key).Append('=').Append(pair.Value).Append('\n');
        }

        material.Append(source);
        string build = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(material.ToString())))[..10];
        string versioned = source.Replace("const VERSION = 'v1';", $"const VERSION = '{build}';", StringComparison.Ordinal);
        return ShellEntry().Replace(versioned, match =>
        {
            string path = match.Groups["path"].Value;
            return versions.TryGetValue(path, out string? version) ? $"'{path}?v={version}'" : match.Value;
        });
    }

    /// <summary>A local href/src to a versioned directory, with the attribute name and the quote kept.</summary>
    [GeneratedRegex("(?<attribute>\\b(?:href|src)=\")(?<path>/(?:css|js|visual|icons)/[^\"?#]+)(?<quote>\")", RegexOptions.CultureInvariant)]
    private static partial Regex AssetReference();

    /// <summary>A quoted css/js/visual URL in the worker's SHELL list; icons stay unversioned for the OS.</summary>
    [GeneratedRegex("'(?<path>/(?:css|js|visual)/[^'?]+)'", RegexOptions.CultureInvariant)]
    private static partial Regex ShellEntry();

    /// <summary>Serves the rewritten page; HEAD gets the headers and no body.</summary>
    public static async Task ServeIndexAsync(HttpContext http)
    {
        var assets = http.RequestServices.GetRequiredService<StaticAssets>();
        byte[] bytes = Encoding.UTF8.GetBytes(assets.IndexHtml);
        http.Response.StatusCode = StatusCodes.Status200OK;
        http.Response.ContentType = "text/html; charset=utf-8";
        http.Response.Headers[HeaderNames.CacheControl] = NoCache;
        http.Response.ContentLength = bytes.Length;
        if (!HttpMethods.IsHead(http.Request.Method))
        {
            await http.Response.Body.WriteAsync(bytes, http.RequestAborted);
        }
    }

    /// <summary>Serves the build-versioned worker; HEAD gets the headers and no body.</summary>
    public static async Task ServeServiceWorkerAsync(HttpContext http)
    {
        var assets = http.RequestServices.GetRequiredService<StaticAssets>();
        if (assets.ServiceWorkerSource.Length == 0)
        {
            http.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(assets.ServiceWorkerSource);
        http.Response.StatusCode = StatusCodes.Status200OK;
        http.Response.ContentType = "text/javascript; charset=utf-8";
        http.Response.Headers[HeaderNames.CacheControl] = NoCache;
        http.Response.Headers["Service-Worker-Allowed"] = "/";
        http.Response.ContentLength = bytes.Length;
        if (!HttpMethods.IsHead(http.Request.Method))
        {
            await http.Response.Body.WriteAsync(bytes, http.RequestAborted);
        }
    }
}
