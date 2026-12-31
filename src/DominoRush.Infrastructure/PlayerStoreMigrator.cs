using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

public sealed record MigrationReport(
    int Players,
    int Runs,
    int SkippedRuns,
    int PlayersWithoutDocument,
    int VerificationFailures,
    int AuditFilesCopied,
    int AuditsVerified = 0,
    int BuildSessions = 0,
    int BuildRuns = 0,
    int SkippedBuildRuns = 0)
{
    public bool Clean => VerificationFailures == 0 && PlayersWithoutDocument == 0;
}

/// <summary>
/// Copies a file data directory into a database store through the repository contract. It never deletes the
/// source, skips existing immutable runs, copies the audit ledger and the build sessions/progress/runs when build
/// stores are supplied, reloads every document and run to compare it with the source, and verifies the migrated
/// audit ledger.
/// </summary>
public sealed class PlayerStoreMigrator(
    IGameRepository source,
    IGameRepository target,
    IClock? clock = null,
    IBuildStore? sourceBuild = null,
    IBuildStore? targetBuild = null)
{
    public async Task<MigrationReport> CopyAsync(CancellationToken cancellationToken)
    {
        int players = 0;
        int runs = 0;
        int skippedRuns = 0;
        int missing = 0;
        int failures = 0;
        int auditFiles = 0;
        int auditsVerified = 0;
        int buildSessions = 0;
        int buildRuns = 0;
        int skippedBuildRuns = 0;

        var sourceLayout = source as IStorageLayout;
        var targetLayout = target as IStorageLayout;
        var verifier = targetLayout is null ? null : new AuditVerifier(target, new AuditLog(targetLayout, clock ?? new SystemClock()));
        string? pointer = await source.GetLocalPlayerIdAsync(cancellationToken);

        foreach (string playerId in await source.ListPlayerIdsAsync(cancellationToken))
        {
            var document = await source.LoadAsync(playerId, cancellationToken);
            if (document is null)
            {
                missing++;
                continue;
            }

            try
            {
                await target.SaveAsync(document, expectedRevision: null, cancellationToken);
            }
            catch (PlayerConflictException)
            {
                // A repeated migration leaves the target unchanged; the verification below still compares bytes.
            }

            players++;
            var targetDocument = await target.LoadAsync(playerId, cancellationToken);
            if (targetDocument is null || !PlayerDocumentCodec.Write(document).SequenceEqual(PlayerDocumentCodec.Write(targetDocument)))
            {
                failures++;
            }

            foreach (string runId in await source.ListRunIdsAsync(playerId, cancellationToken))
            {
                var run = await source.LoadRunAsync(playerId, runId, cancellationToken);
                if (run is null)
                {
                    continue;
                }

                try
                {
                    await target.SaveRunAsync(run, cancellationToken);
                    runs++;
                }
                catch (IOException)
                {
                    skippedRuns++;
                }

                var targetRun = await target.LoadRunAsync(playerId, runId, cancellationToken);
                if (targetRun is null || !PlayerDocumentCodec.WriteRun(run).SequenceEqual(PlayerDocumentCodec.WriteRun(targetRun)))
                {
                    failures++;
                }
            }

            if (sourceBuild is not null && targetBuild is not null)
            {
                var session = await sourceBuild.LoadSessionAsync(playerId, cancellationToken);
                if (session is not null && await targetBuild.LoadSessionAsync(playerId, cancellationToken) is null)
                {
                    await targetBuild.SaveSessionAsync(playerId, session, cancellationToken);
                    buildSessions++;
                }

                if (session is not null && !Same(session, await targetBuild.LoadSessionAsync(playerId, cancellationToken)))
                {
                    failures++;
                }

                var sourceProgress = await sourceBuild.LoadProgressAsync(playerId, cancellationToken);
                var targetProgress = await targetBuild.LoadProgressAsync(playerId, cancellationToken);
                if (Same(targetProgress, BuildProgressDocument.Initial(playerId)) && !Same(sourceProgress, targetProgress))
                {
                    await targetBuild.SaveProgressAsync(playerId, sourceProgress, cancellationToken);
                    targetProgress = await targetBuild.LoadProgressAsync(playerId, cancellationToken);
                }

                if (!Same(sourceProgress, targetProgress))
                {
                    failures++;
                }

                foreach (string runId in await sourceBuild.ListRunIdsAsync(playerId, cancellationToken))
                {
                    var buildRun = await sourceBuild.LoadRunAsync(playerId, runId, cancellationToken);
                    if (buildRun is null)
                    {
                        continue;
                    }

                    try
                    {
                        await targetBuild.SaveRunAsync(playerId, buildRun, cancellationToken);
                        buildRuns++;
                    }
                    catch (IOException)
                    {
                        skippedBuildRuns++;
                    }

                    if (!Same(buildRun, await targetBuild.LoadRunAsync(playerId, runId, cancellationToken)))
                    {
                        failures++;
                    }
                }
            }

            if (sourceLayout is not null && targetLayout is not null)
            {                string sourceAudit = AuditPath(sourceLayout, playerId);
                string targetAudit = AuditPath(targetLayout, playerId);
                if (File.Exists(sourceAudit) && !File.Exists(targetAudit))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(targetAudit)!);
                    File.Copy(sourceAudit, targetAudit);
                    auditFiles++;
                }
            }

            if (verifier is not null)
            {
                var audit = await verifier.VerifyAsync(playerId, cancellationToken);
                auditsVerified++;
                if (!audit.IsIntact)
                {
                    failures++;
                }
            }
        }

        if (pointer is not null)
        {
            await target.SetLocalPlayerIdAsync(pointer, cancellationToken);
        }

        return new MigrationReport(players, runs, skippedRuns, missing, failures, auditFiles, auditsVerified, buildSessions, buildRuns, skippedBuildRuns);
    }

    /// <summary>Compared as JSON trees: PostgreSQL's jsonb does not keep the member order.</summary>
    private static bool Same<T>(T expected, T? actual) =>
        JsonNode.DeepEquals(JsonSerializer.SerializeToNode(expected, PersistenceJson.Options), JsonSerializer.SerializeToNode(actual, PersistenceJson.Options));

    private static string AuditPath(IStorageLayout layout, string playerId) =>
        Path.Combine(Path.GetDirectoryName(layout.StatePath(playerId))!, "audit.jsonl");
}
