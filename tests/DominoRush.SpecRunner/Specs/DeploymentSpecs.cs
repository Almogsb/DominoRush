using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Server.Http;

namespace DominoRush.SpecRunner;

/// <summary>
/// Phase 6 release mechanics (docs/deployment.md, ADR-0012): the health endpoint, release packages, install, upgrade,
/// automatic and manual rollback, start and stop. The DEP specs run the real scripts with Windows PowerShell 5.1 and
/// real server processes on two free loopback ports (the second for the foreign server of DEP-04), so two runs on one PC do not collide, in temporary directories, and
/// stop everything they start.
/// </summary>
internal static class DeploymentSpecs
{
    private static readonly int[] Ports = FreePorts(2);
    private static int Port => Ports[0];
    private static int ForeignPort => Ports[1];

    private static readonly string[] SecurityHeaderNames =
    [
        "Content-Security-Policy", "X-Content-Type-Options", "X-Frame-Options", "Referrer-Policy",
        "Cross-Origin-Opener-Policy", "Cross-Origin-Resource-Policy", "Permissions-Policy", "X-Correlation-Id",
    ];

    private static readonly string[] PackageScripts =
    [
        "backup-data.ps1", "install-autostart.ps1", "install-release.ps1", "release-common.ps1", "release-launch.ps1",
        "restore-data.ps1", "rollback-release.ps1", "start-release.ps1", "stop-release.ps1", "uninstall-autostart.ps1",
        "verify-signatures.ps1",
    ];

