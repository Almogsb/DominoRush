using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// The installed build/topple levels (<c>config/build/levels/*.json</c>). Levels load and lint once at start-up: a
/// corrupt level refuses the start instead of becoming a run outcome. A released (levelId, levelVersion) is content,
/// not mutable economy config.
/// </summary>
public sealed class FileBuildLevelCatalog : IBuildLevels
{
    private readonly List<BuildLevel> _levels;

    public FileBuildLevelCatalog(string configDirectory)
    {
        DirectoryPath = Path.Combine(configDirectory, "build", "levels");
        var levels = new List<BuildLevel>();
        if (Directory.Exists(DirectoryPath))
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (string file in Directory.EnumerateFiles(DirectoryPath, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                BuildLevel level;
                try
                {
                    level = BuildLevelCodec.Parse(File.ReadAllText(file));
                }
                catch (FormatException ex)
                {
                    throw new InvalidOperationException($"Build level {Path.GetFileName(file)} could not be read: {ex.Message}", ex);
                }

                var validation = BuildSolver.ValidateLevel(level);
                if (!validation.IsValid)
                {
                    string errors = string.Join("; ", validation.Errors.Select(e => $"{e.Code} {e.Message}"));
                    throw new InvalidOperationException($"Build level {Path.GetFileName(file)} is invalid: {errors}");
                }

                if (!ids.Add(level.LevelId))
                {
                    throw new InvalidOperationException($"Build level id '{level.LevelId}' is installed more than once.");
                }

                levels.Add(level);
            }
        }

        _levels = levels;
    }

    /// <summary>The installed level directory; it may be absent, which means no build content (not an error).</summary>
    public string DirectoryPath { get; }

    public IReadOnlyList<BuildLevel> All => _levels;

    public BuildLevel? Find(string levelId) =>
        _levels.FirstOrDefault(l => string.Equals(l.LevelId, levelId, StringComparison.Ordinal));

    public IReadOnlyList<BuildLevel> ForWorld(string worldId) =>
        _levels.Where(l => string.Equals(l.WorldId, worldId, StringComparison.Ordinal))
            .OrderBy(l => l.Chapter)
            .ThenBy(l => l.LevelId, StringComparer.Ordinal)
            .ToList();
}
