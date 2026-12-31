using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>Loads and lints the optional star-chest track (<c>config/build/rewards.json</c>) at start-up.</summary>
public static class FileBuildRewardTrack
{
    public static BuildRewardTrack Load(string configDirectory)
    {
        string path = Path.Combine(configDirectory, "build", "rewards.json");
        if (!File.Exists(path))
        {
            return BuildRewardTrack.Empty;
        }

        BuildRewardTrack track;
        try
        {
            track = BuildRewardTrackCodec.Parse(File.ReadAllText(path));
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException($"Build reward track {Path.GetFileName(path)} could not be read: {ex.Message}", ex);
        }

        var validation = BuildRewardTrack.Validate(track);
        if (!validation.IsValid)
        {
            string errors = string.Join("; ", validation.Errors.Select(e => $"{e.Code} {e.Message}"));
            throw new InvalidOperationException($"Build reward track {Path.GetFileName(path)} is invalid: {errors}");
        }

        return track;
    }
}
