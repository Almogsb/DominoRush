using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// Append-only local analytics sink (WP5.2): one NDJSON line per accepted batch under data/analytics.
/// The player id is pseudonymized with SHA-256 before it is written; the sink holds no other identity.
/// </summary>
public sealed class FileAnalyticsSink : IAnalyticsSink, IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _directory;

    public FileAnalyticsSink(string dataDirectory)
    {
        _directory = Path.Combine(dataDirectory, "analytics");
    }

    public async Task AppendAsync(string playerId, IReadOnlyList<AnalyticsEvent> events, DateTimeOffset receivedAt, CancellationToken cancellationToken)
    {
        string reference = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(playerId))).ToLowerInvariant()[..16];
        var record = new
        {
            player = reference,
            receivedAt = receivedAt.ToUniversalTime().ToString("O"),
            events,
        };
        string line = JsonSerializer.Serialize(record, Json);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(_directory);
            string path = Path.Combine(_directory, $"events-{receivedAt:yyyyMMdd}.jsonl");
            await File.AppendAllTextAsync(path, line + "\n", new UTF8Encoding(false), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
