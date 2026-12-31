using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using DominoRush.Application;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>
/// Local observability (MON-01): per-route counters and a latency histogram, with no player, subject or
/// request-body data. Labels are route templates, never ids, so cardinality stays bounded. The endpoint is
/// loopback-only unless DOMINORUSH_METRICS_TOKEN is set, in which case a trusted peer must present it.
/// </summary>
public sealed class RequestMetrics
{
    /// <summary>Prometheus buckets in milliseconds; the last bucket is +Inf.</summary>
    private static readonly double[] Bounds = [5, 10, 25, 50, 100, 250, 500, 1000, 2500, 5000];

    private static readonly ActivitySource TraceSource = new("DominoRush.Server", "1.0");

    private readonly ConcurrentDictionary<string, Series> _series = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Histogram> _durations = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Series> _traceSpans = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<SlowSpan> _slowSpans = new();
    private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;
    private long _total;
    private long _slowTotal;
    private int _ready = -1;

    public long Total => Interlocked.Read(ref _total);

    public static Activity? StartActivity(HttpContext context)
    {
        var activity = TraceSource.StartActivity("http.request", ActivityKind.Server);
        activity?.SetTag("http.method", context.Request.Method);
        return activity;
    }

    /// <summary>The last readiness answer: 1 ready, 0 degraded, -1 not probed yet.</summary>
    public void SetReady(bool ready) => Volatile.Write(ref _ready, ready ? 1 : 0);

    /// <summary>Maps a request path to a bounded label: a versioned API resource, a page, or static.</summary>
    public static string Label(PathString path)
    {
        string value = path.Value ?? "/";
        if (value.StartsWith("/api/v1/", StringComparison.Ordinal))
        {
            string[] parts = value.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 3 ? "/api/v1/" + parts[2] : "/api/v1";
        }

        if (value.StartsWith("/api/", StringComparison.Ordinal))
        {
            return "/api";
        }

        if (value.StartsWith("/dev", StringComparison.OrdinalIgnoreCase))
        {
            return "/dev";
        }

        if (value is "/" or "/index.html" || value.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            return "/page";
        }

        return value.StartsWith("/icons/", StringComparison.Ordinal) || value.StartsWith("/css/", StringComparison.Ordinal)
            || value.StartsWith("/js/", StringComparison.Ordinal) || value.StartsWith("/visual/", StringComparison.Ordinal)
            ? "/static"
            : "/other";
    }

    public void Record(string route, int status, TimeSpan elapsed, string? traceId = null)
    {
        Interlocked.Increment(ref _total);
        string statusClass = status switch
        {
            < 300 => "2xx",
            < 400 => "3xx",
            < 500 => "4xx",
            _ => "5xx",
        };
        _traceSpans.AddOrUpdate(
            route + "|" + statusClass,
            _ => new Series(1),
            (_, current) =>
            {
                Interlocked.Increment(ref current.Count);
                return current;
            });
        _series.AddOrUpdate(
            route + "|" + statusClass,
            _ => new Series(1),
            (_, current) =>
            {
                Interlocked.Increment(ref current.Count);
                return current;
            });
        _durations.GetOrAdd(route, _ => new Histogram()).Observe(elapsed.TotalMilliseconds);

        if (elapsed.TotalMilliseconds >= 250)
        {
            Interlocked.Increment(ref _slowTotal);
            _slowSpans.Enqueue(new SlowSpan(route, statusClass, (int)Math.Round(elapsed.TotalMilliseconds), traceId));
            while (_slowSpans.Count > 20)
            {
                _slowSpans.TryDequeue(out _);
            }
        }
    }

