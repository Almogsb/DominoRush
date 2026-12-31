using System.Buffers.Binary;
using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DominoRush.SpecRunner;

/// <summary>
/// The web platform defects D-06..D-12: an installable PWA with an offline shell, content-hashed
/// immutable assets with compression, production branding and social meta, aligned theme tokens,
/// forced-colors support, a structured dev panel, and documentation that matches the suite.
/// </summary>
internal static class SitePlatformSpecs
{
    private const string SkyTop = "#23aaf5";

    [Spec("SEC-07", "Static caching is exact: HTML, manifest and the worker stay no-cache; only the current ?v= fingerprint is immutable; Brotli is negotiated")]
    public static async Task CachingAndCompression()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        var page = await SendAsync(server, HttpMethod.Get, "/");
        Check.Equal(200, page.Status, "index");
        Check.Equal("no-cache", page.Headers.GetValueOrDefault("Cache-Control"), "the page revalidates");
        string html = page.Body;
        var script = Regex.Match(html, "src=\"(?<url>/js/app\\.js\\?v=[0-9a-f]{10})\"");
        Check.True(script.Success, "the page fingerprints its scripts");
        string versioned = script.Groups["url"].Value;
        Check.True(html.Contains("fetchpriority=\"high\"", StringComparison.Ordinal), "critical resources are hinted high priority");

        var immutable = await SendAsync(server, HttpMethod.Get, versioned);
        Check.Equal(200, immutable.Status, "the versioned script");
        Check.Equal("public, max-age=31536000, immutable", immutable.Headers.GetValueOrDefault("Cache-Control"), "the exact fingerprint is immutable");

        foreach (string stale in new[] { "/js/app.js", "/js/app.js?v=0000000000", "/css/app.css" })
        {
            var answer = await SendAsync(server, HttpMethod.Get, stale);
            Check.Equal("no-cache", answer.Headers.GetValueOrDefault("Cache-Control"), $"{stale} must revalidate");
        }

        foreach (string dynamicFile in new[] { "/manifest.webmanifest", "/sw.js", "/offline.html", "/lab.html" })
        {
            var answer = await SendAsync(server, HttpMethod.Get, dynamicFile);
            Check.Equal(200, answer.Status, dynamicFile);
            Check.Equal("no-cache", answer.Headers.GetValueOrDefault("Cache-Control"), $"{dynamicFile} must revalidate");
        }

        var brotli = await SendAsync(server, HttpMethod.Get, versioned, acceptEncoding: "br");
        Check.Equal("br", brotli.Headers.GetValueOrDefault("Content-Encoding"), "Brotli is used when the client offers it");
        Check.Equal("Accept-Encoding", brotli.Headers.GetValueOrDefault("Vary"), "compressed responses vary on Accept-Encoding");

        var gzip = await SendAsync(server, HttpMethod.Get, "/css/app.css", acceptEncoding: "gzip");
        Check.Equal("gzip", gzip.Headers.GetValueOrDefault("Content-Encoding"), "gzip is the fallback");

        var icon = await SendAsync(server, HttpMethod.Get, "/icons/icon-192.png", acceptEncoding: "br");
        Check.False(icon.Headers.ContainsKey("Content-Encoding"), "a PNG is never recompressed");

        var head = await SendAsync(server, HttpMethod.Head, versioned);
        Check.Equal(200, head.Status, "HEAD of a versioned asset");
        Check.Equal("public, max-age=31536000, immutable", head.Headers.GetValueOrDefault("Cache-Control"), "HEAD carries the same cache policy");

