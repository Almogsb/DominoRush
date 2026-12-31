using System.Text.Json;
using DominoRush.Application;
using DominoRush.Infrastructure;

namespace DominoRush.Server;

/// <summary>
/// One-way migration from a file data directory into a database store. It never changes the source or overwrites a
/// target file, can run again, and refuses (non-zero exit) instead of reporting clean when something was not copied.
/// </summary>
public static class MigrationCli
{
    /// <summary>Data directories that stay files with a database store.</summary>
    private static readonly string[] FileDirectories = ["config-snapshots", "secrets", FilePlayerDirectory.DirectoryName, "analytics"];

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

        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(from));
        if (!Directory.Exists(source))
        {
            Console.Error.WriteLine($"FAIL  Source data directory not found: {source}");
            return 2;
        }

        string store = values.GetValueOrDefault("--store", "sqlite").ToLowerInvariant();
        string data = Path.TrimEndingDirectorySeparator(Path.GetFullPath(values.GetValueOrDefault("--data", source)));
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

        bool move = !string.Equals(source, data, StringComparison.OrdinalIgnoreCase);
        try
        {
            // A running server would keep writing behind the copy.
            using var sourceLock = DataDirectoryLock.Acquire(source);
            using var targetLock = move ? DataDirectoryLock.Acquire(data) : null;
            return await CopyAsync(source, data, move, store, database);
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine("FAIL  " + ex.Message);
            return 2;
        }
    }

    private static async Task<int> CopyAsync(string source, string data, bool move, string store, string? database)
    {
        var file = new FileGameRepository(source, new AtomicFileWriter());
        var problems = (await UnlistedBuildsAsync(file, source)).ToList();
        if (move)
        {
            problems.AddRange(CopyFiles(source, data));
        }

        if (problems.Count > 0)
        {
            problems.ForEach(problem => Console.Error.WriteLine("FAIL  " + problem));
            return 1;
        }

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

    /// <summary>Build data without a player document: the store migration lists players by document and would skip it.</summary>
    private static async Task<IEnumerable<string>> UnlistedBuildsAsync(FileGameRepository file, string source)
    {
        string players = Path.Combine(source, "players");
        var listed = await file.ListPlayerIdsAsync(CancellationToken.None);
        return Directory.Exists(players)
            ? Directory.GetDirectories(players)
                .Where(d => Directory.Exists(Path.Combine(d, "build")) && !listed.Contains(Path.GetFileName(d), StringComparer.Ordinal))
                .Select(d => $"{Path.GetFileName(d)} has build data but no player document; restore or remove it first.")
            : [];
    }

    /// <summary>Copies what is missing in the target and returns the files it holds with other content.</summary>
    private static List<string> CopyFiles(string source, string data)
    {
        var files = FileDirectories
            .Select(name => Path.Combine(source, name))
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            .ToList();
        string players = Path.Combine(source, "players");
        if (Directory.Exists(players))
        {
            files.AddRange(Directory.GetDirectories(players)
                .SelectMany(player => new[] { "audit.jsonl", "economy.jsonl" }.Select(ledger => Path.Combine(player, "build", ledger)))
                .Where(File.Exists));
        }

        var conflicts = new List<string>();
        foreach (string file in files)
        {
            string destination = Path.Combine(data, Path.GetRelativePath(source, file));
            if (!File.Exists(destination))
            {
                // Renamed into place, so an interrupted copy never looks like other content to the next run.
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination + AtomicFileWriter.TempSuffix, overwrite: true);
                File.Move(destination + AtomicFileWriter.TempSuffix, destination);
            }
            else if (!File.ReadAllBytes(file).AsSpan().SequenceEqual(File.ReadAllBytes(destination)))
            {
                conflicts.Add($"{destination} exists with other content; it was not overwritten.");
            }
        }

        return conflicts;
    }
}