    public string Prometheus(BuildDiagnostics? diagnostics = null)
    {
        var text = new StringBuilder();
        text.AppendLine("# HELP domino_http_requests_total Requests by route label and status class.");
        text.AppendLine("# TYPE domino_http_requests_total counter");
        foreach (var entry in _series.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            string[] parts = entry.Key.Split('|');
            text.Append("domino_http_requests_total{route=\"").Append(parts[0]).Append("\",status=\"").Append(parts[1])
                .Append("\"} ").Append(entry.Value.Count.ToString(CultureInfo.InvariantCulture)).AppendLine();
        }

        text.AppendLine("# HELP domino_http_request_duration_ms Request latency in milliseconds.");
        text.AppendLine("# TYPE domino_http_request_duration_ms histogram");
        foreach (var entry in _durations.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            foreach (var (bound, count) in entry.Value.Buckets())
            {
                text.Append("domino_http_request_duration_ms_bucket{route=\"").Append(entry.Key).Append("\",le=\"")
                    .Append(double.IsPositiveInfinity(bound) ? "+Inf" : bound.ToString(CultureInfo.InvariantCulture)).Append("\"} ")
                    .Append(count.ToString(CultureInfo.InvariantCulture)).AppendLine();
            }

            text.Append("domino_http_request_duration_ms_count{route=\"").Append(entry.Key).Append("\"} ")
                .Append(entry.Value.Count.ToString(CultureInfo.InvariantCulture)).AppendLine();
        }

        text.AppendLine("# HELP domino_trace_spans_total Request spans by route label and status class (in-process trace correlation).");
        text.AppendLine("# TYPE domino_trace_spans_total counter");
        foreach (var entry in _traceSpans.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            string[] parts = entry.Key.Split('|');
            text.Append("domino_trace_spans_total{route=\"").Append(parts[0]).Append("\",status=\"").Append(parts[1])
                .Append("\"} ").Append(entry.Value.Count.ToString(CultureInfo.InvariantCulture)).AppendLine();
        }

        text.AppendLine("# HELP domino_trace_slow_total Requests slower than 250 ms; the ring keeps the last 20 without payload or identity.");
        text.AppendLine("# TYPE domino_trace_slow_total counter");
        text.Append("domino_trace_slow_total ").Append(Interlocked.Read(ref _slowTotal).ToString(CultureInfo.InvariantCulture)).AppendLine();

        int ready = Volatile.Read(ref _ready);
        if (ready >= 0)
        {
            text.AppendLine("# HELP domino_ready The last deep-readiness answer: 1 ready, 0 degraded.");
            text.AppendLine("# TYPE domino_ready gauge");
            text.Append("domino_ready ").Append(ready.ToString(CultureInfo.InvariantCulture)).AppendLine();
        }

        if (diagnostics is not null)
        {
            text.AppendLine("# HELP domino_build_runs_total Committed build runs by level and outcome (stalled = stuck run).");
            text.AppendLine("# TYPE domino_build_runs_total counter");
            foreach (var (levelId, outcome, count) in diagnostics.Runs())
            {
                text.Append("domino_build_runs_total{levelId=\"").Append(levelId).Append("\",outcome=\"").Append(outcome)
                    .Append("\"} ").Append(count.ToString(CultureInfo.InvariantCulture)).AppendLine();
            }

            text.AppendLine("# HELP domino_build_stuck_runs_total Committed build runs that stalled (stuck runs).");
            text.AppendLine("# TYPE domino_build_stuck_runs_total counter");
            text.Append("domino_build_stuck_runs_total ").Append(diagnostics.Stalled.ToString(CultureInfo.InvariantCulture)).AppendLine();

            text.AppendLine("# HELP domino_client_errors_total Client error beacons by allow-listed kind and page label (counts only).");
            text.AppendLine("# TYPE domino_client_errors_total counter");
            foreach (var (kind, route, count) in diagnostics.ClientErrors())
            {
                text.Append("domino_client_errors_total{kind=\"").Append(kind).Append("\",route=\"").Append(route)
                    .Append("\"} ").Append(count.ToString(CultureInfo.InvariantCulture)).AppendLine();
            }
        }

        return text.ToString();
    }

    /// <summary>Structured snapshot with the two local SLOs: bootstrap p95 ≤ 500 ms, other API p95 ≤ 200 ms.</summary>
    public object Snapshot(BuildDiagnostics? diagnostics = null)
    {
        var routes = _durations
            .OrderBy(e => e.Key, StringComparer.Ordinal)
            .Select(entry =>
            {
                double? p95 = entry.Value.Percentile(0.95);
                int? budget = Budget(entry.Key);
                return new
                {
                    route = entry.Key,
                    count = entry.Value.Count,
                    p95Ms = p95 is null ? (double?)null : Math.Round(p95.Value, 1),
                    budgetMs = budget,
                    met = budget is null || p95 is null ? (bool?)null : p95 <= budget,
                };
            })
            .ToList();

        var traces = _traceSpans
            .OrderBy(e => e.Key, StringComparer.Ordinal)
            .Select(entry =>
            {
                string[] parts = entry.Key.Split('|');
                return new { route = parts[0], status = parts[1], count = entry.Value.Count };
            })
            .ToList();

