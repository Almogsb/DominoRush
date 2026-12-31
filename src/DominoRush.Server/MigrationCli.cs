using System.Text.Json;
using DominoRush.Application;
using DominoRush.Infrastructure;

namespace DominoRush.Server;

/// <summary>One-way migration from a file data directory into a database store.</summary>
public static class MigrationCli
{
    public static async Task<int> RunAsync(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                values[args[i]] = args[++i];
            }
        }

        if (!values.TryGetValue("--migrate-from", out string? from) || string.IsNullOrWhiteSpace(from))
        {
            Console.Error.WriteLine("FAIL  --migrate-from <file data directory> is required.");
            return 2;
        }

        string source = Path.GetFullPath(from);
        if (!Directory.Exists(source))
        {
            Console.Error.WriteLine($"FAIL  Source data directory not found: {source}");
            return 2;
        }

        string store = values.GetValueOrDefault("--store", "sqlite").ToLowerInvariant();
        string data = Path.GetFullPath(values.GetValueOrDefault("--data", source));
        if (store is not ("sqlite" or "postgres" or "postgresql"))
        {
            Console.Error.WriteLine("FAIL  --store must be sqlite or postgres for migration.");
            return 2;
        }

        string? database = values.GetValueOrDefault("--database");
        if (store is "postgres" or "postgresql" && string.IsNullOrWhiteSpace(database))
        {
            Console.Error.WriteLine("FAIL  --database <connection string> is required for PostgreSQL.");
            return 2;
        }

        Directory.CreateDirectory(data);
        if (!string.Equals(source, data, StringComparison.OrdinalIgnoreCase))
        {
            CopyTree(Path.Combine(source, "config-snapshots"), Path.Combine(data, "config-snapshots"));
            CopyTree(Path.Combine(source, "secrets"), Path.Combine(data, "secrets"));
        }

        var file = new FileGameRepository(source, new AtomicFileWriter());
        string sqlitePath = database ?? Path.Combine(data, "dominorush.db");
        IGameRepository target = store == "sqlite"
            ? new SqliteGameRepository(sqlitePath)
            : new PostgresGameRepository(database!, data);
        IBuildStore sourceBuild = new FileBuildStore(source, new AtomicFileWriter());
        IBuildStore targetBuild = store == "sqlite"
            ? new SqliteBuildStore(sqlitePath)
            : new PostgresBuildStore(database!);
        var report = await new PlayerStoreMigrator(file, target, null, sourceBuild, targetBuild).CopyAsync(CancellationToken.None);
        Console.WriteLine($"players={report.Players} runs={report.Runs} skippedRuns={report.SkippedRuns} auditFiles={report.AuditFilesCopied} auditsVerified={report.AuditsVerified} buildSessions={report.BuildSessions} buildRuns={report.BuildRuns} skippedBuildRuns={report.SkippedBuildRuns} verificationFailures={report.VerificationFailures} clean={report.Clean}");
        Console.WriteLine($"manifest={WriteManifest(data, report)}");
        return report.Clean ? 0 : 1;
    }

    private static string WriteManifest(string data, MigrationReport report)
    {
        string path = Path.Combine(data, "migration-manifest.json");
        var manifest = new
        {
            at = DateTimeOffset.UtcNow,
            clean = report.Clean,
            players = report.Players,
            runs = report.Runs,
            skippedRuns = report.SkippedRuns,
            playersWithoutDocument = report.PlayersWithoutDocument,
            verificationFailures = report.VerificationFailures,
            auditFilesCopied = report.AuditFilesCopied,
            auditsVerified = report.AuditsVerified,
            buildSessions = report.BuildSessions,
            buildRuns = report.BuildRuns,
            skippedBuildRuns = report.SkippedBuildRuns,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        return path;
    }

    private static void CopyTree(string source, string target)
    {
        if (!Directory.Exists(source) || Directory.Exists(target)) { return; }
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file);
            string destination = Path.Combine(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }
}