        // The worker is generated: a build hash, not a fixed version, and the exact versioned shell URLs.
        var worker = await SendAsync(server, HttpMethod.Get, "/sw.js");
        Check.Equal(200, worker.Status, "the worker");
        Check.Equal("no-cache", worker.Headers.GetValueOrDefault("Cache-Control"), "the worker revalidates");
        Check.True(Regex.IsMatch(worker.Body, "const VERSION = '[0-9a-f]{10}';"), "the cache version is a build hash");
        Check.False(worker.Body.Contains("const VERSION = 'v1';", StringComparison.Ordinal), "the fixed version is replaced");
        Check.True(worker.Body.Contains("/js/app.js?v=", StringComparison.Ordinal), "the shell precaches the versioned URLs");
        Check.False(worker.Body.Contains("/js/auth/oidc.js", StringComparison.Ordinal), "auth code is never precached");
    }

    [Spec("SEC-08", "The shipped pages contain no inline code, so the self-only CSP needs no unsafe-inline or wildcard source")]
    public static async Task NoInlineCode()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        var page = await SendAsync(server, HttpMethod.Get, "/");
        string csp = page.Headers.GetValueOrDefault("Content-Security-Policy") ?? string.Empty;
        Check.True(csp.Contains("script-src 'self'", StringComparison.Ordinal), "script-src is self only");
        Check.False(csp.Contains("unsafe-", StringComparison.Ordinal), "no unsafe- source");
        Check.False(csp.Contains('*'), "no wildcard source");
        Check.True(csp.Contains("worker-src 'self'", StringComparison.Ordinal) && csp.Contains("manifest-src 'self'", StringComparison.Ordinal), "the service worker and manifest are explicit, not only implied by default-src");

        foreach (string file in new[] { "index.html", "lab.html", "offline.html" })
        {
            string html = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, file));
            Check.False(Regex.IsMatch(html, "<script(?![^>]*\\bsrc=)[^>]*>", RegexOptions.IgnoreCase), $"{file}: no inline script");
            Check.False(Regex.IsMatch(html, "<style\\b", RegexOptions.IgnoreCase), $"{file}: no inline style");
            Check.False(Regex.IsMatch(html, "\\son[a-z]+\\s*=", RegexOptions.IgnoreCase), $"{file}: no inline event handler");
            Check.False(Regex.IsMatch(html, "javascript:", RegexOptions.IgnoreCase), $"{file}: no javascript: URL");
        }
    }

    [Spec("PWA-01", "The manifest is installable: identity, scope, standalone portrait, token colours, 192/512/maskable icons, screenshots and a shortcut")]
    public static async Task Manifest()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        var answer = await SendAsync(server, HttpMethod.Get, "/manifest.webmanifest");
        Check.Equal(200, answer.Status, "manifest");
        Check.True((answer.Headers.GetValueOrDefault("Content-Type") ?? string.Empty).Contains("manifest+json", StringComparison.Ordinal), "the manifest media type");
        Check.Equal("no-cache", answer.Headers.GetValueOrDefault("Cache-Control"), "the manifest revalidates");

        var manifest = JsonNode.Parse(answer.Body)!.AsObject();
        Check.Equal("/", manifest["id"]!.GetValue<string>(), "id");
        Check.Equal("Domino Rush", manifest["name"]!.GetValue<string>(), "name");
        Check.True(manifest["short_name"]!.GetValue<string>().Length <= 12, "a short name for the launcher");
        Check.Equal("/", manifest["scope"]!.GetValue<string>(), "scope");
        Check.True(manifest["start_url"]!.GetValue<string>().StartsWith("/", StringComparison.Ordinal), "start_url is on this origin");
        Check.Equal("standalone", manifest["display"]!.GetValue<string>(), "display");
        Check.Equal("portrait", manifest["orientation"]!.GetValue<string>(), "orientation");
        Check.Equal(SkyTop, manifest["theme_color"]!.GetValue<string>().ToLowerInvariant(), "theme colour matches the sky token");
        Check.Equal(SkyTop, manifest["background_color"]!.GetValue<string>().ToLowerInvariant(), "splash colour matches the sky token");

        var icons = manifest["icons"]!.AsArray().Select(i => i!.AsObject()).ToList();
        foreach (var required in new[] { ("192x192", "any"), ("512x512", "any"), ("512x512", "maskable") })
        {
            Check.True(
                icons.Any(i => i["sizes"]!.GetValue<string>() == required.Item1 && i["purpose"]!.GetValue<string>() == required.Item2),
                $"an icon {required.Item1} {required.Item2}");
        }

        foreach (var icon in icons)
        {
            string src = icon["src"]!.GetValue<string>();
            Check.True(File.Exists(Path.Combine(RepoPaths.WebRoot, src.TrimStart('/').Replace('/', Path.DirectorySeparatorChar))), $"icon file {src}");
        }

        var screenshots = manifest["screenshots"]!.AsArray();
        Check.True(screenshots.Count >= 2, "screenshots for the richer install dialog");
        Check.True(screenshots.Any(s => s!["form_factor"]?.GetValue<string>() == "narrow") && screenshots.Any(s => s!["form_factor"]?.GetValue<string>() == "wide"), "narrow and wide screenshots");
        foreach (var shot in screenshots)
        {
            string src = shot!["src"]!.GetValue<string>();
            string path = Path.Combine(RepoPaths.WebRoot, src.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            Check.True(File.Exists(path), $"screenshot file {src}");
            var (width, height) = PngSize(File.ReadAllBytes(path));
            Check.Equal(shot["sizes"]!.GetValue<string>(), $"{width}x{height}", $"screenshot {src} dimensions");
        }

        Check.True(manifest["shortcuts"]!.AsArray().Count >= 1, "at least one shortcut");
        foreach (var shortcut in manifest["shortcuts"]!.AsArray())
        {
            Check.True(shortcut!["url"]!.GetValue<string>().StartsWith("/", StringComparison.Ordinal), "a same-origin shortcut");
        }

        string index = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "index.html"));
        Check.True(index.Contains("<link rel=\"manifest\" href=\"/manifest.webmanifest\">", StringComparison.Ordinal), "the game links its manifest");
        Check.True(index.Contains("rel=\"apple-touch-icon\"", StringComparison.Ordinal), "an Apple touch icon");
        Check.True(index.Contains("rel=\"icon\"", StringComparison.Ordinal), "a favicon link");
    }

    [Spec("PWA-02", "The icon set is real PNG/ICO art with the advertised dimensions, and /favicon.ico serves it")]
    public static async Task Icons()
    {
        string icons = Path.Combine(RepoPaths.WebRoot, "icons");
        foreach (var (file, size) in new[] { ("icon-192.png", 192), ("icon-512.png", 512), ("icon-maskable-512.png", 512), ("apple-touch-icon-180.png", 180) })
        {
            var (width, height) = PngSize(File.ReadAllBytes(Path.Combine(icons, file)));
            Check.Equal(size, width, $"{file} width");
            Check.Equal(size, height, $"{file} height");
        }

        var card = PngSize(File.ReadAllBytes(Path.Combine(icons, "og-image.png")));
        Check.Equal("1200x630", $"{card.Width}x{card.Height}", "the social card is the 1.91:1 size");

        byte[] ico = File.ReadAllBytes(Path.Combine(icons, "favicon.ico"));
        Check.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(0)), "ICO reserved field");
        Check.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2)), "ICO image type");
        int count = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4));
        Check.True(count >= 2, "the favicon holds at least two sizes");
        var sizes = new List<int>();
        for (int index = 0; index < count; index++)
        {
            int width = ico[6 + (index * 16)];
            int bytes = BinaryPrimitives.ReadInt32LittleEndian(ico.AsSpan(6 + (index * 16) + 8));
            int offset = BinaryPrimitives.ReadInt32LittleEndian(ico.AsSpan(6 + (index * 16) + 12));
            Check.True(offset + bytes <= ico.Length, "each ICO frame is inside the file");
            Check.True(ico[offset] == 0x89 && ico[offset + 1] == 0x50, "each ICO frame is PNG");
            sizes.Add(width == 0 ? 256 : width);
        }

        Check.True(sizes.Contains(16) && sizes.Contains(32) && sizes.Contains(48), $"favicon sizes ({string.Join(',', sizes)})");

        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        var answer = await SendAsync(server, HttpMethod.Get, "/favicon.ico");
        Check.Equal(200, answer.Status, "a real favicon, not an empty 204");
        Check.Equal("image/x-icon", answer.Headers.GetValueOrDefault("Content-Type"), "favicon media type");
    }

    [Spec("PWA-03", "A versioned service worker precaches the shell and the offline page, the game registers it, and the update flow is offered")]
    public static void OfflineShell()
    {
        string sw = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "sw.js"));
        Check.True(Regex.IsMatch(sw, "const VERSION = '[^']+';"), "a cache version");
        Check.True(sw.Contains("cache.addAll", StringComparison.Ordinal), "the shell is precached at install");
        Check.True(sw.Contains("caches.delete", StringComparison.Ordinal) && sw.Contains("skipWaiting", StringComparison.Ordinal), "activation cleans old caches and takes over");
        Check.True(sw.Contains("request.mode === 'navigate'", StringComparison.Ordinal), "navigations are network-first");
        Check.True(sw.Contains("/offline.html", StringComparison.Ordinal), "the offline page is in the shell");
        Check.True(sw.Contains("/manifest.webmanifest", StringComparison.Ordinal), "the manifest is in the shell");
        Check.False(Regex.IsMatch(sw, "https?://", RegexOptions.IgnoreCase), "the worker references no external URL");
        Check.False(sw.Contains("importScripts", StringComparison.Ordinal), "no third-party worker script");

        var shellBlock = Regex.Match(sw, "const SHELL = \\[(?<body>[\\s\\S]*?)\\];").Groups["body"].Value;
        var shell = Regex.Matches(shellBlock, "'(?<url>[^']*)'").Select(m => m.Groups["url"].Value).Distinct().ToList();
        Check.True(shell.Count > 40, $"the shell lists the module graph ({shell.Count} entries)");
        foreach (string url in shell.Where(u => u != "/"))
        {
            string relative = url.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            Check.True(File.Exists(Path.Combine(RepoPaths.WebRoot, relative)), $"precached file {url}");
        }

        string app = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "app.js"));
        Check.True(app.Contains("registerPwa()", StringComparison.Ordinal), "the game registers the worker");
        string pwa = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "pwa.js"));
        Check.True(pwa.Contains("serviceWorker.register('/sw.js'", StringComparison.Ordinal), "the worker scope");
        Check.True(pwa.Contains("SKIP_WAITING", StringComparison.Ordinal) && pwa.Contains("location.reload()", StringComparison.Ordinal), "an update reloads on request");
        Check.True(pwa.Contains("beforeinstallprompt", StringComparison.Ordinal), "an install prompt");
        Check.True(pwa.Contains("toast-dismiss", StringComparison.Ordinal) && pwa.Contains("aria-label', 'Dismiss'", StringComparison.Ordinal), "the install offer has a labelled dismiss button");
        Check.True(pwa.Contains("installDismissed", StringComparison.Ordinal) && pwa.Contains("localStorage.setItem(INSTALL_DISMISSED_KEY", StringComparison.Ordinal), "a dismissed install offer is remembered");

        // Cache boundary (G-38): auth and sandbox responses never enter the shell, and a fingerprint is
        // never ignored, so a security fix cannot be masked by a stale cache.
        Check.True(sw.Contains("'/auth/'", StringComparison.Ordinal) && sw.Contains("'/dev/'", StringComparison.Ordinal), "auth and dev are excluded from the cache");
        Check.True(sw.Contains("isAppShell(request.url)", StringComparison.Ordinal), "only the game shell is cached as a navigation");
        Check.False(sw.Contains("ignoreSearch", StringComparison.Ordinal), "the ?v= fingerprint is part of the cache key");
        Check.False(sw.Contains("/js/auth/oidc.js", StringComparison.Ordinal), "the auth module is not part of the shell");

        string offline = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "offline.html"));
        Check.True(offline.Contains("<main", StringComparison.Ordinal) && offline.Contains("<h1", StringComparison.Ordinal), "the offline page is structured");
        Check.True(offline.Contains("/css/offline.css", StringComparison.Ordinal) && offline.Contains("type=\"module\"", StringComparison.Ordinal), "it uses external CSS and a module");
        Check.True(offline.Contains("role=\"status\"", StringComparison.Ordinal), "reconnecting is announced");
    }

    [Spec("PWA-04", "Edge loads the board, registers the shell worker and fills its cache; the offline reload is proven by the check-offline gate (PWA-05)")]
    public static async Task WorkerRegistration()
    {
        string edge = EdgeRunner.Locate()
            ?? throw new SpecFailedException("Microsoft Edge was not found, so the worker drill did not run. Set DOMINORUSH_EDGE to msedge.exe.");
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        string url = server.Client.BaseAddress!.ToString();
        string profile = Path.Combine(Path.GetTempPath(), "DominoRushPwa", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);

        try
        {
            string online = await DumpAsync(edge, profile, url);
            for (int attempt = 0; attempt < 3 && !ShellCached(profile); attempt++)
            {
                await Task.Delay(1500);
                online = await DumpAsync(edge, profile, url);
            }

            Check.True(online.Contains("id=\"place-button\"", StringComparison.Ordinal), "the board renders: " + Tail(online, 300));
            Check.False(online.Contains("ERR_", StringComparison.Ordinal), "no browser error page");
            Check.True(ShellCached(profile), "the service worker cached the shell while online");
            Measurements.Record("PWA-04", "Edge headless registered the worker and filled the cache");
        }
        finally
        {
            try
            {
                Directory.Delete(profile, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
    /// <summary>The worker cache lives under the profile; an empty folder means install has not finished yet.</summary>
    private static bool ShellCached(string profile)
    {
        string cache = Path.Combine(profile, "Default", "Service Worker", "CacheStorage");
        return Directory.Exists(cache) && Directory.EnumerateFiles(cache, "*", SearchOption.AllDirectories).Any();
    }

    private static async Task<string> DumpAsync(string edge, string profile, string url)
    {
        var start = new System.Diagnostics.ProcessStartInfo(edge)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var arguments = new List<string>();
        if (Environment.GetEnvironmentVariable("DOMINORUSH_EDGE_NO_SANDBOX") == "1")
        {
            arguments.Add("--no-sandbox");
        }

        arguments.AddRange(new[]
        {
            "--headless=new", "--disable-gpu", "--mute-audio", "--no-first-run", "--no-default-browser-check",
            "--disable-extensions", "--disable-sync", "--disable-background-networking", "--disable-component-update",
            "--no-proxy-server", $"--user-data-dir={profile}", "--virtual-time-budget=20000", "--dump-dom", url,
        });
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = System.Diagnostics.Process.Start(start) ?? throw new SpecFailedException("Edge could not be started.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await Task.WhenAny(process.WaitForExitAsync(), Task.Delay(TimeSpan.FromSeconds(90)));
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            throw new SpecFailedException("Edge did not finish the offline drill in 90 s.");
        }

        string dom = await stdout;
        string errors = await stderr;
        if (string.IsNullOrWhiteSpace(dom))
        {
            throw new SpecFailedException("Edge produced no DOM for " + url + ". stderr: " + Tail(errors, 400));
        }

        return dom;
    }

    private static string Tail(string text, int length) => text.Length <= length ? text : text[^length..];

    [Spec("A11Y-05", "Windows forced colours keeps controls outlined, focus visible and the canvas an image")]
    public static void ForcedColors()
    {
        string css = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "css", "app.css"));
        var block = Regex.Match(css, "@media \\(forced-colors: active\\)\\s*\\{(?<body>[\\s\\S]*)\\}");
        Check.True(block.Success, "app.css styles forced colours");
        string body = block.Groups["body"].Value;
        Check.True(body.Contains("border: 2px solid CanvasText", StringComparison.Ordinal), "controls keep a visible border");
        Check.True(body.Contains("outline: 3px solid Highlight", StringComparison.Ordinal), "focus stays visible");
        Check.True(body.Contains("forced-color-adjust: none", StringComparison.Ordinal), "the canvas keeps its art");
        Check.True(body.Contains("-webkit-text-stroke: 0", StringComparison.Ordinal), "outlined lettering drops the stroke");
        Check.True(body.Contains("box-shadow: none", StringComparison.Ordinal), "decorative shadows are dropped");

        string offline = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "css", "offline.css"));
        Check.True(offline.Contains("@media (forced-colors: active)", StringComparison.Ordinal), "the offline page is styled for forced colours too");
    }

    [Spec("A11Y-06", "The dev panel has one h1, and every generated table has a caption")]
    public static void DevPanelStructure()
    {
        string page = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "dev", "index.html"));
        Check.Equal(1, Regex.Matches(page, "<h1\\b", RegexOptions.IgnoreCase).Count, "one h1 on the dev page");
        Check.True(Regex.IsMatch(page, "<h1[^>]*>\\s*Domino Rush dev sandbox", RegexOptions.IgnoreCase), "the h1 names the page");

        string js = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "dev", "dev.js"));
        Check.True(js.Contains("function table(target, headers, rows, caption)", StringComparison.Ordinal), "the table helper accepts a caption");
        Check.True(js.Contains("el('caption'", StringComparison.Ordinal), "it always writes a caption element");
        Check.True(js.Contains("function captionFor(target)", StringComparison.Ordinal), "a caption comes from the section heading");
        Check.False(js.Contains("replaceChildren(head, el('tbody'", StringComparison.Ordinal), "no table is rendered without a caption");
    }

    [Spec("JS-THEME-03", "Theme tokens match the page: the theme colour is the sky token, colour-scheme is light, and the shipped theme has no dead keys")]
    public static void ThemeTokens()
    {
        string index = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "index.html"));
        Check.True(index.Contains($"<meta name=\"theme-color\" content=\"{SkyTop}\">", StringComparison.Ordinal), "theme-colour matches --sky-top");
        Check.True(index.Contains("<meta name=\"color-scheme\" content=\"light\">", StringComparison.Ordinal), "the page declares a light colour scheme");
        Check.False(index.Contains("local prototype", StringComparison.Ordinal), "production branding, not a prototype title");
        Check.True(index.Contains("<title>Domino Rush</title>", StringComparison.Ordinal), "the production title");
        Check.True(index.Contains("property=\"og:title\"", StringComparison.Ordinal) && index.Contains("name=\"twitter:card\"", StringComparison.Ordinal), "social meta");
        Check.True(index.Contains("<noscript>", StringComparison.Ordinal), "a no-JavaScript notice");

        string css = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "css", "app.css"));
        Check.True(css.Contains("--sky-top: #23aaf5;", StringComparison.Ordinal), "the sky token");
        Check.True(css.Contains("color-scheme: light;", StringComparison.Ordinal), "the CSS colour scheme matches the meta");

        string theme = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "visual", "theme.default.json"));
        var document = JsonNode.Parse(theme)!.AsObject();
        Check.False(document["text"]!.AsObject().ContainsKey("replay"), "the removed Replay control leaves no dead theme key");

        string source = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "presentation", "theme.js"));
        Check.True(source.Contains("const THEME_KEYS = new Set([", StringComparison.Ordinal), "theme.js lists the allowed sections");
        Check.True(source.Contains("unknown theme section ignored", StringComparison.Ordinal), "an unknown section is reported");
        Check.True(source.Contains("unknown key ignored", StringComparison.Ordinal), "an unknown text key is reported");
    }

    [Spec("JS-UI-01", "Golden Boardwalk v4: local OFL fonts register through FontFace, the sprite/state art kit is shipped, the boot splash has an error retry, and the premium layer is precached")]
    public static void PremiumUiKit()
    {
        string web = RepoPaths.WebRoot;
        string index = File.ReadAllText(Path.Combine(web, "index.html"));
        Check.True(index.Contains("/css/premium.css", StringComparison.Ordinal), "premium.css is linked");
        Check.True(index.IndexOf("/css/premium.css", StringComparison.Ordinal) > index.IndexOf("/css/line.css", StringComparison.Ordinal), "premium.css loads after the base stylesheets");
        Check.True(index.Contains("id=\"boot-screen\"", StringComparison.Ordinal), "the boot splash exists");
        Check.True(index.Contains("id=\"boot-retry\"", StringComparison.Ordinal) && index.Contains("id=\"boot-error\"", StringComparison.Ordinal), "the boot error panel has a retry");
        Check.True(index.Contains("/visual/ui/art.svg#loading-medallion", StringComparison.Ordinal) && index.Contains("/visual/ui/art.svg#rocco-error", StringComparison.Ordinal), "the boot splash uses the art sprite");
        Check.True(index.Contains("images/ui/icons.svg#flame", StringComparison.Ordinal) && index.Contains("images/ui/icons.svg#clock", StringComparison.Ordinal), "the HUD chips carry semantic icons");

        foreach (string font in new[] { "LilitaOne-Regular.ttf", "Sniglet-Regular.ttf", "Sniglet-ExtraBold.ttf", "OFL-LilitaOne.txt", "OFL-Sniglet.txt" })
        {
            Check.True(File.Exists(Path.Combine(web, "visual", "fonts", font)), $"local font file {font}");
        }

        string fonts = File.ReadAllText(Path.Combine(web, "js", "fonts.js"));
        Check.True(fonts.Contains("new FontFace(", StringComparison.Ordinal) && fonts.Contains("/visual/fonts/", StringComparison.Ordinal), "fonts register through the FontFace API from local files");
        Check.True(fonts.Contains("export function loadFonts", StringComparison.Ordinal), "the loader has a fallback timeout");
        foreach (string sheet in new[] { "css/app.css", "css/theme-2.0.css", "css/premium.css" })
        {
            string text = File.ReadAllText(Path.Combine(web, sheet.Replace('/', Path.DirectorySeparatorChar)));
            Check.False(text.Contains("@font-face", StringComparison.Ordinal), $"{sheet}: no CSS @font-face");
        }

        string headers = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "DominoRush.Server", "Http", "SecurityHeaders.cs"));
        Check.True(headers.Contains("font-src 'self'", StringComparison.Ordinal), "CSP allows same-origin fonts only");
        string host = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "DominoRush.Server", "Http", "StaticHost.cs"));
        Check.True(host.Contains(".ttf", StringComparison.Ordinal) && host.Contains("font/ttf", StringComparison.Ordinal), "the static host serves font/ttf");

        string app = File.ReadAllText(Path.Combine(web, "js", "app.js"));
        Check.True(app.Contains("import { loadFonts } from './fonts.js';", StringComparison.Ordinal), "app.js imports the font loader");
        Check.True(app.Contains("function markBootReady()", StringComparison.Ordinal) && app.Contains("function showBootError(", StringComparison.Ordinal), "the boot splash has ready and error states");
        Check.True(app.Contains("ui.bootRetry?.addEventListener('click'", StringComparison.Ordinal), "the boot retry is wired");

        string art = File.ReadAllText(Path.Combine(web, "js", "ui", "art.js"));
        foreach (string helper in new[] { "export function icon", "export function illustration", "export function loadingState", "export function emptyState", "export function errorState", "export function setBusy" })
        {
            Check.True(art.Contains(helper, StringComparison.Ordinal), $"art.js exposes {helper}");
        }

        string icons = File.ReadAllText(Path.Combine(web, "images", "ui", "icons.svg"));
        foreach (string id in new[] { "coin", "gem", "bolt", "star", "token", "shield", "tower", "attack", "help", "tap", "close", "gift", "settings", "inbox", "upgrades", "empire", "island", "season", "shop", "back", "chest", "crown", "lock", "check", "clock", "flame", "sparkle", "plus", "minus", "sound", "refresh", "cloud-offline", "warning", "compass", "medal" })
        {
            Check.True(icons.Contains($"id=\"{id}\"", StringComparison.Ordinal), $"icon sprite has {id}");
        }

        string illustrations = File.ReadAllText(Path.Combine(web, "visual", "ui", "art.svg"));
        foreach (string id in new[] { "empty-chest", "empty-compass", "rocco-error", "loading-medallion", "ribbon-wings" })
        {
            Check.True(illustrations.Contains($"id=\"{id}\"", StringComparison.Ordinal), $"art sprite has {id}");
        }

        string merge = File.ReadAllText(Path.Combine(web, "visual", "ui", "merge-items.svg"));
        string sideGames = File.ReadAllText(Path.Combine(web, "js", "features", "side-games.js"));
        Check.False(sideGames.Contains("glyph:", StringComparison.Ordinal), "Merge Island uses sprites instead of emoji glyphs");
        Check.True(sideGames.Contains("mergeIcon(", StringComparison.Ordinal), "Merge Island draws sprite icons");
        foreach (string id in new[] { "shell", "fish", "starfish", "crab", "coins", "gem", "crown", "gift", "crystal", "octopus", "dolphin", "statue", "trophy" })
        {
            Check.True(merge.Contains($"id=\"{id}\"", StringComparison.Ordinal), $"merge sprite has {id}");
        }

        string premium = File.ReadAllText(Path.Combine(web, "css", "premium.css"));
        Check.False(premium.Contains(":root", StringComparison.Ordinal), "premium.css redefines no tokens");
        Check.True(premium.Contains(".boot-screen", StringComparison.Ordinal) && premium.Contains(".state-error", StringComparison.Ordinal) && premium.Contains(".state-empty", StringComparison.Ordinal), "the premium layer styles the boot and state components");
        Check.True(premium.Contains("@media (min-width: 700px)", StringComparison.Ordinal) && premium.Contains("body.line-mode .feature-sheet", StringComparison.Ordinal), "the premium layer adds the desktop frame and bottom sheets");
        Check.False(premium.Contains("http://", StringComparison.OrdinalIgnoreCase) || premium.Contains("https://", StringComparison.OrdinalIgnoreCase), "premium.css references no external URL");

        string sw = File.ReadAllText(Path.Combine(web, "sw.js"));
        foreach (string entry in new[] { "/css/premium.css", "/js/fonts.js", "/js/ui/art.js", "/visual/ui/art.svg", "/visual/ui/merge-items.svg" })
        {
            Check.True(sw.Contains($"'{entry}'", StringComparison.Ordinal), $"service worker shell precaches {entry}");
        }

        string offline = File.ReadAllText(Path.Combine(web, "offline.html"));
        Check.True(offline.Contains("/css/premium.css", StringComparison.Ordinal) && offline.Contains("/visual/ui/art.svg#rocco-error", StringComparison.Ordinal), "the offline page uses the premium art layer");

        string i18n = File.ReadAllText(Path.Combine(web, "js", "i18n.js"));
        Check.True(i18n.Contains("'boot.loading'", StringComparison.Ordinal) && i18n.Contains("'boot.error'", StringComparison.Ordinal) && i18n.Contains("'boot.retry'", StringComparison.Ordinal), "the boot strings are in the catalogue");
    }

    [Spec("DOC-01", "STATUS.md and ROADMAP.md state the current spec count, so no document drifts behind the suite")]
    public static void DocumentationCounts()
    {
        int total = typeof(Program).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Count(m => m.GetCustomAttribute<SpecAttribute>() is not null);
        string expected = string.Create(CultureInfo.InvariantCulture, $"{total}/{total} specs");

        foreach (string file in new[] { "STATUS.md", "docs/ROADMAP.md" })
        {
            string text = File.ReadAllText(Path.Combine(RepoPaths.Root, file.Replace('/', Path.DirectorySeparatorChar)));
            Check.True(text.Contains(expected, StringComparison.Ordinal), $"{file}: says '{expected}' (the suite has {total} specs)");
        }
    }

    private static async Task<(int Status, Dictionary<string, string> Headers, string Body)> SendAsync(
        TestServer server,
        HttpMethod method,
        string path,
        string? acceptEncoding = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (acceptEncoding is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept-Encoding", acceptEncoding);
        }

        using var response = await server.Client.SendAsync(request);
        var headers = Headers.Of(response);
        string body = method == HttpMethod.Head ? string.Empty : await response.Content.ReadAsStringAsync();
        return ((int)response.StatusCode, headers, body);
    }

    private static (int Width, int Height) PngSize(byte[] bytes)
    {
        Check.True(bytes.Length > 24, "a PNG has a header");
        Check.True(bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47, "PNG signature");
        int width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16));
        int height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20));
        Check.True(width > 0 && height > 0, "PNG dimensions");
        return (width, height);
    }
}