        return new
        {
            startedAt = _startedAt,
            uptimeSeconds = Math.Round((DateTimeOffset.UtcNow - _startedAt).TotalSeconds, 1),
            total = Total,
            ready = Volatile.Read(ref _ready) switch { 1 => "ready", 0 => "degraded", _ => (string?)null },
            routes,
            traces = new
            {
                spans = traces,
                slow = Interlocked.Read(ref _slowTotal),
                recentSlow = _slowSpans.ToArray().Select(span => new
                {
                    route = span.Route,
                    status = span.Status,
                    elapsedMs = span.ElapsedMs,
                    traceId = span.TraceId,
                }).ToList(),
            },
            build = diagnostics is null
                ? null
                : new
                {
                    toppled = diagnostics.Toppled,
                    stalled = diagnostics.Stalled,
                    runs = diagnostics.Runs().Select(run => new { levelId = run.LevelId, outcome = run.Outcome, count = run.Count }).ToList(),
                },
            clientErrors = diagnostics is null
                ? null
                : diagnostics.ClientErrors().Select(error => new { kind = error.Kind, route = error.Route, count = error.Count }).ToList(),
        };
    }

    private sealed record SlowSpan(string Route, string Status, int ElapsedMs, string? TraceId);

    private static int? Budget(string route) => route switch
    {
        "/api/v1/bootstrap" => 500,
        var api when api.StartsWith("/api/", StringComparison.Ordinal) => 200,
        _ => null,
    };

    private sealed class Series(long count)
    {
        public long Count = count;
    }

    private sealed class Histogram
    {
        private readonly long[] _buckets = new long[Bounds.Length + 1];
        private long _count;
        private long _sumMs;

        public long Count => Interlocked.Read(ref _count);

        public void Observe(double milliseconds)
        {
            int index = Array.FindIndex(Bounds, bound => milliseconds <= bound);
            if (index < 0)
            {
                index = Bounds.Length;
            }

            Interlocked.Increment(ref _buckets[index]);
            Interlocked.Increment(ref _count);
            Interlocked.Add(ref _sumMs, (long)Math.Round(milliseconds));
        }

        public IEnumerable<(double Bound, long Count)> Buckets()
        {
            long cumulative = 0;
            for (int index = 0; index < Bounds.Length; index++)
            {
                cumulative += Interlocked.Read(ref _buckets[index]);
                yield return (Bounds[index], cumulative);
            }

            yield return (double.PositiveInfinity, Count);
        }

        /// <summary>The smallest bucket whose cumulative count reaches the percentile (a bound estimate).</summary>
        public double? Percentile(double percentile)
        {
            long target = (long)Math.Ceiling(Count * percentile);
            if (target <= 0)
            {
                return null;
            }

            long cumulative = 0;
            for (int index = 0; index <= Bounds.Length; index++)
            {
                cumulative += Interlocked.Read(ref _buckets[index]);
                if (cumulative >= target)
                {
                    return index == Bounds.Length ? Bounds[^1] * 2 : Bounds[index];
                }
            }

            return null;
        }
    }
}

public static class RequestMetricsEndpoint
{
    public const string TokenVariable = "DOMINORUSH_METRICS_TOKEN";

    public static void UseRequestMetrics(this IApplicationBuilder app, RequestMetrics metrics)
    {
        app.Use(async (context, next) =>
        {
            long started = Stopwatch.GetTimestamp();
            using var activity = RequestMetrics.StartActivity(context);
            try
            {
                await next();
            }
            finally
            {
                if (!context.Request.Path.Equals("/metrics", StringComparison.Ordinal))
                {
                    string route = RequestMetrics.Label(context.Request.Path);
                    activity?.SetTag("http.route", route);
                    activity?.SetTag("http.status_code", context.Response.StatusCode);
                    string traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
                    metrics.Record(route, context.Response.StatusCode, Stopwatch.GetElapsedTime(started), traceId);
                }
            }
        });
    }

    /// <summary>Maps <c>/metrics</c> (text) and <c>/metrics?format=json</c> (snapshot). Never cached.</summary>
    public static void MapRequestMetrics(this WebApplication app, RequestMetrics metrics, BuildDiagnostics? diagnostics = null)
    {
        app.MapGet("/metrics", (HttpContext http) =>
        {
            if (!Allowed(http))
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "no-store";
            return string.Equals(http.Request.Query["format"], "json", StringComparison.OrdinalIgnoreCase)
                ? Results.Json(metrics.Snapshot(diagnostics), ApiJson.Options)
                : Results.Text(metrics.Prometheus(diagnostics), "text/plain; version=0.0.4; charset=utf-8");
        }).AllowAnonymous();
    }

    private static bool Allowed(HttpContext http)
    {
        string? token = Environment.GetEnvironmentVariable(TokenVariable);
        if (!string.IsNullOrEmpty(token))
        {
            string? provided = http.Request.Headers.Authorization.Count == 1 ? http.Request.Headers.Authorization[0] : null;
            return provided is { Length: > 7 } && provided.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                && CsrfTokens.Matches(token, provided[7..]);
        }

        return http.Connection.RemoteIpAddress is { } address && IPAddress.IsLoopback(address);
    }
}

