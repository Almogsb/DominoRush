using System.Globalization;
using System.Text;

namespace DominoRush.Domain;

/// <summary>
/// Generates a period's quests from the templates (continuation spec 7). Pure and deterministic: the same player, season,
/// period and period key always give the same quests, and nothing about the player's Machine, Empire, level or wallet
/// is an input, so targets are uniform for everyone.
/// </summary>
public static class QuestGenerator
{
    /// <summary>The period key of the monthly quests: they are generated once per season.</summary>
    public const string SeasonKey = "season";

    public static string DailyKey(DateTimeOffset now) => now.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    public static string WeeklyKey(DateTimeOffset now)
    {
        var day = now.UtcDateTime;
        return string.Create(CultureInfo.InvariantCulture, $"{ISOWeek.GetYear(day):D4}w{ISOWeek.GetWeekOfYear(day):D2}");
    }

    public static int Slots(SeasonRules rules, string period) => period switch
    {
        QuestPeriods.Daily => rules.QuestSlots.Daily,
        QuestPeriods.Weekly => rules.QuestSlots.Weekly,
        _ => rules.QuestSlots.Monthly,
    };

    public static IReadOnlyList<QuestInstance> Generate(GameConfig active, SeasonRules rules, string playerId, string seasonId, string period, string periodKey)
    {
        var pool = rules.QuestTemplates.Where(t => t.Period == period).ToList();
        var random = new SeasonHash.Stream(SeasonHash.Of("quests", playerId, seasonId, period, periodKey));
        var quests = new List<QuestInstance>();
        int slots = Slots(rules, period);
        for (int slot = 1; slot <= slots && pool.Count > 0; slot++)
        {
            // Weighted draw without replacement, in config order, so a period never offers one template twice.
            long roll = random.Next(pool.Sum(t => (long)t.Weight));
            int index = 0;
            while (roll >= pool[index].Weight)
            {
                roll -= pool[index].Weight;
                index++;
            }

            var template = pool[index];
            pool.RemoveAt(index);
            long target = template.MinTarget + random.Next(template.MaxTarget - template.MinTarget + 1L);
            string? stoneId = template.StoneIds.Count > 0 ? template.StoneIds[(int)random.Next(template.StoneIds.Count)] : null;
            string questId = string.Create(CultureInfo.InvariantCulture, $"{period.ToLowerInvariant()}-{periodKey}-{slot}");
            quests.Add(new QuestInstance(questId, template.Id, period, Describe(active, template, target, stoneId), target)
            {
                Kind = template.Kind,
                StoneId = stoneId,
                MinStones = template.MinStones,
                Points = template.Points,
                Rewards = template.Rewards,
            });
        }

        return quests;
    }

    private static string Describe(GameConfig active, QuestTemplate template, long target, string? stoneId)
    {
        string stone = stoneId is null ? string.Empty : active.FindStone(stoneId)?.DisplayName ?? stoneId;
        return template.Description
            .Replace("{target}", target.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{stone}", stone, StringComparison.Ordinal)
            .Replace("{minStones}", (template.MinStones ?? 0).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}

/// <summary>
/// The pure integer hash of the season engine: FNV-1a 64 over the UTF-8 parts, then a SplitMix64 stream. No random
/// globals or server key are involved, so quests and practice rivals are reproducible from their inputs alone.
/// </summary>
public static class SeasonHash
{
    public static ulong Of(params string[] parts)
    {
        ulong hash = 14695981039346656037UL;
        foreach (string part in parts)
        {
            foreach (byte b in Encoding.UTF8.GetBytes(part))
            {
                hash = (hash ^ b) * 1099511628211UL;
            }

            // A separator, so ("ab", "c") and ("a", "bc") differ.
            hash = (hash ^ 0xFF) * 1099511628211UL;
        }

        return hash;
    }

    public sealed class Stream(ulong seed)
    {
        private ulong _state = seed;

        public ulong NextUInt64()
        {
            ulong z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>A value in 0..<paramref name="exclusiveMax"/> - 1 (modulo bias is negligible for config-sized ranges).</summary>
        public long Next(long exclusiveMax) => exclusiveMax <= 1 ? 0 : (long)(NextUInt64() % (ulong)exclusiveMax);
    }
}
