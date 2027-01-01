using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DominoRush.Core.State;
using DominoRush.Core.Config;
using DominoRush.Features.Build;
using DominoRush.Features.Tumble;

// "dotnet run -c Release -- --robot": players who never get tired live with the game for three months, on the real
// rules and the real clock, and every puzzle is tried in every possible way. It prints facts, it does not pass or fail.
internal static class Robot
{
    private sealed class Persona
    {
        public string Name;
        public int[] Hours;     // when the phone comes out
        public double Hit;      // chance to catch a beat
        public double Perfect;  // share of the caught beats that are perfect
        public int Puzzles;     // new puzzles tried a day
        public int PuzzleStars; // stars they get on each
        public string Lane; // null: the lane that the next building needs
    }

    private const int Days = 90;
    private const int Players = 40;

    public static void Run(TumbleConfig config, string repo)
    {
        var morningToNight = Enumerable.Range(8, 15).ToArray();
        var personas = new[]
        {
            new Persona { Name = "never taps", Hours = new[] { 8, 20 }, Puzzles = 0, Lane = LaneIds.Fortune },
            new Persona { Name = "casual", Hours = new[] { 8, 20 }, Hit = 0.6, Perfect = 0.3, Puzzles = 1, PuzzleStars = 1 },
            new Persona { Name = "regular", Hours = new[] { 8, 13, 18, 22 }, Hit = 0.85, Perfect = 0.5, Puzzles = 2, PuzzleStars = 2 },
            new Persona { Name = "same pushes, never taps", Hours = new[] { 8, 13, 18, 22 } },
            new Persona { Name = "same pushes, perfect taps", Hours = new[] { 8, 13, 18, 22 }, Hit = 1, Perfect = 1 },
            new Persona { Name = "expert", Hours = morningToNight, Hit = 1, Perfect = 1, Puzzles = 60, PuzzleStars = 3 },
            new Persona { Name = "expert, Fortune", Hours = morningToNight, Hit = 1, Perfect = 1, Puzzles = 60, PuzzleStars = 3, Lane = LaneIds.Fortune },
            new Persona { Name = "expert, Relics", Hours = morningToNight, Hit = 1, Perfect = 1, Puzzles = 60, PuzzleStars = 3, Lane = LaneIds.Relics },
            new Persona { Name = "expert, Guard", Hours = morningToNight, Hit = 1, Perfect = 1, Puzzles = 60, PuzzleStars = 3, Lane = LaneIds.Guard },
        };
        var campaign = BuildCampaign.FromCatalogJson(File.ReadAllText(Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "build-levels.json")));
        Console.WriteLine("player | pushes a day | day each world was finished (median) | day the album was full | coins a push | combo share | raided a week | coins / gems left on day 90 | longest run of days with nothing new to build | worlds built by day 90, tours included | cards");
        foreach (var persona in personas) Live(config, campaign, persona);
        Tally(campaign);
    }

    private static void Live(TumbleConfig config, BuildCampaign campaign, Persona persona)
    {
        var worlds = config.worlds.Length;
        var finished = Enumerable.Range(0, worlds).Select(_ => new List<double>()).ToArray();
        var album = new List<double>();
        long pushes = 0, tumbleCoins = 0, comboCoins = 0, attacks = 0, coinsLeft = 0, gemsLeft = 0, worldsBuilt = 0, albumDone = 0;
        var droughts = new List<double>();
        for (var p = 0; p < Players; p++)
        {
            var start = new DateTime(2027, 1, 4, 0, 0, 0, DateTimeKind.Utc);
            var now = start.AddHours(persona.Hours[0]);
            var session = new PrototypeSession(config, SeededRng.MixSeed(77u, p), () => now);
            var random = new Random(p);
            var nextLevel = 0;
            var done = 0;
            var dry = 0;
            var longest = 0;
            var albumDay = -1;
            for (var day = 0; day < Days; day++)
            {
                var built = false;
                for (var visit = 0; visit < persona.Hours.Length; visit++)
                {
                    now = start.AddDays(day).AddHours(persona.Hours[visit]);
                    session.Tick();
                    session.TakeIncomingReports();
                    if (visit == 0) { session.TryDailyGift(); session.ClaimStreak(); }
                    while (session.Pushes > 0)
                    {
                        var before = session.Coins;
                        if (!session.Push(persona.Lane ?? LaneFor(session)).ok) break;
                        session.ResolvePendingOnRecommended();
                        tumbleCoins += session.Coins - before;
                        var combo = session.DealCombo();
                        for (var beat = 0; beat < ElementCombo.Beats; beat++)
                            if (random.NextDouble() < persona.Hit) combo.Tap(ElementCombo.BeatAt(beat) + (random.NextDouble() < persona.Perfect ? 0f : 0.12f));
                        comboCoins += session.ClaimCombo(combo);
                        pushes++;
                        built |= Build(config, session);
                        while (done < Math.Min(worlds, session.Kingdom.CompletedWorlds)) finished[done++].Add(day + 1);
                    }
                }

                for (var n = 0; n < persona.Puzzles && nextLevel < campaign.Levels.Count; n++) session.RecordBuildResult(campaign.Levels[nextLevel++].LevelId, persona.PuzzleStars, 0);
                for (var i = 0; i < session.Quests.DailySlots().Count; i++) session.ClaimDailyQuest(i);
                session.ClaimWeeklyQuest();
                var events = session.Events.Slots(now);
                for (var e = 0; e < events.Count; e++)
                    if (events[e].active) for (var m = 0; m < events[e].milestones.Length; m++) session.ClaimEventMilestone(e, m);
                for (var tier = 1; tier <= session.Pass.Tier; tier++) session.ClaimPassTier(tier, false);
                session.ClaimLeagueReward();
                foreach (var award in session.AchievementViews()) session.ClaimAchievement(award.id);
                built |= Build(config, session);
                while (done < Math.Min(worlds, session.Kingdom.CompletedWorlds)) finished[done++].Add(day + 1);
                if (albumDay < 0 && session.Album.LiveSets == config.album.liveSets && session.Album.UniqueCards >= session.Album.LiveCards) { albumDay = day + 1; album.Add(albumDay); }
                dry = built ? 0 : dry + 1;
                longest = Math.Max(longest, dry);
                if (session.Reconcile() != 0) throw new Exception(persona.Name + " player " + p + " day " + day + ": coins off by " + session.Reconcile());
            }

            attacks += session.IncomingWrecks;
            coinsLeft += session.Coins;
            gemsLeft += session.Gems;
            worldsBuilt += session.Kingdom.CompletedWorlds;
            albumDone += session.Album.UniqueCards;
            droughts.Add(longest);
        }

        Func<List<double>, string> median = days =>
        {
            if (days.Count * 2 < Players) return "-";
            days.Sort();
            return days[days.Count / 2].ToString("0", CultureInfo.InvariantCulture);
        };
        Console.WriteLine(persona.Name + " | " + (pushes / (double)Players / Days).ToString("0.0", CultureInfo.InvariantCulture) + " | " + string.Join(" ", finished.Select(median)) + " | " + median(album) + " | " +
            (tumbleCoins / (double)pushes).ToString("0", CultureInfo.InvariantCulture) + " | " + (100.0 * comboCoins / Math.Max(1, comboCoins + tumbleCoins)).ToString("0", CultureInfo.InvariantCulture) + "% | " +
            (attacks * 7.0 / Players / Days).ToString("0.0", CultureInfo.InvariantCulture) + " | " + coinsLeft / Players + " / " + gemsLeft / Players + " | " + median(droughts) + " | " + (worldsBuilt / (double)Players).ToString("0.0", CultureInfo.InvariantCulture) + " | " + albumDone / Players);
    }

    private static string LaneFor(PrototypeSession session)
    {
        var goal = session.GoalIndex();
        if (goal < 0) return LaneIds.Fortune;
        var landmark = session.Kingdom.Landmarks[goal];
        return session.MissingShields(landmark) > 0 ? LaneIds.Guard : session.MissingDust(landmark) > 0 ? LaneIds.Relics : LaneIds.Fortune;
    }

    private static bool Build(TumbleConfig config, PrototypeSession session)
    {
        var built = false;
        while (true)
        {
            var broken = session.Kingdom.Landmarks.FindIndex(l => l.damaged);
            var index = broken >= 0 && session.Coins >= config.incoming.repairCoins ? broken : session.CheapestBuildable();
            if (index < 0) return built;
            var result = session.TryUpgradeLandmark(index);
            if (!result.ok) return built;
            built |= !result.repaired;
            if (result.worldCompleted) session.AdvanceWorldIfComplete();
        }
    }

    // Every distinct way to put the whole inventory on the board.
    private static void Tally(BuildCampaign campaign)
    {
        Console.WriteLine("puzzle | full boards | win | three stars");
        var shares = new List<double>();
        foreach (var level in campaign.Levels)
        {
            int all = 0, win = 0, three = 0;
            Puzzles.EachBoard(level, int.MaxValue, board =>
            {
                var stars = BuildSolver.Resolve(level, board, "robot", "robot").Stars;
                all++;
                if (stars >= 1) win++;
                if (stars >= 3) three++;
            });
            shares.Add(three / (double)Math.Max(1, all));
            Console.WriteLine(level.LevelId + " | " + all + " | " + (100.0 * win / Math.Max(1, all)).ToString("0", CultureInfo.InvariantCulture) + "% | " + (100.0 * three / Math.Max(1, all)).ToString("0.0", CultureInfo.InvariantCulture) + "% (" + three + ")");
        }

        shares.Sort();
        Console.WriteLine("three stars by luck: median " + (100 * shares[shares.Count / 2]).ToString("0.0", CultureInfo.InvariantCulture) + "% of boards; " + shares.Count(s => s >= 0.25) + " of " + campaign.Levels.Count + " puzzles give them to at least one random board in four");
    }
}
