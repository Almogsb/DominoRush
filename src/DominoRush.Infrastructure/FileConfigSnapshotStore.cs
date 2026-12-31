using System.Collections.Concurrent;
using System.Text;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// Versioned config snapshots (ADR-0006): <c>data/config-snapshots/{configVersion}.{fingerprint}.json</c>, written
/// once before the first state that references them and never overwritten. A snapshot is checked against its
/// fingerprint and validated before use, so a damaged or tampered file is refused instead of played.
/// </summary>
public sealed class FileConfigSnapshotStore : IConfigSnapshotStore
{
    public const string DirectoryName = "config-snapshots";
    private const string Extension = ".json";
    private const int FingerprintLength = 64;

    private readonly string _directory;
    private readonly FileGameConfigProvider _validator;
    private readonly AtomicFileWriter _writer;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly ConcurrentDictionary<string, GameConfig> _cache = new(StringComparer.Ordinal);

    public FileConfigSnapshotStore(string dataDirectory, FileGameConfigProvider validator, AtomicFileWriter writer)
    {
        _directory = Path.Combine(Path.GetFullPath(dataDirectory), DirectoryName);
        _validator = validator;
        _writer = writer;
    }

    public async Task SaveAsync(ConfigSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (!IsFingerprint(snapshot.Fingerprint) || !RequestValidation.IsValidEntityId(snapshot.ConfigVersion))
        {
            throw new ArgumentException("Invalid config snapshot identity.", nameof(snapshot));
        }

        string path = Path.Combine(_directory, $"{snapshot.ConfigVersion}.{snapshot.Fingerprint}{Extension}");
        if (File.Exists(path))
        {
            return;
        }

        // One write per process: the others wait here instead of each flushing the same bytes to disk.
        await _saveGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Every player shares the snapshots: the first PLACEs of many players (or of two servers sharing the
            // data) write the same content-addressed file at once. Create-only, so the first writer wins and the
            // others, holding identical content, keep it.
            Directory.CreateDirectory(_directory);
            if (!File.Exists(path))
            {
                _writer.WriteOnce(path, Encoding.UTF8.GetBytes(snapshot.Document));
            }
        }
        finally
        {
            _saveGate.Release();
        }
    }

    public Task<GameConfig?> LoadAsync(string fingerprint, CancellationToken cancellationToken)
    {
        if (!IsFingerprint(fingerprint))
        {
            return Task.FromResult<GameConfig?>(null);
        }

        if (_cache.TryGetValue(fingerprint, out var cached))
        {
            return Task.FromResult<GameConfig?>(cached);
        }

        string? path = Directory.Exists(_directory) ? Directory.GetFiles(_directory, $"*.{fingerprint}{Extension}").FirstOrDefault() : null;
        if (path is null)
        {
            return Task.FromResult<GameConfig?>(null);
        }

        string name = Path.GetFileName(path);
        string json = File.ReadAllText(path);
        if (!string.Equals(ConfigFingerprints.Compute(json), fingerprint, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Config snapshot {name} does not match its fingerprint.");
        }

        var report = _validator.ValidateDocument(json, name, out var config);
        if (!report.IsValid || config is null)
        {
            throw new InvalidDataException($"Config snapshot {name} is not valid for this build: " + string.Join("; ", report.Issues.Select(i => $"{i.Path} {i.Message}")));
        }

        _cache[fingerprint] = config;
        return Task.FromResult<GameConfig?>(config);
    }

    /// <summary>
    /// Refuses to start when an installed config differs from the snapshot its version was frozen with: a
    /// released version is immutable, so a balance change needs a new configVersion.
    /// </summary>
    public void VerifyUnchanged(FileGameConfigProvider installed)
    {
        if (!Directory.Exists(_directory))
        {
            return;
        }

        var failures = new List<ConfigValidationReport>();
        foreach (string version in installed.Versions)
        {
            string current = installed.SnapshotOf(installed.Find(version)!).Fingerprint;
            foreach (string path in Directory.GetFiles(_directory, $"{version}.*{Extension}"))
            {
                string name = Path.GetFileName(path);
                string frozen = name[(version.Length + 1)..^Extension.Length];
                if (IsFingerprint(frozen) && !string.Equals(frozen, current, StringComparison.Ordinal))
                {
                    failures.Add(new ConfigValidationReport($"game-config.{version}.json", version, false, [new ConfigIssue(
                        "$",
                        $"changed after sequences were stamped with version '{version}' (frozen {frozen[..12]}, file now {current[..12]}). "
                        + "A released version is immutable: restore the file, or save the new values as a new configVersion "
                        + "(for example game-config.v3.json). Try values in the dev sandbox first.")]));
                }
            }
        }

        if (failures.Count > 0)
        {
            throw new ConfigLoadException(failures);
        }
    }

    private static bool IsFingerprint(string value) =>
        value.Length == FingerprintLength && value.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');
}