    [Spec("API-10", "GET /api/v1/health in every host mode: status, build version, active config version and start time only, no-store and the security headers; any other method 405 with Allow: GET")]
    public static async Task HealthCheck()
    {
        string props = File.ReadAllText(Path.Combine(RepoPaths.Root, "Directory.Build.props"));
        string productVersion = Regex.Match(props, "<Version>\\s*([^<\\s]+)\\s*</Version>").Groups[1].Value;
        Check.Equal(productVersion, ServerInfo.Version, "the server reports the <Version> of Directory.Build.props, the single source of the product version");
        Check.Equal(productVersion, typeof(ServerInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion, "informational version without a source revision suffix");

        foreach (var (mode, devAdmin, devMode, configVersion) in new[] { ("normal", false, false, "v1"), ("dev admin", true, false, "v1"), ("dev sandbox", false, true, "dev") })
        {
            using var world = TestWorld.Create(start: false);
            await using var server = await TestServer.StartAsync(world, devAdmin, devMode);
            world.Clock.Advance(TimeSpan.FromMinutes(7));
            var response = await server.Client.GetAsync("/api/v1/health");
            string body = await response.Content.ReadAsStringAsync();
            Check.Equal(200, (int)response.StatusCode, $"{mode}: status {body}");
            var health = JsonNode.Parse(body)!.AsObject();
            Check.Equal("status,version,configVersion,startedAt", string.Join(",", health.Select(p => p.Key)), $"{mode}: exactly these fields, so no player data");
            Check.Equal("ok", health["status"]!.GetValue<string>(), $"{mode}: status");
            Check.Equal(productVersion, health["version"]!.GetValue<string>(), $"{mode}: version");
            Check.Equal(configVersion, health["configVersion"]!.GetValue<string>(), $"{mode}: active config version");
            var startedAt = DateTimeOffset.Parse(health["startedAt"]!.GetValue<string>(), CultureInfo.InvariantCulture);
            Check.Equal(TestWorld.Epoch, startedAt, $"{mode}: the start time from the server clock, not the time of the request");
            Check.Equal(TimeSpan.Zero, startedAt.Offset, $"{mode}: start time in UTC");
            var headers = Headers.Of(response);
            ExpectSecurityHeaders(headers, $"{mode}: GET");

            foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete, HttpMethod.Patch, HttpMethod.Head })
            {
                var other = await server.Client.SendAsync(new HttpRequestMessage(method, "/api/v1/health"));
                Check.Equal(405, (int)other.StatusCode, $"{mode}: {method}");
                Check.Equal("GET", string.Join(", ", other.Content.Headers.Allow), $"{mode}: {method} Allow");
                ExpectSecurityHeaders(Headers.Of(other), $"{mode}: {method}");
            }
        }
    }

    [Spec("DEP-01", "package-release.ps1 packages a built server: the manifest lists exactly every file with size and SHA-256, the zip holds the same bytes, installed configs without config/dev, the client without wwwroot/dev, the release scripts, the binary's version and data formats; install-release.ps1 refuses changed, extra, missing, unsafe or unreadable packages and a wrong manifest hash before writing anything")]
    public static void PackageAndRefusals()
    {
        // The real publish of DEP-06 runs in the background meanwhile; the specs before it do not need it.
        ReleaseFixture.StartPublish();
        var package = ReleaseFixture.Prebuilt;
        Check.Equal(ServerInfo.Version, package.Version, "the prebuilt package has the version of the server build");
        var manifest = VerifyPackage(package, "prebuilt app directory");
        var app = manifest.Files.Keys.Where(p => p.StartsWith("app/", StringComparison.Ordinal)).Select(p => p[4..]).Order(StringComparer.Ordinal);
        Check.Equal(string.Join(",", ServerBuildFiles()), string.Join(",", app), "app/ holds the server build without the apphost and static web asset manifests");

        string scratch = ReleaseFixture.Scratch("refusals");
        string zip = package.Zip;
        var refusals = new (string What, string Package, string[] Extra, string Reason)[]
        {
            ("a changed file", ZipVariant(zip, scratch, "changed", z => FlipByte(z, "wwwroot/js/api.js")), [], "SHA-256 differs: wwwroot/js/api.js"),
            ("an extra file", ZipVariant(zip, scratch, "extra", z => Write(z.CreateEntry("app/extra.dll"), [1, 2, 3])), [], "not in the manifest: app/extra.dll"),
            ("a missing file", ZipVariant(zip, scratch, "missing", z => z.GetEntry("config/game-config.v1.json")!.Delete()), [], "missing config/game-config.v1.json"),
            ("an unsafe path", ZipVariant(zip, scratch, "unsafe", z => Rename(z, "app/DominoRush.Domain.pdb", "../DominoRush.Domain.pdb")), [], "unsafe"),
            ("a wrong expected manifest hash", zip, ["-ExpectedManifestSha256", new string('0', 64)], $"its manifest SHA-256 is {package.ManifestSha256}"),
            ("a file that is not a zip", TextFile(scratch, "not-a-zip.zip", "PK? no"), [], "not a readable zip archive"),
            ("a folder without its files", ManifestOnlyFolder(package, scratch), [], "missing app/DominoRush.Server.dll"),
        };
        foreach (var (what, candidate, extra, reason) in refusals)
        {
            using var deployment = new Deployment(Port);
            var run = deployment.Install(candidate, extra);
            ExpectFailure(run, reason, what);
            Check.True(run.Output.Contains("package refused", StringComparison.Ordinal), $"{what}: refused as a package: {run.Output}");
            deployment.ExpectNothingInstalled(what);
        }
    }

    [Spec("DEP-02", "First install from the zip with the expected manifest hash: healthy on the package version, PID file, logs and history, play over HTTP; stop and start are idempotent; a changed installed file refuses the start")]
    public static async Task FreshInstall()
    {
        var package = ReleaseFixture.Prebuilt;
        await using var deployment = new Deployment(Port);
        ExpectSuccess(deployment.Install(package.Zip, "-ExpectedManifestSha256", package.ManifestSha256), "first install");
        Check.Equal(package.Version, (await deployment.HealthAsync())["version"]!.GetValue<string>(), "health reports the package version");

        var state = deployment.State();
        Check.Equal(package.Version, state["current"]?.GetValue<string>(), "current version");
        Check.True(state["previous"] is null, "no previous version after the first install");
        Check.Equal(Port, state["port"]!.GetValue<int>(), "port");
        Check.Equal(deployment.Data, state["dataDirectory"]!.GetValue<string>(), "default data directory");
        var backup = BackupManifest(state["preUpgradeBackup"]!.GetValue<string>());
        Check.Equal(0, backup["files"]!.AsArray().Count, "the first install backs up the empty data directory");
        var history = state["history"]!.AsArray();
        Check.Equal("install|ok", $"{history[^1]!["action"]}|{history[^1]!["result"]}", "history");

        var record = deployment.Record() ?? throw new SpecFailedException("no PID file after the install");
        string app = Path.Combine(deployment.Root, "versions", package.Version, "app", "DominoRush.Server.dll");
        Check.Equal(app, record["app"]!.GetValue<string>(), "the PID file names the installed server");
        using (var process = Process.GetProcessById(record["pid"]!.GetValue<int>()))
        {
            Check.Equal(DateTimeOffset.Parse(record["processStartedAt"]!.GetValue<string>(), CultureInfo.InvariantCulture).UtcDateTime, process.StartTime.ToUniversalTime(), "the PID file records the process start time");
        }

        string outLog = record["outLog"]!.GetValue<string>();
        var logDeadline = DateTime.UtcNow.AddSeconds(5);
        string logText = SharedRead(outLog);
        while (!logText.Contains("Now listening on", StringComparison.Ordinal) && DateTime.UtcNow < logDeadline)
        {
            await Task.Delay(50);
            logText = SharedRead(outLog);
        }
        Check.True(logText.Contains("Now listening on", StringComparison.Ordinal), "the server output is logged; log: " + logText);
        Check.True(File.ReadAllText(Path.Combine(deployment.Root, "logs", "deploy.log")).Contains("install", StringComparison.Ordinal), "deploy.log records the install");
        Check.Empty(PackageProblems(Path.Combine(deployment.Root, "versions", package.Version)), "the installed version matches its manifest");

        var boot = await deployment.BootstrapAsync();
        Check.Equal(6L, await deployment.PlaceAsync(5), "five PLACEs over HTTP");
        var topple = await deployment.ToppleAsync();
        Check.Equal(7L, topple["revision"]!.GetValue<long>(), "TOPPLE over HTTP");

        // A random hand of utility stones (Bomb, Shield, Key) rightly pays nothing, so the ledger says what is due.
        var paid = Amounts(topple["ledgerSummary"]!["totals"]!);
        var before = Amounts(boot["wallet"]!);
        foreach (var (type, amount) in Amounts((await deployment.BootstrapAsync())["wallet"]!))
        {
            Check.Equal(before.GetValueOrDefault(type) + paid.GetValueOrDefault(type), amount, $"the TOPPLE granted exactly its {type}");
        }

        Check.Equal(topple["outcomeHash"]!.GetValue<string>(), (await deployment.GetJsonAsync("/api/v1/topples/" + topple["runId"]!.GetValue<string>()))["outcomeHash"]!.GetValue<string>(), "replay");

        int pid = record["pid"]!.GetValue<int>();
        ExpectSuccess(deployment.Stop(), "stop");
        Check.True(ProcessExited(pid), "the server process is gone");
        Check.True(deployment.Record() is null, "the PID file is removed");
        var again = deployment.Stop();
        ExpectSuccess(again, "stop when stopped");
        Check.True(again.Output.Contains("Nothing to stop", StringComparison.Ordinal), "stop is idempotent: " + again.Output);

        string index = Path.Combine(deployment.Root, "versions", package.Version, "wwwroot", "index.html");
        byte[] original = File.ReadAllBytes(index);
        File.WriteAllBytes(index, [.. original, .. "<!-- changed -->"u8]);
        ExpectFailure(deployment.Start(), "does not match its release manifest", "start of a changed installation");
        Check.True(deployment.Record() is null, "nothing was started");
        File.WriteAllBytes(index, original);

        ExpectSuccess(deployment.Start(), "start");
        Check.Equal(package.Version, (await deployment.HealthAsync())["version"]!.GetValue<string>(), "health after the start");
        Check.Equal(7L, (await deployment.BootstrapAsync())["revision"]!.GetValue<long>(), "the data survived stop and start");
        var running = deployment.Start();
        ExpectSuccess(running, "start when running");
        Check.True(running.Output.Contains("already running", StringComparison.Ordinal), "start is idempotent: " + running.Output);
    }

    [Spec("DEP-03", "A failed health check rolls the install back: the previous version runs again; data the failed version did not touch is kept byte for byte, data it wrote is restored from the pre-upgrade backup and kept aside")]
    public static async Task AutomaticRollback()
    {
        await ExpectStalledHealthAnswerIsRetriedAsync();

        var package = ReleaseFixture.Prebuilt;
        var broken = ReleaseFixture.Broken;
        await using var deployment = new Deployment(Port);
        ExpectSuccess(deployment.Install(package.Zip), "install");
        Check.Equal(4L, await deployment.PlaceAsync(3), "three PLACEs");
        string data = DataSnapshot(deployment.Data);

        var failed = deployment.Install(broken.Zip);
        ExpectFailure(failed, $"the server reports version '{package.Version}' instead of '{broken.Version}'", "health check of the broken version");
        Check.True(failed.Output.Contains($"was not changed by {broken.Version} and was kept", StringComparison.Ordinal), "unchanged data is kept: " + failed.Output);
        await ExpectRolledBack(deployment, package.Version, "unchanged data");
        Check.Equal(data, DataSnapshot(deployment.Data), "the data is byte-identical");
        Check.Empty(Directory.GetDirectories(deployment.Root, "data.before-restore-*"), "nothing was restored");

        // The broken version now writes to the data before its health check: it adopts the stored player and writes
        // the missing player pointer again (BAK-03). That data goes back to the pre-upgrade backup.
        File.Delete(Path.Combine(deployment.Data, "local-player.json"));
        var restored = deployment.Install(broken.Zip);
        ExpectFailure(restored, "and was restored from", "a failed version that changed the data");
        Check.True(restored.Output.Contains("data: added local-player.json", StringComparison.Ordinal), "the change is named: " + restored.Output);
        Check.True(restored.Output.Contains("already installed", StringComparison.Ordinal), "the installed copy of the broken version is reused: " + restored.Output);
        await ExpectRolledBack(deployment, package.Version, "changed data");
        string aside = Directory.GetDirectories(deployment.Root, "data.before-restore-*").Single();
        Check.True(File.Exists(Path.Combine(aside, "local-player.json")), "what the failed version wrote is kept aside");
        Check.Equal(4L, (await deployment.BootstrapAsync())["revision"]!.GetValue<long>(), "the same player with the same progress");
    }

    [Spec("DEP-04", "stop-release.ps1 and start-release.ps1 never stop or start over a process that is not this deployment's server (another program, another deployment's server, a server outside the deployment root); PID files of exited processes are removed")]
    public static async Task ForeignProcesses()
    {
        using var dummy = ChildProcess.Start(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n", "120", "127.0.0.1");
        string foreignData = ReleaseFixture.Scratch("foreign-data");
        string foreignApp = Path.Combine(ReleaseFixture.ServerBuildDirectory, "DominoRush.Server.dll");
        using var foreign = ChildProcess.Start(
            ReleaseFixture.Dotnet,
            foreignApp, "--port", ForeignPort.ToString(CultureInfo.InvariantCulture), "--data", foreignData, "--config", RepoPaths.ConfigDirectory, "--webroot", RepoPaths.WebRoot);
        using var probe = Deployment.Client(ForeignPort);
        await WaitUntilHealthyAsync(probe, foreign, "the foreign server");

        await using var deployment = new Deployment(Port);
        Directory.CreateDirectory(deployment.Root);
        string ownApp = Path.Combine(deployment.Root, "versions", "9.9.9", "app", "DominoRush.Server.dll");
        foreach (var (what, process, app) in new[]
        {
            ("another program", dummy.Process, ownApp),
            ("another deployment's server", foreign.Process, ownApp),
            ("a server outside the deployment root", foreign.Process, foreignApp),
        })
        {
            deployment.WriteRecord(process.Id, process.StartTime, app);
            ExpectFailure(deployment.Stop(), $"refusing to stop PID {process.Id}", $"stop: {what}");
            Check.False(process.HasExited, $"{what}: the process still runs");
            Check.True(deployment.Record() is not null, $"{what}: the PID file is kept for the operator");
        }

        ExpectFailure(deployment.Start(), "refusing to start", "start with a foreign PID file");
        Check.Equal(200, (int)(await probe.GetAsync("/api/v1/health")).StatusCode, "the foreign server still answers");

        deployment.WriteRecord(dummy.Process.Id, dummy.Process.StartTime.AddSeconds(-30), ownApp);
        var reused = deployment.Stop();
        ExpectSuccess(reused, "a PID file whose PID now belongs to another process");
        Check.True(reused.Output.Contains("stale PID file removed", StringComparison.Ordinal), "stale: " + reused.Output);
        Check.False(dummy.Process.HasExited, "the process with the reused PID still runs");
        Check.True(deployment.Record() is null, "the stale PID file is removed");

        using (var exited = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c exit 0") { UseShellExecute = false, CreateNoWindow = true })!)
        {
            await exited.WaitForExitAsync();
            deployment.WriteRecord(exited.Id, exited.StartTime, ownApp);
        }

        var gone = deployment.Stop();
        ExpectSuccess(gone, "a PID file of an exited process");
        Check.True(gone.Output.Contains("stale PID file removed", StringComparison.Ordinal), "exited: " + gone.Output);
    }

    [Spec("DEP-05", "Upgrade keeps the player data behind a quiescent pre-upgrade backup; a rollback without -RestoreData keeps the progress; onto player files the newer build migrated it is refused with the -RestoreData explanation; -RestoreData restores the backup and keeps the replaced data")]
    public static async Task UpgradeAndRollback()
    {
        var older = ReleaseFixture.Prebuilt;
        var newer = (await ReleaseFixture.Published).Package;
        await using var deployment = new Deployment(Port);
        ExpectSuccess(deployment.Install(older.Zip), "install");
        Check.Equal(4L, await deployment.PlaceAsync(3), "three PLACEs");
        string stones = StoneIds(await deployment.BootstrapAsync());

        ExpectSuccess(deployment.Install(newer.Folder), "upgrade from the unpacked package folder");
        Check.Equal(newer.Version, (await deployment.HealthAsync())["version"]!.GetValue<string>(), "the newer version runs");
        var boot = await deployment.BootstrapAsync();
        Check.Equal(4L, boot["revision"]!.GetValue<long>(), "the upgrade keeps the revision");
        Check.Equal(stones, StoneIds(boot), "the upgrade keeps the active sequence");
        var state = deployment.State();
        Check.Equal($"{newer.Version}|{older.Version}", $"{state["current"]}|{state["previous"]}", "current and previous");
        string backupPath = state["preUpgradeBackup"]!.GetValue<string>();
        Check.True(Path.GetFileName(backupPath).StartsWith($"pre-{newer.Version}-", StringComparison.Ordinal), "backup name: " + backupPath);
        var backup = BackupManifest(backupPath);
        Check.False(backup["serverRunning"]!.GetValue<bool>(), "the backup was taken with the server stopped");
        Check.Equal(DataSnapshot(deployment.Data), BackupSnapshot(backup), "the pre-upgrade backup is exactly the data the older version left");

        Check.Equal(5L, await deployment.PlaceAsync(1), "progress with the newer version");
        var keep = deployment.Rollback();
        ExpectSuccess(keep, "rollback without -RestoreData");
        Check.True(keep.Output.Contains("is kept, with the progress made with", StringComparison.Ordinal), "the output says the progress is kept: " + keep.Output);
        Check.Equal(older.Version, (await deployment.HealthAsync())["version"]!.GetValue<string>(), "the older version runs again");
        Check.Equal(5L, (await deployment.BootstrapAsync())["revision"]!.GetValue<long>(), "with the progress");
        state = deployment.State();
        Check.True(state["previous"] is null, "one rollback per install");

        var forward = deployment.Install(newer.Zip);
        ExpectSuccess(forward, "install again (roll forward)");
        Check.True(forward.Output.Contains("already installed", StringComparison.Ordinal), "the installed copy is reused: " + forward.Output);
        Check.Equal(7L, await deployment.PlaceAsync(2), "progress after rolling forward");
        ExpectSuccess(deployment.Stop(), "stop");

        // The newer build's one-way migration, as a later build would write it: a player schema the older build refuses.
        string statePath = Directory.GetFiles(Path.Combine(deployment.Data, "players"), "state.json", SearchOption.AllDirectories).Single();
        int migrated = PlayerDocument.CurrentSchemaVersion + 1;
        File.WriteAllText(statePath, Regex.Replace(File.ReadAllText(statePath), "\"schemaVersion\"\\s*:\\s*\\d+", $"\"schemaVersion\": {migrated}"));
        string beforeRefusal = DataSnapshot(deployment.Data);
        var refused = deployment.Rollback();
        ExpectFailure(refused, "restoring the data is required", "rollback onto migrated player files");
        Check.True(refused.Output.Contains("Rerun with -RestoreData", StringComparison.Ordinal) && refused.Output.Contains($"player schema {migrated}", StringComparison.Ordinal), "the output explains why and what to do: " + refused.Output);
        Check.Equal(DataSnapshot(deployment.Data), beforeRefusal, "the refused rollback changed no data");
        state = deployment.State();
        Check.Equal($"{newer.Version}|{older.Version}", $"{state["current"]}|{state["previous"]}", "the refused rollback switched nothing");

        var restore = deployment.Rollback(restoreData: true);
        ExpectSuccess(restore, "rollback -RestoreData");
        Check.Equal(older.Version, (await deployment.HealthAsync())["version"]!.GetValue<string>(), "the older version runs on the restored data");
        Check.Equal(5L, (await deployment.BootstrapAsync())["revision"]!.GetValue<long>(), "the data of the second pre-upgrade backup");
        string aside = Directory.GetDirectories(deployment.Root, "data.before-restore-*").Single();
        string keptState = Directory.GetFiles(Path.Combine(aside, "players"), "state.json", SearchOption.AllDirectories).Single();
        Check.True(File.ReadAllText(keptState).Contains($"\"schemaVersion\": {migrated}", StringComparison.Ordinal), "the migrated data is kept aside, not deleted");
    }

    [Spec("DEP-06", "A real offline dotnet publish (package-release.ps1 -Version): build output only under the output's .artifacts, nothing written in the projects' bin or obj, no apphost, the binary reports the package version, manifest and zip complete")]
    public static async Task RealPublish()
    {
        var published = await ReleaseFixture.Published;
        var package = published.Package;
        Check.True(published.Output.Contains("Publishing DominoRush.Server " + package.Version, StringComparison.Ordinal), "dotnet publish ran: " + published.Output);
        Check.Equal(published.BuildOutputBefore, published.BuildOutputAfter, "nothing under src\\*\\bin or obj changed");
        Check.True(Directory.Exists(Path.Combine(Path.GetDirectoryName(package.Folder)!, ".artifacts", "publish", "DominoRush.Server")), "the publish output is under <Output>\\.artifacts");
        VerifyPackage(package, "dotnet publish -c Release");
        var identity = JsonNode.Parse(ChildProcess.RunToEnd(ReleaseFixture.Dotnet, Path.Combine(package.Folder, "app", "DominoRush.Server.dll"), "--version"))!;
        Check.Equal(package.Version, identity["version"]!.GetValue<string>(), "the published binary reports the package version");
        Measurements.Record("DEP-06", string.Create(CultureInfo.InvariantCulture, $"package-release.ps1 with dotnet publish: {published.Seconds:F1} s in the background (version {package.Version}, {package.FileCount} files)"));
    }

    [Spec("DEP-07", "install-release.ps1 -ExpectedPublisherThumbprint refuses a package signed by another publisher or an unsigned package before anything is written, and installs the expected publisher's package")]
    public static async Task PublisherVerification()
    {
        X509Certificate2? publisher = null;
        X509Certificate2? impostor = null;
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        try
        {
            store.Open(OpenFlags.ReadWrite);
            publisher = CreateSigningCertificate("DominoRush Spec Publisher");
            impostor = CreateSigningCertificate("DominoRush Spec Impostor");
            store.Add(publisher);
            store.Add(impostor);

            string scratch = ReleaseFixture.Scratch("publisher");
            var (code, output) = Scripts.Run(
                "package-release.ps1",
                "-AppDirectory", ReleaseFixture.ServerBuildDirectory,
                "-Output", Path.Combine(scratch, "signed"),
                "-SignThumbprint", publisher.Thumbprint);
            Check.Equal(0, code, "signed package: " + output);
            string zip = Scripts.Value(output, "Package zip");
            string version = Scripts.Value(output, "Version");

            await using var foreign = new Deployment(Port);
            ExpectFailure(
                foreign.Install(zip, "-ExpectedPublisherThumbprint", impostor.Thumbprint),
                "not signed by the expected publisher",
                "another publisher's signature");
            foreign.ExpectNothingInstalled("another publisher's signature");

            await using var unsigned = new Deployment(Port);
            ExpectFailure(
                unsigned.Install(ReleaseFixture.Prebuilt.Zip, "-ExpectedPublisherThumbprint", publisher.Thumbprint),
                "not signed by the expected publisher",
                "an unsigned package");
            unsigned.ExpectNothingInstalled("an unsigned package");

            await using var accepted = new Deployment(Port);
            ExpectSuccess(accepted.Install(zip, "-ExpectedPublisherThumbprint", publisher.Thumbprint), "the expected publisher");
            Check.Equal(version, (await accepted.HealthAsync())["version"]!.GetValue<string>(), "health reports the installed version");
            ExpectSuccess(accepted.Stop(), "stop");
        }
        finally
        {
            foreach (var certificate in new[] { publisher, impostor })
            {
                if (certificate is null)
                {
                    continue;
                }

                try { store.Remove(certificate); } catch (CryptographicException) { }
            }
        }
    }

    private static X509Certificate2 CreateSigningCertificate(string subject)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=" + subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: false));
        var usages = new OidCollection { new Oid("1.3.6.1.5.5.7.3.3") };
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(usages, critical: false));
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx, "spec"), "spec", X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.UserKeySet);
    }

    private static PackageManifest VerifyPackage(ReleasePackage package, string source)
    {
        var manifestNode = JsonNode.Parse(File.ReadAllText(Path.Combine(package.Folder, "release-manifest.json")))!.AsObject();
        Check.Equal(1, manifestNode["format"]!.GetValue<int>(), "manifest format");
        Check.Equal("DominoRush", manifestNode["product"]!.GetValue<string>(), "product");
        Check.Equal(package.Version, manifestNode["version"]!.GetValue<string>(), "version");
        Check.Equal(source, manifestNode["source"]!.GetValue<string>(), "source");
        Check.Equal("app/DominoRush.Server.dll", manifestNode["entryPoint"]!.GetValue<string>(), "entry point");
        string sdk = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "global.json")))!["sdk"]!["version"]!.GetValue<string>();
        Check.Equal(sdk, manifestNode["sdkVersion"]!.GetValue<string>(), "the pinned SDK built it");
        var created = DateTimeOffset.Parse(manifestNode["createdAt"]!.GetValue<string>(), CultureInfo.InvariantCulture);
        Check.True(created.Offset == TimeSpan.Zero && Math.Abs((DateTimeOffset.UtcNow - created).TotalHours) < 2, "created now, in UTC: " + created);
        Check.Equal($"{PlayerDocument.CurrentSchemaVersion}|{ToppleRun.CurrentSchemaVersion}", $"{manifestNode["dataFormats"]!["playerSchemaVersion"]}|{manifestNode["dataFormats"]!["runSchemaVersion"]}", "data formats of the build");
        Check.True(manifestNode["runtimeFrameworks"]!.AsArray().Any(f => f!["name"]!.GetValue<string>() == "Microsoft.AspNetCore.App"), "runtime frameworks");

        var manifest = new PackageManifest(manifestNode["files"]!.AsArray().Select(f => f!).ToDictionary(f => f["path"]!.GetValue<string>(), f => (f["bytes"]!.GetValue<long>(), f["sha256"]!.GetValue<string>()), StringComparer.Ordinal));
        var onDisk = Directory.GetFiles(package.Folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(package.Folder, f).Replace('\\', '/'))
            .Where(p => p != "release-manifest.json")
            .Order(StringComparer.Ordinal)
            .ToList();
        Check.Equal(string.Join(",", onDisk), string.Join(",", manifest.Files.Keys.Order(StringComparer.Ordinal)), "the manifest lists exactly the package's files");
        Check.Equal(package.FileCount, onDisk.Count, "file count");
        Check.Empty(PackageProblems(package.Folder), "every size and SHA-256");
        Check.Equal(Sha256(Path.Combine(package.Folder, "release-manifest.json")), package.ManifestSha256, "the printed manifest SHA-256");

        string[] topLevel = [.. onDisk.Select(p => p.Split('/')[0]).Distinct().Order(StringComparer.Ordinal)];
        Check.Equal("THIRD_PARTY_NOTICES.md,app,config,deployment.md,scripts,wwwroot", string.Join(",", topLevel), "package layout");
        var configs = onDisk.Where(p => p.StartsWith("config/", StringComparison.Ordinal)).Select(p => p[7..]).ToList();
        var installedConfigs = Directory.GetFiles(RepoPaths.ConfigDirectory, "game-config.*.json").Select(Path.GetFileName)
            .Concat(Directory.Exists(Path.Combine(RepoPaths.ConfigDirectory, "seasons"))
                ? Directory.GetFiles(Path.Combine(RepoPaths.ConfigDirectory, "seasons"), "*.json").Select(f => "seasons/" + Path.GetFileName(f))
                : [])
            .Concat(Directory.Exists(Path.Combine(RepoPaths.ConfigDirectory, "build", "levels"))
                ? Directory.GetFiles(Path.Combine(RepoPaths.ConfigDirectory, "build", "levels"), "*.json").Select(f => "build/levels/" + Path.GetFileName(f))
                : [])
            .Concat(File.Exists(Path.Combine(RepoPaths.ConfigDirectory, "build", "rewards.json"))
                ? ["build/rewards.json"]
                : [])
            .Order(StringComparer.Ordinal).ToList();
        Check.Equal(string.Join(",", installedConfigs), string.Join(",", configs.Order(StringComparer.Ordinal)), "the installed configs, the schema, the season, level and reward files, never config/dev");
        var web = onDisk.Where(p => p.StartsWith("wwwroot/", StringComparison.Ordinal)).Select(p => p[8..]).Order(StringComparer.Ordinal).ToList();
        var client = Directory.GetFiles(RepoPaths.WebRoot, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(RepoPaths.WebRoot, f).Replace('\\', '/'))
            .Where(p => !p.StartsWith("dev/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
        Check.Equal(string.Join(",", client), string.Join(",", web), "the web client without wwwroot/dev");
        foreach (string file in web)
        {
            Check.Equal(Sha256(Path.Combine(RepoPaths.WebRoot, file)), manifest.Files["wwwroot/" + file].Sha256, $"wwwroot/{file} is the repository's file");
        }

        var scripts = onDisk.Where(p => p.StartsWith("scripts/", StringComparison.Ordinal)).Select(p => p[8..]).Order(StringComparer.Ordinal).ToList();
        Check.Equal(string.Join(",", PackageScripts), string.Join(",", scripts), "the release scripts");
        foreach (string script in scripts)
        {
            Check.Equal(Sha256(Path.Combine(RepoPaths.Root, "scripts", script)), manifest.Files["scripts/" + script].Sha256, $"scripts/{script} is the repository's script");
        }

        Check.True(manifest.Files.ContainsKey("app/DominoRush.Server.dll"), "the server");
        Check.False(manifest.Files.Keys.Any(p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || p.EndsWith("web.config", StringComparison.OrdinalIgnoreCase) || p.Contains(".staticwebassets.", StringComparison.OrdinalIgnoreCase)), "no apphost, web.config or static web asset manifest");

        using var archive = ZipFile.OpenRead(package.Zip);
        var entries = archive.Entries.ToDictionary(e => e.FullName, StringComparer.Ordinal);
        Check.Equal(string.Join(",", manifest.Files.Keys.Append("release-manifest.json").Order(StringComparer.Ordinal)), string.Join(",", entries.Keys.Order(StringComparer.Ordinal)), "the zip holds exactly the package files, with forward slashes");
        foreach (var (path, entry) in entries)
        {
            using var stream = entry.Open();
            Check.Equal(Sha256(Path.Combine(package.Folder, path.Replace('/', '\\'))), Convert.ToHexStringLower(SHA256.HashData(stream)), $"zip entry {path}");
        }

        return manifest;
    }

    private static List<string> ServerBuildFiles()
    {
        string root = ReleaseFixture.ServerBuildDirectory;
        var files = Directory.GetFiles(root)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(n => !n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !n.Contains(".staticwebassets.", StringComparison.OrdinalIgnoreCase))
            .ToList();
        // Microsoft.Data.Sqlite ships its Windows native library under runtimes\\.
        string native = Path.Combine(root, "runtimes", "win-x64", "native", "e_sqlite3.dll");
        if (File.Exists(native))
        {
            files.Add("runtimes/win-x64/native/e_sqlite3.dll");
        }

        files.Sort(StringComparer.Ordinal);
        return files;
    }

    /// <summary>A busy machine can stall the first health answer half-way: that is "not healthy yet", never an aborted install.</summary>
    private static async Task ExpectStalledHealthAnswerIsRetriedAsync()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var accepted = listener.AcceptTcpClientAsync();
        string common = Path.Combine(RepoPaths.Root, "scripts", "release-common.ps1");
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var probe = ChildProcess.Start(
            Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
            $"$ErrorActionPreference = 'Stop'; . '{common}'; 'reachable=' + (Get-ServerHealth {port} 1500).Reachable");
        using var client = await accepted.WaitAsync(TimeSpan.FromSeconds(60));
        await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 100\r\n\r\n{"));
        var (_, output) = await probe.WaitAsync(TimeSpan.FromSeconds(60));
        Check.True(output.Contains("reachable=False", StringComparison.Ordinal), "a stalled health answer is retried: " + output);
    }

    private static async Task ExpectRolledBack(Deployment deployment, string version, string what)
    {
        Check.Equal(version, (await deployment.HealthAsync())["version"]!.GetValue<string>(), $"{what}: the previous version runs again");
        var state = deployment.State();
        Check.Equal(version, state["current"]?.GetValue<string>(), $"{what}: current is switched back");
        Check.True(state["previous"] is null, $"{what}: previous is unchanged");
        var history = state["history"]!.AsArray();
        Check.Equal("rolled back", history[^1]!["result"]!.GetValue<string>(), $"{what}: history");
    }

    public static void ExpectSuccess((int Code, string Output) run, string what)
    {
        Check.Equal(0, run.Code, $"{what}: exit code ({run.Output})");
        Check.True(run.Output.Contains("PASS", StringComparison.Ordinal), $"{what}: PASS line: {run.Output}");
    }

    public static void ExpectFailure((int Code, string Output) run, string reason, string what)
    {
        Check.NotEqual(0, run.Code, $"{what}: exit code ({run.Output})");
        Check.True(run.Output.Contains("FAIL", StringComparison.Ordinal) && run.Output.Contains(reason, StringComparison.Ordinal), $"{what}: the reason '{reason}' is given: {run.Output}");
    }

    private static void ExpectSecurityHeaders(Dictionary<string, string> headers, string what)
    {
        foreach (string name in SecurityHeaderNames)
        {
            Check.True(headers.ContainsKey(name), $"{what}: missing {name}");
        }

        Check.Equal("no-store", headers.GetValueOrDefault("Cache-Control"), $"{what}: no-store");
        Check.False(headers.ContainsKey("Server"), $"{what}: Server header");
        Check.False(headers.Keys.Any(k => k.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase)), $"{what}: CORS header");
    }

    private static List<string> PackageProblems(string folder)
    {
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "release-manifest.json")))!["files"]!.AsArray().Select(f => f!);
        var problems = new List<string>();
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest)
        {
            string path = file["path"]!.GetValue<string>();
            listed.Add(path);
            string full = Path.Combine(folder, path.Replace('/', '\\'));
            if (!File.Exists(full) || new FileInfo(full).Length != file["bytes"]!.GetValue<long>() || Sha256(full) != file["sha256"]!.GetValue<string>())
            {
                problems.Add(path);
            }
        }

        problems.AddRange(Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/'))
            .Where(p => p != "release-manifest.json" && !listed.Contains(p)));
        return problems;
    }

    private static JsonObject BackupManifest(string backup)
    {
        Check.True(Directory.Exists(backup), "backup directory " + backup);
        return JsonNode.Parse(File.ReadAllText(Path.Combine(backup, "backup-manifest.json")))!.AsObject();
    }

    private static string BackupSnapshot(JsonObject backup) =>
        string.Join("\n", backup["files"]!.AsArray()
            .Select(f => f!["path"]!.GetValue<string>() + " " + f!["sha256"]!.GetValue<string>())
            .Order(StringComparer.Ordinal));

    /// <summary>Every data file but the server lock and temporary files, with its SHA-256, as the backup lists them.</summary>
    private static string DataSnapshot(string directory) =>
        string.Join("\n", Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
            .Where(f => !string.Equals(Path.GetFileName(f), ".server.lock", StringComparison.Ordinal) && !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(directory, f).Replace('\\', '/') + " " + Sha256(f))
            .Order(StringComparer.Ordinal));

    private static int[] FreePorts(int count)
    {
        var listeners = Enumerable.Range(0, count).Select(_ => new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0)).ToList();
        listeners.ForEach(l => l.Start());
        int[] ports = [.. listeners.Select(l => ((System.Net.IPEndPoint)l.LocalEndpoint).Port)];
        listeners.ForEach(l => l.Stop());
        return ports;
    }

    private static Dictionary<string, long> Amounts(JsonNode rewards) => rewards.AsArray().ToDictionary(r => r!["rewardType"]!.GetValue<string>(), r => r!["amount"]!.GetValue<long>());

    private static string StoneIds(JsonObject bootstrap) =>
        string.Join(",", bootstrap["activeSequence"]!["stones"]!.AsArray().Select(s => s!["instanceId"]!.GetValue<string>()));

    private static bool ProcessExited(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return process.HasExited;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    private static async Task WaitUntilHealthyAsync(HttpClient client, ChildProcess process, string what)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            Check.False(process.Process.HasExited, $"{what} exited: {process.Output}");
            try
            {
                if ((await client.GetAsync("/api/v1/health")).IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }

            await Task.Delay(100);
        }

        throw new SpecFailedException($"{what} did not answer within 30 s: {process.Output}");
    }

    private static string ZipVariant(string source, string directory, string name, Action<ZipArchive> change)
    {
        string target = Path.Combine(directory, name + ".zip");
        File.Copy(source, target);
        using (var archive = ZipFile.Open(target, ZipArchiveMode.Update))
        {
            change(archive);
        }

        return target;
    }

    private static void FlipByte(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name)!;
        byte[] bytes = Read(entry);
        bytes[bytes.Length / 2] ^= 0x20;
        entry.Delete();
        Write(archive.CreateEntry(name), bytes);
    }

    private static void Rename(ZipArchive archive, string from, string to)
    {
        var entry = archive.GetEntry(from)!;
        byte[] bytes = Read(entry);
        entry.Delete();
        Write(archive.CreateEntry(to), bytes);
        var manifestEntry = archive.GetEntry("release-manifest.json")!;
        var manifest = JsonNode.Parse(Read(manifestEntry))!;
        foreach (var file in manifest["files"]!.AsArray().Select(f => f!))
        {
            if (file["path"]!.GetValue<string>() == from)
            {
                file["path"] = to;
            }
        }

        manifestEntry.Delete();
        Write(archive.CreateEntry("release-manifest.json"), Encoding.UTF8.GetBytes(manifest.ToJsonString()));
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static void Write(ZipArchiveEntry entry, byte[] bytes)
    {
        using var stream = entry.Open();
        stream.Write(bytes);
    }

    private static string TextFile(string directory, string name, string text)
    {
        string path = Path.Combine(directory, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static string ManifestOnlyFolder(ReleasePackage package, string directory)
    {
        string folder = Path.Combine(directory, "manifest-only");
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(package.Folder, "release-manifest.json"), Path.Combine(folder, "release-manifest.json"));
        return folder;
    }

    public static string Sha256(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>Reads a file that a running server keeps open for writing.</summary>
    private static string SharedRead(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

internal sealed record ReleasePackage(string Version, string Folder, string Zip, string ManifestSha256, int FileCount);

internal sealed record PackageManifest(Dictionary<string, (long Bytes, string Sha256)> Files);

internal sealed record PublishResult(ReleasePackage Package, string Output, double Seconds, string BuildOutputBefore, string BuildOutputAfter);

/// <summary>
/// Release packages shared by the DEP specs, made once per run in a temporary directory: the server folder this spec
/// runner was built with, packaged by package-release.ps1 -AppDirectory (version A); a copy of it whose manifest names
/// another version (a build that fails its health check); and a real offline dotnet publish of version B, which
/// starts in the background in DEP-01 and is awaited by DEP-05 and DEP-06.
/// </summary>
internal static class ReleaseFixture
{
    private static readonly object Gate = new();
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", "releases-" + Guid.NewGuid().ToString("N"));
    private static ReleasePackage? _prebuilt;
    private static ReleasePackage? _broken;
    private static Task<PublishResult>? _published;
    private static ChildProcess? _publishProcess;

    static ReleaseFixture() => AppDomain.CurrentDomain.ProcessExit += (_, _) => Cleanup();

    public static string Dotnet { get; } = ResolveDotnet();

    /// <summary>The pinned SDK may live outside Program Files (DOMINORUSH_DOTNET, DOTNET_ROOT or PATH).</summary>
    private static string ResolveDotnet()
    {
        foreach (string? folder in new[] { Environment.GetEnvironmentVariable("DOMINORUSH_DOTNET"), Environment.GetEnvironmentVariable("DOTNET_ROOT") })
        {
            if (!string.IsNullOrEmpty(folder))
            {
                string candidate = Path.Combine(folder, "dotnet.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        if (File.Exists(installed))
        {
            return installed;
        }

        foreach (string entry in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(entry.Trim().Trim('"'), "dotnet.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return installed;
    }

    /// <summary><c>src\DominoRush.Server\bin\&lt;configuration&gt;\net10.0</c> of the configuration this runner was built in.</summary>
    public static string ServerBuildDirectory
    {
        get
        {
            var framework = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd('\\', '/'));
            return Path.Combine(RepoPaths.Root, "src", "DominoRush.Server", "bin", framework.Parent!.Name, framework.Name);
        }
    }

    public static ReleasePackage Prebuilt
    {
        get
        {
            lock (Gate)
            {
                return _prebuilt ??= PackagePrebuilt();
            }
        }
    }

    /// <summary>The prebuilt package with another version in its manifest: it installs, starts and fails its health check.</summary>
    public static ReleasePackage Broken
    {
        get
        {
            lock (Gate)
            {
                return _broken ??= Relabel(Prebuilt);
            }
        }
    }

    public static Task<PublishResult> Published
    {
        get
        {
            StartPublish();
            return _published!;
        }
    }

    public static string Scratch(string name)
    {
        string path = Path.Combine(Root, "scratch", name + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(path);
        return path;
    }

    public static void StartPublish()
    {
        lock (Gate)
        {
            if (_published is not null)
            {
                return;
            }

            string version = NextVersion(FileVersionInfo.GetVersionInfo(Path.Combine(ServerBuildDirectory, "DominoRush.Server.dll")).ProductVersion ?? "0.0.0");
            string before = BuildOutputSnapshot();
            var watch = Stopwatch.StartNew();
            _publishProcess = ChildProcess.StartScript("package-release.ps1", "-Version", version, "-Output", Path.Combine(Root, "published"));
            var process = _publishProcess;
            _published = Task.Run(async () =>
            {
                var (code, output) = await process.WaitAsync(TimeSpan.FromMinutes(5));
                Check.Equal(0, code, "package-release.ps1 with dotnet publish: " + output);
                return new PublishResult(Parse(output), output, watch.Elapsed.TotalSeconds, before, BuildOutputSnapshot());
            });
        }
    }

    private static ReleasePackage PackagePrebuilt()
    {
        var (code, output) = Scripts.Run("package-release.ps1", "-AppDirectory", ServerBuildDirectory, "-Output", Path.Combine(Root, "prebuilt"));
        Check.Equal(0, code, "package-release.ps1 -AppDirectory: " + output);
        return Parse(output);
    }

    private static ReleasePackage Parse(string output)
    {
        string folder = Scripts.Value(output, "Package folder");
        int files = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "release-manifest.json")))!["files"]!.AsArray().Count;
        return new ReleasePackage(Scripts.Value(output, "Version"), folder, Scripts.Value(output, "Package zip"), Scripts.Value(output, "Manifest SHA-256"), files);
    }

    private static ReleasePackage Relabel(ReleasePackage package)
    {
        string version = package.Version + (package.Version.Contains('-', StringComparison.Ordinal) ? ".broken" : "-broken");
        string directory = Path.Combine(Root, "broken");
        Directory.CreateDirectory(directory);
        string zip = Path.Combine(directory, $"DominoRush-{version}.zip");
        File.Copy(package.Zip, zip);
        string manifestText;
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Update))
        {
            var entry = archive.GetEntry("release-manifest.json")!;
            JsonNode manifest;
            using (var stream = entry.Open())
            {
                manifest = JsonNode.Parse(stream)!;
            }

            manifest["version"] = version;
            manifestText = manifest.ToJsonString();
            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("release-manifest.json").Open(), new UTF8Encoding(false));
            writer.Write(manifestText);
        }

        return package with { Version = version, Folder = string.Empty, Zip = zip, ManifestSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(manifestText))) };
    }

    /// <summary>x.y.(z+1)-spec: a version other than the build's own.</summary>
    private static string NextVersion(string version)
    {
        var match = Regex.Match(version, "^(\\d+)\\.(\\d+)\\.(\\d+)");
        Check.True(match.Success, "build version " + version);
        int patch = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) + 1;
        return string.Create(CultureInfo.InvariantCulture, $"{match.Groups[1].Value}.{match.Groups[2].Value}.{patch}-spec");
    }

    /// <summary>Every file and directory under the projects' bin and obj directories, with size and write time.</summary>
    private static string BuildOutputSnapshot()
    {
        var lines = new List<string>();
        foreach (string project in Directory.GetDirectories(Path.Combine(RepoPaths.Root, "src")))
        {
            foreach (string output in new[] { "bin", "obj" }.Select(name => Path.Combine(project, name)).Where(Directory.Exists))
            {
                lines.AddRange(Directory.GetDirectories(output, "*", SearchOption.AllDirectories).Select(d => Path.GetRelativePath(RepoPaths.Root, d) + "\\"));
                lines.AddRange(Directory.GetFiles(output, "*", SearchOption.AllDirectories).Select(f =>
                {
                    var info = new FileInfo(f);
                    return string.Create(CultureInfo.InvariantCulture, $"{Path.GetRelativePath(RepoPaths.Root, f)} {info.Length} {info.LastWriteTimeUtc.Ticks}");
                }));
            }
        }

        return string.Join("\n", lines.Order(StringComparer.Ordinal));
    }

    private static void Cleanup()
    {
        _publishProcess?.Dispose();
        try
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best effort: a temporary folder left behind does not affect later runs.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>One deployment root in a temporary directory, its scripts and its server over HTTP on loopback.</summary>
internal sealed class Deployment : IDisposable, IAsyncDisposable
{
    private readonly string _directory;

    public Deployment(int port)
    {
        _directory = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", "deploy-" + Guid.NewGuid().ToString("N"));
        Root = Path.Combine(_directory, "root");
        Port = port;
        Http = Client(port);
    }

    public string Root { get; }

    public int Port { get; }

    public string Data => Path.Combine(Root, "data");

    public HttpClient Http { get; }

    public string RecordPath => Path.Combine(Root, "server.pid.json");

    /// <summary>A client without proxy that opens a new connection per request, so a restarted server is reached.</summary>
    public static HttpClient Client(int port)
    {
        var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new UriBuilder(Uri.UriSchemeHttp, IPAddress.Loopback.ToString(), port).Uri,
            Timeout = TimeSpan.FromSeconds(20),
        };
        client.DefaultRequestHeaders.ConnectionClose = true;
        return client;
    }

    public (int Code, string Output) Install(string package, params string[] extra) =>
        Scripts.Run("install-release.ps1", ["-Package", package, "-DeployRoot", Root, "-Port", Port.ToString(CultureInfo.InvariantCulture), "-HealthTimeoutSeconds", "30", .. extra]);

    public (int Code, string Output) Rollback(bool restoreData = false) =>
        Scripts.Run("rollback-release.ps1", restoreData ? ["-DeployRoot", Root, "-RestoreData", "-HealthTimeoutSeconds", "30"] : ["-DeployRoot", Root, "-HealthTimeoutSeconds", "30"]);

    public (int Code, string Output) Start() => Scripts.Run("start-release.ps1", "-DeployRoot", Root, "-HealthTimeoutSeconds", "30");

    public (int Code, string Output) Stop() => Scripts.Run("stop-release.ps1", "-DeployRoot", Root);

    public JsonObject State() => JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "current.json")))!.AsObject();

    public JsonObject? Record() => File.Exists(RecordPath) ? JsonNode.Parse(File.ReadAllText(RecordPath))!.AsObject() : null;

    /// <summary>A PID file as release-launch.ps1 writes it.</summary>
    public void WriteRecord(int processId, DateTime startTime, string app)
    {
        var record = new JsonObject
        {
            ["format"] = 1,
            ["pid"] = processId,
            ["processStartedAt"] = startTime.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
            ["version"] = "9.9.9",
            ["port"] = Port,
            ["app"] = app,
            ["dataDirectory"] = Data,
            ["outLog"] = Path.Combine(Root, "logs", "none.out.log"),
            ["errLog"] = Path.Combine(Root, "logs", "none.err.log"),
        };
        File.WriteAllText(RecordPath, record.ToJsonString());
    }

    public void ExpectNothingInstalled(string what)
    {
        Check.False(File.Exists(Path.Combine(Root, "current.json")), $"{what}: no current.json");
        Check.False(File.Exists(RecordPath), $"{what}: no PID file");
        Check.False(Directory.Exists(Data), $"{what}: no data directory");
        string versions = Path.Combine(Root, "versions");
        Check.Empty(Directory.Exists(versions) ? Directory.GetFileSystemEntries(versions) : [], $"{what}: nothing unpacked or staged");
    }

    public async Task<JsonObject> GetJsonAsync(string path)
    {
        var response = await Http.GetAsync(path);
        string body = await response.Content.ReadAsStringAsync();
        Check.Equal(200, (int)response.StatusCode, $"GET {path}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }

    public Task<JsonObject> HealthAsync() => GetJsonAsync("/api/v1/health");

    public Task<JsonObject> BootstrapAsync() => GetJsonAsync("/api/v1/bootstrap");

    /// <summary>PLACE intents over HTTP; returns the revision after the last one.</summary>
    public async Task<long> PlaceAsync(int count)
    {
        long revision = (await BootstrapAsync())["revision"]!.GetValue<long>();
        for (int i = 0; i < count; i++)
        {
            revision = (await PostAsync("/api/v1/place", new JsonObject { ["expectedRevision"] = revision }))["revision"]!.GetValue<long>();
        }

        return revision;
    }

    public async Task<JsonObject> ToppleAsync()
    {
        var boot = await BootstrapAsync();
        return await PostAsync("/api/v1/topple", new JsonObject
        {
            ["expectedRevision"] = boot["revision"]!.GetValue<long>(),
            ["sequenceId"] = boot["activeSequence"]!["sequenceId"]!.GetValue<string>(),
            ["animationMode"] = "Skip",
        });
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();

        // stop-release.ps1 itself is under test elsewhere; cleanup only ends the verified recorded process.
        KillRecordedServer();
        for (int attempt = 1; attempt <= 5 && Directory.Exists(_directory); attempt++)
        {
            try
            {
                Directory.Delete(_directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A scanner or the exiting server can hold a file for a moment.
                await Task.Delay(200 * attempt);
            }
        }
    }

    private async Task<JsonObject> PostAsync(string path, JsonObject body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", "dep-" + Guid.NewGuid().ToString("N"));
        var response = await Http.SendAsync(request);
        string text = await response.Content.ReadAsStringAsync();
        Check.Equal(200, (int)response.StatusCode, $"POST {path}: {text}");
        return JsonNode.Parse(text)!.AsObject();
    }

    /// <summary>Cleanup: only the dotnet process started at the time the PID file records, i.e. this deployment's server.</summary>
    private void KillRecordedServer()
    {
        if (Record() is not { } record)
        {
            return;
        }

        try
        {
            using var process = Process.GetProcessById(record["pid"]!.GetValue<int>());
            var started = DateTimeOffset.Parse(record["processStartedAt"]!.GetValue<string>(), CultureInfo.InvariantCulture).UtcDateTime;
            if (string.Equals(process.ProcessName, "dotnet", StringComparison.OrdinalIgnoreCase) && Math.Abs((process.StartTime.ToUniversalTime() - started).TotalMilliseconds) < 1)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(10_000);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Already gone.
        }
    }
}

/// <summary>A child process with redirected output that the spec owns and always stops.</summary>
internal sealed class ChildProcess : IDisposable
{
    private readonly StringBuilder _output = new();

    private ChildProcess(ProcessStartInfo start)
    {
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        Process = Process.Start(start) ?? throw new SpecFailedException($"{start.FileName} could not be started.");
        Process.OutputDataReceived += (_, e) => Append(e.Data);
        Process.ErrorDataReceived += (_, e) => Append(e.Data);
        Process.BeginOutputReadLine();
        Process.BeginErrorReadLine();
    }

    public Process Process { get; }

    public string Output
    {
        get
        {
            lock (_output)
            {
                return _output.ToString();
            }
        }
    }

    public static ChildProcess Start(string fileName, params string[] arguments)
    {
        var start = new ProcessStartInfo(fileName) { WorkingDirectory = RepoPaths.Root };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return new ChildProcess(start);
    }

    /// <summary>A repository script in the approved Windows PowerShell, like <see cref="Scripts.Run"/>, without waiting for it.</summary>
    public static ChildProcess StartScript(string script, params string[] arguments) =>
        Start(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(RepoPaths.Root, "scripts", script), .. arguments]);

    public static string RunToEnd(string fileName, params string[] arguments)
    {
        using var child = Start(fileName, arguments);
        if (!child.Process.WaitForExit(60_000))
        {
            throw new SpecFailedException($"{fileName} did not finish within 60 s.");
        }

        child.Process.WaitForExit();
        Check.Equal(0, child.Process.ExitCode, $"{fileName} {string.Join(' ', arguments)}: {child.Output}");
        return child.Output;
    }

    public async Task<(int ExitCode, string Output)> WaitAsync(TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            await Process.WaitForExitAsync(cancel.Token);
        }
        catch (OperationCanceledException)
        {
            Dispose();
            throw new SpecFailedException($"{Process.StartInfo.FileName} did not finish within {timeout.TotalSeconds:F0} s: {Output}");
        }

        return (Process.ExitCode, Output);
    }

    public void Dispose()
    {
        try
        {
            if (!Process.HasExited)
            {
                Process.Kill(entireProcessTree: true);
                Process.WaitForExit(10_000);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Already gone.
        }

        Process.Dispose();
    }

    private void Append(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (_output)
        {
            _output.AppendLine(line);
        }
    }
}
