using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace DominoRush.Server.Http;

/// <summary>
/// Static delivery: response compression, the fingerprinted game page, the dev-panel exclusion, the
/// immutable-cache policy and the favicon. L2 owns this file; the composition root only calls it.
/// </summary>
public static class StaticHost
{
    /// <summary>Registers compression and the parsed asset table before the app is built.</summary>
    public static void Add(IServiceCollection services, StaticAssets assets)
    {
        // Brotli and gzip for text assets (D-07). The compressible types are pinned so a new MIME type
        // such as the web app manifest does not silently ship uncompressed.
        services.AddResponseCompression(compression =>
        {
            compression.EnableForHttps = true;
            compression.Providers.Add<BrotliCompressionProvider>();
            compression.Providers.Add<GzipCompressionProvider>();
            compression.MimeTypes =
            [
                "text/html", "text/css", "text/plain", "text/javascript", "application/javascript",
                "application/json", "application/manifest+json", "image/svg+xml", "text/xml", "application/xml",
            ];
        });
        services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        services.AddSingleton(assets);
    }

    /// <summary>Adds the static middleware in the order the cache and security checks depend on.</summary>
    public static void Use(WebApplication app, ServerOptions options, StaticAssets assets)
    {
        app.UseResponseCompression();

        // The game page and the worker are generated: the page carries ?v= fingerprints, the worker
        // carries a build cache version. Both stay no-cache, so a release is visible on the next request.
        app.Use(async (context, next) =>
        {
            if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            {
                if (context.Request.Path == "/"
                    || context.Request.Path.Equals("/index.html", StringComparison.OrdinalIgnoreCase))
                {
                    await StaticAssets.ServeIndexAsync(context);
                    return;
                }

                if (context.Request.Path.Equals("/sw.js", StringComparison.OrdinalIgnoreCase))
                {
                    await StaticAssets.ServeServiceWorkerAsync(context);
                    return;
                }
            }

            await next();
        });

        if (!options.DevMode)
        {
            app.Use(DevEndpoints.HideDevPanelAsync);
        }

        // A normal server must not serve the dev panel under any spelling of its path (//dev/, /dev./, /dev\).
        var webRoot = new PhysicalFileProvider(Path.GetFullPath(options.WebRoot));
        app.Lifetime.ApplicationStopped.Register(webRoot.Dispose);
        IFileProvider files = options.DevMode
            ? webRoot
            : new HiddenDirectoryFileProvider(webRoot, Path.Combine(webRoot.Root, DevEndpoints.PanelPath.TrimStart('/')));
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        var contentTypes = new FileExtensionContentTypeProvider();
        contentTypes.Mappings[".ttf"] = "font/ttf";
        contentTypes.Mappings[".woff2"] = "font/woff2";
        contentTypes.Mappings[".woff"] = "font/woff";
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = files,
            ContentTypeProvider = contentTypes,
            OnPrepareResponse = file =>
            {
                var request = file.Context.Request;
                file.Context.Response.Headers.CacheControl = assets.CacheControlFor(request.Path, request.Query["v"]);
            },
        });

        // The build & topple preview has a friendly entry point; the page itself is a normal static file.
        app.MapGet("/preview", () => Results.Redirect("/preview.html", permanent: false));
    }

    /// <summary>Serves the real favicon from the parsed asset table.</summary>
    public static void MapFavicon(WebApplication app, StaticAssets assets)
    {
        app.MapGet("/favicon.ico", (HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.File(assets.FaviconPath, "image/x-icon");
        });
    }
}
