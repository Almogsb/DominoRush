using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Routing.Template;

namespace DominoRush.Server.Http;

/// <summary>Methods accepted by the mapped API endpoints for a request path, for 405 answers.</summary>
public static class ApiMethods
{
    public static IReadOnlyList<string> AllowedFor(HttpContext http)
    {
        var allowed = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var endpoint in http.RequestServices.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            // Fallback endpoints carry no method metadata: they accept every method and say nothing about the path.
            if (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>() is not { HttpMethods.Count: > 0 } metadata)
            {
                continue;
            }

            var matcher = new TemplateMatcher(new RouteTemplate(endpoint.RoutePattern), []);
            if (matcher.TryMatch(http.Request.Path, []))
            {
                allowed.UnionWith(metadata.HttpMethods);
            }
        }

        return [.. allowed];
    }
}
