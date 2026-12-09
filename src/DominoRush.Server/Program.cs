using DominoRush.Server;
using DominoRush.Server.Http;

// Build identity for the release scripts: one JSON line, no data directory or config is touched.
if (args is ["--version"])
{
    Console.WriteLine(ServerInfo.DescribeJson());
    return;
}

if (args.Contains("--migrate-from", StringComparer.Ordinal))
{
    Environment.ExitCode = await MigrationCli.RunAsync(args);
    return;
}

WebApplication app;
try
{
    app = ServerApp.Build(ServerOptions.FromArgs(args));
}
catch (ServerConfigurationException refused)
{
    // Fail closed with a clear message instead of a stack trace (ADR-0013): nothing was started or written.
    Console.Error.WriteLine("Domino Rush did not start: " + refused.Message);
    Environment.ExitCode = 2;
    return;
}

app.Run();

