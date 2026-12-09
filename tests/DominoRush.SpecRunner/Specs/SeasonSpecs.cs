using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Season engine (continuation spec 6, 7): season files, reset, quests, claims, collection and the leaderboard.</summary>
internal static class SeasonSpecs
{
    private const string January = "spec-jan";
    private const string February = "spec-feb";
    private const string DailyQuest = "daily-20260101-1";
    private const string WeeklyQuest = "weekly-2026w01-1";
    private const string MonthlyQuest = "monthly-season-1";

    [Spec("SEA-01", "The shipped season files load and validate: four monthly adventures from 2026-11 to 2027-02 without gaps, and December 2026 has a running season")]
    public static void ShippedSeasons()
    {
        var catalog = new FileSeasonCatalog(RepoPaths.ConfigDirectory);
        Check.Equal(
            "golden-temple-2026-11,frozen-kingdom-2026-12,space-invasion-2027-01,dragon-awakening-2027-02",
            string.Join(",", catalog.All.Select(s => s.Id)),
            "installed seasons in start order");
        for (int i = 1; i < catalog.All.Count; i++)
        {
            Check.Equal(catalog.All[i - 1].EndsAt, catalog.All[i].StartsAt, $"{catalog.All[i].Id} starts when the previous season ends");
        }

        Check.Equal("frozen-kingdom-2026-12", catalog.Current(new DateTimeOffset(2026, 12, 8, 21, 0, 0, TimeSpan.Zero))?.Id, "the season running on 2026-12-08");
        Check.Equal("golden-temple-2026-11", catalog.Find("frozen-kingdom-2026-12")?.LinkedFrom?.SeasonId, "Frozen Kingdom is linked from Golden Temple");
        Check.True(catalog.Current(new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero)) is null, "no season after the last one ends");
        Check.True(ConfigCases.Shipped.Seasons is { QuestTemplates.Count: > 0 }, "the active config has the seasons section");
    }

    [Spec("SEA-02", "A new season resets every seasonal value and keeps permanent progress (Coins, Gems, Machine, Empire, Relics, ledger)")]
    public static async Task NewSeasonResets()
    {
        // Pure: everything outside state.Season is unchanged by the rollover.
        var active = ConfigCases.Shipped;
        var january = Definition(January, "2026-01-01T00:00:00Z", "2026-02-01T00:00:00Z");
        var february = Definition(February, "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z");
        var state = PermanentRich(SeasonEngine.Tick(Fresh("player_reset"), active, january, At(2026, 1, 3)));
        state = state with
        {
            Season = state.Season with { Points = 900, ClaimedTiers = [1, 2], CompletionClaimed = true, CollectionDays = ["2026-01-02"], CollectionClaimed = true },
        };
        var rolled = SeasonEngine.Tick(state, active, february, At(2026, 2, 2));
        Check.Equal(February, rolled.Season.SeasonId, "the new season id");
        Check.Equal("0 0 0 False False", $"{rolled.Season.Points} {rolled.Season.ClaimedTiers.Count} {rolled.Season.CollectionDays.Count} {rolled.Season.CompletionClaimed} {rolled.Season.CollectionClaimed}", "points, tiers, collection and completion reset");
        Check.True(rolled.Season.Quests.All(q => q.Progress == 0 && !q.Claimed) && rolled.Season.Quests.Count == 9, "fresh quests for the new season");
        // Notifications are not progress: the rollover queues "season started" through the real queue.
        Check.Equal(SpecJson.Serialize(state with { Season = new(), Notifications = new() }), SpecJson.Serialize(rolled with { Season = new(), Notifications = new() }), "everything outside the season progress is untouched");

        // Through the host: the reset is committed by the next commit, and the audit stays intact.
        using var world = SeasonWorld();
        await ClaimEverythingAsync(world);
        var before = world.State();
        world.Clock.Set(At(2026, 2, 2));
        var boot = await world.BootstrapAsync();
        Check.Equal($"{February} 0", $"{boot.Meta!.Season!.SeasonId} {boot.Meta.Season.Points}", "bootstrap shows the new season with no points");
        var run = await PlayAndToppleAsync(world, 6);
        var after = world.State();
        Check.Equal(February, after.Season.SeasonId, "the TOPPLE committed the new season");
        Check.Equal("0 0 False", $"{after.Season.Points} {after.Season.ClaimedTiers.Count} {after.Season.CompletionClaimed}", "seasonal values reset");
        Check.Equal("spec-relic:spec-jan", string.Join(",", after.Relics.Select(r => $"{r.RelicId}:{r.SeasonId}")), "the relic is kept");
        foreach (string currency in new[] { Currencies.Coins, Currencies.Gems })
        {
            long gained = run.Totals.Where(t => t.RewardType == currency).Sum(t => t.Amount);
            Check.Equal(before.Balance(currency) + gained, after.Balance(currency), $"{currency}: kept and moved only by the TOPPLE");
        }

        Check.Equal(before.Ledger.Count + run.Totals.Count(t => t.Amount > 0), after.Ledger.Count, "the ledger keeps every transaction");
        await ExpectAuditIntactAsync(world);
    }

    [Spec("SEA-03", "Quests are generated deterministically from (player, season, period) and refreshed with their period: daily per UTC day, weekly per ISO week, monthly once")]
    public static void QuestsDeterministic()
    {
        var active = ConfigCases.Shipped;
        var rules = active.Seasons!;
        foreach (string period in QuestPeriods.All)
        {
            var first = QuestGenerator.Generate(active, rules, "player_a", "s1", period, "k1");
            Check.Equal(SpecJson.Serialize(first), SpecJson.Serialize(QuestGenerator.Generate(active, rules, "player_a", "s1", period, "k1")), $"{period}: same inputs, same quests");
            Check.Equal(QuestGenerator.Slots(rules, period), first.Count, $"{period}: one quest per slot");
            Check.Equal(first.Count, first.Select(q => q.TemplateId).Distinct().Count(), $"{period}: no template twice");
            Check.True(first.All(q => q.Period == period && q.Target >= 1 && q.Points > 0 && !q.Description.Contains('{', StringComparison.Ordinal)), $"{period}: complete quests");
        }

        var days = Enumerable.Range(1, 10).Select(d => SpecJson.Serialize(QuestGenerator.Generate(active, rules, "player_a", "s1", QuestPeriods.Daily, $"day{d}").Select(q => $"{q.TemplateId}:{q.Target}:{q.StoneId}"))).Distinct().Count();
        Check.True(days > 1, "different days give different daily quests");
        var players = Enumerable.Range(1, 10).Select(p => SpecJson.Serialize(QuestGenerator.Generate(active, rules, $"player_{p}", "s1", QuestPeriods.Daily, "day1").Select(q => $"{q.TemplateId}:{q.Target}:{q.StoneId}"))).Distinct().Count();
        Check.True(players > 1, "different players get different draws");

        var season = Definition(January, "2026-01-01T00:00:00Z", "2026-02-01T00:00:00Z");
        var thursday = SeasonEngine.Tick(Fresh("player_q"), active, season, At(2026, 1, 1));
        var monthly = thursday.Season.Quests.First(q => q.Period == QuestPeriods.Monthly);
        thursday = thursday with { Season = thursday.Season with { Quests = thursday.Season.Quests.Select(q => q == monthly ? q with { Progress = 1 } : q).ToList() } };
        Check.Equal(SpecJson.Serialize(thursday), SpecJson.Serialize(SeasonEngine.Tick(thursday, active, season, At(2026, 1, 1, 23))), "ticking again the same day changes nothing");
        var friday = SeasonEngine.Tick(thursday, active, season, At(2026, 1, 2));
        Check.True(friday.Season.Quests.Where(q => q.Period == QuestPeriods.Daily).All(q => q.QuestId.StartsWith("daily-20260102-", StringComparison.Ordinal)), "the next UTC day replaces the daily quests");
        Check.Equal(SpecJson.Serialize(Of(thursday, QuestPeriods.Weekly)), SpecJson.Serialize(Of(friday, QuestPeriods.Weekly)), "weekly quests stay within the ISO week");
        Check.Equal(SpecJson.Serialize(Of(thursday, QuestPeriods.Monthly)), SpecJson.Serialize(Of(friday, QuestPeriods.Monthly)), "monthly quests and their progress stay");
        var monday = SeasonEngine.Tick(friday, active, season, At(2026, 1, 5));
        Check.True(Of(monday, QuestPeriods.Weekly).All(q => q.QuestId.StartsWith("weekly-2026w02-", StringComparison.Ordinal)), "a new ISO week replaces the weekly quests");
        Check.Equal(1L, Of(monday, QuestPeriods.Monthly).Single(q => q.QuestId == monthly.QuestId).Progress, "monthly progress survives the refreshes");
    }

    [Spec("SEA-04", "Quest targets, points and rewards never scale with Machine power, Empire, level or wallet")]
    public static void TargetsDoNotScale()
    {
        var active = ConfigCases.Shipped;
        var season = Definition(January, "2026-01-01T00:00:00Z", "2026-02-01T00:00:00Z");
        var plain = SeasonEngine.Tick(Fresh("player_same"), active, season, At(2026, 1, 7));
        var strong = SeasonEngine.Tick(PermanentRich(Fresh("player_same")), active, season, At(2026, 1, 7));
        Check.Equal(SpecJson.Serialize(plain.Season.Quests), SpecJson.Serialize(strong.Season.Quests), "the same quests for a weak and a strong Machine");
        var templates = active.Seasons!.QuestTemplates.ToDictionary(t => t.Id);
        Check.True(
            plain.Season.Quests.All(q => q.Target >= templates[q.TemplateId].MinTarget && q.Target <= templates[q.TemplateId].MaxTarget && q.Points == templates[q.TemplateId].Points),
            "targets inside the template range and uniform points");
    }

    [Spec("SEA-05", "TOPPLE advances quests (stones of a type, TOPPLEs with enough stones) without changing any audited balance; the audit stays intact")]
    public static async Task ToppleAdvancesQuests()
    {
        using var world = SeasonWorld();
        var run = await PlayAndToppleAsync(world, 10);
        var state = world.State();
        Check.Equal(January, state.Season.SeasonId, "the TOPPLE started the season");
        Check.Equal(1L, Quest(state, DailyQuest).Progress, "the TOPPLE with at least one stone counts");
        Check.True(Quest(state, DailyQuest).CompletedAt is not null, "and completes the daily quest");
        long gold = run.Stones.Count(s => s.DefinitionId == "Gold");
        Check.True(gold > 0, "the spec sequence has Gold stones");
        Check.Equal(gold, Quest(state, WeeklyQuest).Progress, "every Gold stone counts for the Gold quest");
        Check.Equal(0L, state.Season.Points, "progress never grants points by itself");
        Check.Equal(SpecJson.Serialize(run.WalletAfter), SpecJson.Serialize(state.Wallet), "the wallet is exactly the run's");
        await ExpectAuditIntactAsync(world);
    }

    [Spec("SEA-06", "Quest, track and completion claims pay once through the ledger: NotReady before, AlreadyClaimed after, the same answer for a replayed key")]
    public static async Task ClaimsPayOnce()
    {
        using var world = SeasonWorld();
        var seasons = world.Host.Seasons;
        var early = await seasons.ClaimQuestAsync(world.PlayerId, world.NextKey("early"), world.State().Revision, DailyQuest, CancellationToken.None);
        Check.Fails(early, GameErrorCode.NotReady, "a quest before it is completed");
        Check.Fails(await seasons.ClaimQuestAsync(world.PlayerId, world.NextKey("unknown"), world.State().Revision, "daily-20260101-9", CancellationToken.None), GameErrorCode.NotFound, "an unknown quest");
        Check.Fails(await seasons.ClaimTierAsync(world.PlayerId, world.NextKey("tier"), world.State().Revision, 1, CancellationToken.None), GameErrorCode.NotReady, "a tier without points");
        Check.Fails(await seasons.ClaimCompletionAsync(world.PlayerId, world.NextKey("done"), world.State().Revision, CancellationToken.None), GameErrorCode.NotReady, "completion without points");
        Check.Fails(await seasons.ClaimCollectionAsync(world.PlayerId, world.NextKey("coll"), world.State().Revision, CancellationToken.None), GameErrorCode.NotReady, "an empty collection");

        await PlayAndToppleAsync(world, 6);
        var before = world.State();
        string key = world.NextKey("quest");
        var claimed = Check.Ok(await seasons.ClaimQuestAsync(world.PlayerId, key, before.Revision, DailyQuest, CancellationToken.None), "claim the completed quest");
        Check.Equal("quest 25 25", $"{claimed.Claim} {claimed.PointsGained} {claimed.Points}", "points from the claim");
        var after = world.State();
        Check.Equal(before.Balance(Currencies.Coins) + 50, after.Balance(Currencies.Coins), "the quest's Coins");
        Check.Equal(before.Balance(Currencies.Gems) + 2, after.Balance(Currencies.Gems), "the quest's Gems");
        Check.Equal("QuestReward:Coins:50:daily-20260101-1,QuestReward:Gems:2:daily-20260101-1", string.Join(",", after.Ledger.Recent.TakeLast(2).Select(t => $"{t.Reason}:{t.Currency}:{t.Amount}:{t.Source}")), "ledgered as QuestReward");
        var replay = Check.Ok(await seasons.ClaimQuestAsync(world.PlayerId, key, before.Revision, DailyQuest, CancellationToken.None), "the same key again");
        Check.Equal(SpecJson.Serialize(claimed), SpecJson.Serialize(replay), "a replay returns the stored answer");
        Check.Equal(after.Revision, world.State().Revision, "and changes nothing");
        Check.Fails(await seasons.ClaimQuestAsync(world.PlayerId, world.NextKey("again"), after.Revision, DailyQuest, CancellationToken.None), GameErrorCode.AlreadyClaimed, "a second claim");
        Check.True(SeasonEngine.IsComplete(Quest(world.State(), MonthlyQuest)), "the points completed the EarnSeasonPoints quest");

        await ClaimEverythingAsync(world);
        var final = world.State();
        Check.Equal("35 1 True", $"{final.Season.Points} {string.Join("+", final.Season.ClaimedTiers)} {final.Season.CompletionClaimed}", "points, tier and completion");
        Check.Equal("spec-relic Spec Relic Title", $"{final.Relics.Single().RelicId} {final.Relics.Single().DisplayName} {final.Relics.Single().Kind}", "the relic");
        Check.Fails(await seasons.ClaimTierAsync(world.PlayerId, world.NextKey("tier"), final.Revision, 1, CancellationToken.None), GameErrorCode.AlreadyClaimed, "a tier twice");
        Check.Fails(await seasons.ClaimTierAsync(world.PlayerId, world.NextKey("tier"), final.Revision, 2, CancellationToken.None), GameErrorCode.NotReady, "a tier above the points");
        Check.Fails(await seasons.ClaimTierAsync(world.PlayerId, world.NextKey("tier"), final.Revision, 3, CancellationToken.None), GameErrorCode.ValidationFailed, "a tier that does not exist");
        Check.Fails(await seasons.ClaimCompletionAsync(world.PlayerId, world.NextKey("done"), final.Revision, CancellationToken.None), GameErrorCode.AlreadyClaimed, "completion twice");
        Check.Equal(1, world.State().Relics.Count, "one relic only");
        Check.True(final.Ledger.Recent.Any(t => t.Reason == LedgerReasons.SeasonReward && t.Source == "spec-jan:completion"), "the completion reward is ledgered as SeasonReward");
        await ExpectAuditIntactAsync(world);

        world.Clock.Set(At(2026, 3, 5));
        Check.Fails(await seasons.ClaimTierAsync(world.PlayerId, world.NextKey("late"), final.Revision, 1, CancellationToken.None), GameErrorCode.FeatureUnavailable, "no claims between seasons");
    }

    [Spec("SEA-07", "The login collection earns one piece per daily claim day and pays its set once; attacks and PERFECT hits advance quests for the attacker only")]
    public static void CollectionAndAttacks()
    {
        var active = ConfigCases.Shipped;
        var season = Definition(January, "2026-01-01T00:00:00Z", "2026-02-01T00:00:00Z");
        var state = SeasonEngine.AfterDailyClaim(Fresh("player_c"), active, season, At(2026, 1, 1, 8));
        state = SeasonEngine.AfterDailyClaim(state, active, season, At(2026, 1, 1, 20));
        Check.Equal(1, state.Season.CollectionDays.Count, "one piece per day");
        Check.Fails(SeasonClaims.Collection(state, active, season, "coll-key-1", At(2026, 1, 1, 21)), GameErrorCode.NotReady, "an incomplete set");
        for (int day = 2; day <= 5; day++)
        {
            state = SeasonEngine.AfterDailyClaim(state, active, season, At(2026, 1, day));
        }

        Check.Equal("2026-01-01,2026-01-02,2026-01-03", string.Join(",", state.Season.CollectionDays), "never more pieces than the set has");
        var paid = Check.Ok(SeasonClaims.Collection(state, active, season, "coll-key-2", At(2026, 1, 5)), "the complete set");
        Check.Equal("100 1", $"{paid.State.Balance(Currencies.Coins)} {paid.State.Balance(Currencies.Gems)}", "the set reward");
        Check.True(paid.State.Ledger.Recent.All(t => t.Reason == LedgerReasons.LoginCollection), "ledgered as LoginCollection");
        Check.Fails(SeasonClaims.Collection(paid.State, active, season, "coll-key-3", At(2026, 1, 5)), GameErrorCode.AlreadyClaimed, "the set twice");
        Check.Equal(SpecJson.Serialize(state), SpecJson.Serialize(SeasonEngine.AfterDailyClaim(state, active, null, At(2026, 1, 6))), "no season, no piece");

        var battleRules = active.Seasons! with
        {
            QuestSlots = new QuestSlots { Daily = 2, Weekly = 0, Monthly = 0 },
            QuestTemplates =
            [
                new QuestTemplate("spec-attacks", QuestKinds.Attacks, QuestPeriods.Daily, "Perform {target} attacks", 3, 3, 10),
                new QuestTemplate("spec-perfect", QuestKinds.PerfectHits, QuestPeriods.Daily, "Achieve {target} PERFECT hits", 2, 2, 10),
            ],
        };
        var battle = active with { Seasons = battleRules };
        var fighter = SeasonEngine.Tick(Fresh("player_f"), battle, season, At(2026, 1, 3));
        fighter = SeasonEngine.AfterAttack(fighter, Attack(TimingZones.Perfect), AttackRoles.Attacker, battle, season, At(2026, 1, 3, 1));
        fighter = SeasonEngine.AfterAttack(fighter, Attack(TimingZones.Good), AttackRoles.Attacker, battle, season, At(2026, 1, 3, 2));
        fighter = SeasonEngine.AfterAttack(fighter, Attack(TimingZones.Perfect), AttackRoles.Defender, battle, season, At(2026, 1, 3, 3));
        Check.Equal("spec-attacks:2,spec-perfect:1", string.Join(",", fighter.Season.Quests.OrderBy(q => q.TemplateId).Select(q => $"{q.TemplateId}:{q.Progress}")), "attacker progress only");
    }

    [Spec("SEA-08", "The leaderboard ranks the current season's players by points, ties by earlier reach then player id; practice rivals stay outside the real ranks")]
    public static async Task Leaderboard()
    {
        var t0 = At(2026, 1, 2);
        var ranked = SeasonLeaderboard.Rank(
        [
            new SeasonStanding("player_b", 50, t0.AddHours(10)),
            new SeasonStanding("player_d", 50, t0.AddHours(9)),
            new SeasonStanding("player_c", 50, t0.AddHours(9)),
            new SeasonStanding("player_e", 80, t0.AddHours(12)),
            new SeasonStanding("player_a", 50, null),
        ]);
        Check.Equal("1:player_e,2:player_c,3:player_d,4:player_b,5:player_a", string.Join(",", ranked.Select(r => $"{r.Rank}:{r.Standing.PlayerId}")), "points, then earlier reach, then id");

        using var world = SeasonWorld();
        world.Clock.Set(t0.AddHours(20));
        var template = world.State();
        foreach (var (id, points, reached, seasonId) in new[]
        {
            ("player_b", 50L, t0.AddHours(10), January),
            ("player_c", 50L, t0.AddHours(9), January),
            ("player_d", 50L, t0.AddHours(9), January),
            ("player_e", 80L, t0.AddHours(12), January),
            ("player_old", 500L, t0, "spec-dec"),
            ("player_zero", 0L, t0, January),
        })
        {
            var other = template with { PlayerId = id, Season = new SeasonProgress { SeasonId = seasonId, Points = points, PointsReachedAt = reached } };
            await world.Host.Repository.SaveAsync(new PlayerDocument(PlayerDocument.CurrentSchemaVersion, other, []), null, CancellationToken.None);
        }

        string bad = world.Host.FileRepository!.StatePath("player_bad");
        Directory.CreateDirectory(Path.GetDirectoryName(bad)!);
        File.WriteAllText(bad, "not json");

        var board = Check.Ok(await world.Host.Seasons.CurrentAsync(world.PlayerId, false, CancellationToken.None), "the leaderboard").Leaderboard;
        Check.Equal(3, board.Size, "the configured size");
        Check.Equal(
            $"1:{SeasonFeature.PlayerLabel("player_e")}:80,2:{SeasonFeature.PlayerLabel("player_c")}:50,3:{SeasonFeature.PlayerLabel("player_d")}:50",
            string.Join(",", board.Entries.Select(e => $"{e.Rank}:{e.Name}:{e.Points}")),
            "the top three of the current season");
        Check.Equal("5 You 0 True 5", $"{board.You.Rank} {board.You.Name} {board.You.Points} {board.You.IsYou} {board.Players}", "the requester's own rank; other seasons, zero points and unreadable files are skipped");
        Check.Empty(board.PracticeRivals, "no practice rivals with real players");

        var practice = Check.Ok(await world.Host.Seasons.CurrentAsync(world.PlayerId, true, CancellationToken.None), "single-player mode").Leaderboard;
        Check.Equal(SpecJson.Serialize(board.Entries), SpecJson.Serialize(practice.Entries), "practice rivals never change the real ranks");
        Check.Equal("Practice A,Practice B", string.Join(",", practice.PracticeRivals.Select(r => r.Name).Order(StringComparer.Ordinal)), "the labelled practice rivals");
        Check.True(practice.PracticeRivals.All(r => r.Points >= 2 * 5 && r.Points <= 2 * 9), "points per started season day within the configured range");
        Check.Equal(SpecJson.Serialize(practice.PracticeRivals), SpecJson.Serialize(Check.Ok(await world.Host.Seasons.CurrentAsync(world.PlayerId, true, CancellationToken.None), "again").Leaderboard.PracticeRivals), "deterministic rivals");
    }

    [Spec("SEA-09", "Invalid or overlapping season files and invalid season rules refuse the start with a clear message; no folder means no season")]
    public static void CatalogRefusesInvalid()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5, start: false);
        string directory = Path.Combine(world.ConfigDirectory, FileSeasonCatalog.DirectoryName);
        var none = new FileSeasonCatalog(world.ConfigDirectory);
        Check.True(none.All.Count == 0 && none.Current(TestWorld.Epoch) is null, "no folder, no season");

        Directory.CreateDirectory(directory);
        Check.Equal(0, new FileSeasonCatalog(world.ConfigDirectory).All.Count, "an empty folder, no season");
        WriteSeason(world, Season(January, "2026-01-01T00:00:00Z", "2026-02-01T00:00:00Z"));
        var cases = new (string What, Action Write, string Expected)[]
        {
            ("overlapping seasons", () => WriteSeason(world, Season("spec-overlap", "2026-01-15T00:00:00Z", "2026-02-15T00:00:00Z")), "overlaps"),
            ("an unknown theme", () => WriteSeason(world, Edit(Season(February, "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"), s => s["themeId"] = "casino")), "themeId"),
            ("a file named after another id", () => WriteSeason(world, Season(February, "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"), "other.json"), "must be named"),
            ("an unknown member", () => WriteSeason(world, Edit(Season(February, "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"), s => s["price"] = 5)), "could not be read"),
            ("a local time", () => WriteSeason(world, Edit(Season(February, "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"), s => s["startsAt"] = "2026-02-01T00:00:00+02:00")), "UTC"),
            ("an end before the start", () => WriteSeason(world, Season(February, "2026-03-01T00:00:00Z", "2026-02-01T00:00:00Z")), "endsAt"),
            ("a link to an unknown season", () => WriteSeason(world, Edit(Season(February, "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"), s => s["linkedFrom"] = new JsonObject { ["seasonId"] = "nope", ["displayName"] = "x" })), "linkedFrom"),
            ("a reward that is not Coins or Gems", () => WriteSeason(world, Edit(Season(February, "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"), s => s["completion"]!["rewards"]![0]!["rewardType"] = "Charge")), "rewardType"),
            ("a descending track", () => WriteSeason(world, Edit(Season(February, "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"), s => s["track"]![1]!["points"] = 10)), "previous tier"),
            ("a missing relic", () => WriteSeason(world, Edit(Season(February, "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"), s => s.Remove("relic"))), "relic"),
        };
        foreach (var c in cases)
        {
            foreach (string file in Directory.GetFiles(directory).Where(f => !f.EndsWith(January + ".json", StringComparison.Ordinal)))
            {
                File.Delete(file);
            }

            c.Write();
            var refused = Check.Throws<ConfigLoadException>(() => _ = new FileSeasonCatalog(world.ConfigDirectory), c.What);
            Check.True(refused.Message.Contains(c.Expected, StringComparison.Ordinal), $"{c.What}: the message names the problem: {refused.Message}");
        }

        Check.Throws<ConfigLoadException>(world.Restart, "the host refuses to start with an invalid season file");

        var provider = new FileGameConfigProvider(RepoPaths.ConfigDirectory);
        var v5 = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, "game-config.v5.json")))!.AsObject();
        var rules = new (string What, Action<JsonObject> Edit, string Path)[]
        {
            ("a stone unlocked later", s => s["questTemplates"]![0]!["stoneIds"] = new JsonArray("Freeze"), "seasons.questTemplates[0].stoneIds"),
            ("minStones on a stone quest", s => s["questTemplates"]![0]!["minStones"] = 3, "seasons.questTemplates[0].minStones"),
            ("a reversed target range", s => s["questTemplates"]![0]!["maxTarget"] = 1, "seasons.questTemplates[0].maxTarget"),
            ("slots without templates", s => s["questTemplates"] = new JsonArray(), "seasons.questTemplates"),
            ("an unknown member", s => s["seasonPass"] = true, "seasons"),
        };
        foreach (var rule in rules)
        {
            var edited = v5.DeepClone().AsObject();
            rule.Edit(edited["seasons"]!.AsObject());
            ConfigCases.ExpectIssue(provider.ValidateDocument(edited.ToJsonString(), "spec"), rule.Path, rule.What);
        }

        var noBattle = v5.DeepClone().AsObject();
        noBattle.Remove("battle");
        foreach (var stone in noBattle["stones"]!.AsArray().Where(s => s!["id"]!.GetValue<string>() is "Attack" or "Shield"))
        {
            stone!["enabled"] = false;
        }

        ConfigCases.ExpectIssue(provider.ValidateDocument(noBattle.ToJsonString(), "spec"), "seasons.questTemplates[4].kind", "an attack quest without battles");
    }

    [Spec("SEA-10", "HTTP: GET /api/v1/season/current returns the season and the leaderboard, bootstrap carries meta.season; the claims need an Idempotency-Key and strict bodies")]
    public static async Task SeasonOverHttp()
    {
        using var world = SeasonWorld(start: false);
        await using var server = await TestServer.StartAsync(world);
        var boot = await server.BootstrapAsync();
        var meta = boot["meta"]!["season"]!;
        Check.Equal($"{January} frozen-kingdom 3 0", $"{meta["seasonId"]} {meta["themeId"]} {meta["quests"]!.AsArray().Count} {meta["points"]}", "bootstrap's compact season view");
        Check.True(meta["leaderboard"] is null, "bootstrap has no leaderboard");

        var current = await server.Client.GetAsync("/api/v1/season/current");
        string body = await current.Content.ReadAsStringAsync();
        Check.Equal(200, (int)current.StatusCode, "season/current " + body);
        var json = JsonNode.Parse(body)!;
        Check.Equal($"{January} 1 You 2", $"{json["season"]!["seasonId"]} {json["leaderboard"]!["you"]!["rank"]} {json["leaderboard"]!["you"]!["name"]} {json["leaderboard"]!["practiceRivals"]!.AsArray().Count}", "the season, your rank and the practice rivals of the local mode");

        string claim = "/api/v1/season/quest/claim";
        long revision = boot["revision"]!.GetValue<long>();
        string payload = new JsonObject { ["expectedRevision"] = revision, ["questId"] = DailyQuest }.ToJsonString();
        var noKey = await server.SendAsync(() => server.PostAsync(claim, payload, null));
        Check.Equal("400 ValidationFailed", $"{noKey.Status} {ErrorCode(noKey.Body)}", "a claim without an Idempotency-Key");
        var extra = await server.SendAsync(() => server.PostAsync(claim, new JsonObject { ["expectedRevision"] = revision, ["questId"] = DailyQuest, ["points"] = 999 }.ToJsonString(), "sea10-extra"));
        Check.Equal(400, extra.Status, "a claim naming its own points");
        var early = await server.SendAsync(() => server.PostAsync(claim, payload, "sea10-early"));
        Check.Equal("422 NotReady", $"{early.Status} {ErrorCode(early.Body)}", "an unfinished quest");
        var tier = await server.SendAsync(() => server.PostAsync("/api/v1/season/track/claim", new JsonObject { ["expectedRevision"] = revision, ["tier"] = "1" }.ToJsonString(), "sea10-tier"));
        Check.Equal(400, tier.Status, "a tier that is not an integer");
        foreach (string path in new[] { "/api/v1/season/collection/claim", "/api/v1/season/complete/claim" })
        {
            var notYet = await server.SendAsync(() => server.PostAsync(path, new JsonObject { ["expectedRevision"] = revision }.ToJsonString(), "sea10-" + path.Split('/')[4]));
            Check.Equal("422 NotReady", $"{notYet.Status} {ErrorCode(notYet.Body)}", path);
        }

        world.Clock.Set(At(2026, 3, 10));
        var between = await server.Client.GetAsync("/api/v1/season/current");
        Check.Equal("422 FeatureUnavailable", $"{(int)between.StatusCode} {ErrorCode(await between.Content.ReadAsStringAsync())}", "no season running");
        Check.True((await server.BootstrapAsync())["meta"]!["season"] is null, "bootstrap hides the season between seasons");
    }

    [Spec("SEA-11", "SeasonStarted and SeasonEnding are queued once per season; the season engine is off without the seasons section")]
    public static void NoticesOnce()
    {
        var active = ConfigCases.Shipped;
        var season = Definition(January, "2026-01-01T00:00:00Z", "2026-02-01T00:00:00Z");
        var started = SeasonEngine.Tick(Fresh("player_n"), active, season, At(2026, 1, 10));
        Check.True(started.Season.StartNotified && !started.Season.EndingNotified, "started, not ending yet");
        var ending = SeasonEngine.Tick(started, active, season, At(2026, 1, 30, 1));
        Check.True(ending.Season.EndingNotified, "ending within the configured hours");
        Check.Equal(SpecJson.Serialize(ending), SpecJson.Serialize(SeasonEngine.Tick(ending, active, season, At(2026, 1, 30, 2))), "nothing is queued twice");
        var off = active with { Seasons = null };
        Check.Equal(SpecJson.Serialize(Fresh("player_n")), SpecJson.Serialize(SeasonEngine.Tick(Fresh("player_n"), off, season, At(2026, 1, 10))), "no seasons section, no season progress");
        Check.True(SeasonViews.Build(started, off, season, At(2026, 1, 10)) is null, "and no season view");
    }

    private static TestWorld SeasonWorld(bool start = true)
    {
        var world = TestWorld.Create(SimpleSeasonRules, start: false);
        WriteSeason(world, Season(January, "2026-01-01T00:00:00Z", "2026-02-01T00:00:00Z"));
        WriteSeason(world, Season(February, "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"));
        if (start)
        {
            world.Restart();
        }

        return world;
    }

    /// <summary>v5 with one controlled quest per period: a one-stone TOPPLE (daily), Gold stones (weekly) and 25 points (monthly).</summary>
    private static void SimpleSeasonRules(JsonObject config)
    {
        ConfigEdit.UseV5(config);
        config["seasons"] = JsonNode.Parse("""
            {
              "leaderboardSize": 3,
              "endingSoonHours": 48,
              "questSlots": { "daily": 1, "weekly": 1, "monthly": 1 },
              "questTemplates": [
                { "id": "spec-topple", "kind": "ToppleWithStones", "period": "Daily", "description": "Complete {target} TOPPLEs with at least {minStones} stones", "minTarget": 1, "maxTarget": 1, "minStones": 1, "points": 25, "rewards": [ { "rewardType": "Coins", "amount": 50 }, { "rewardType": "Gems", "amount": 2 } ] },
                { "id": "spec-gold", "kind": "CollectStones", "period": "Weekly", "description": "Collect {target} {stone} stones", "minTarget": 1000, "maxTarget": 1000, "points": 40, "stoneIds": [ "Gold" ] },
                { "id": "spec-points", "kind": "EarnSeasonPoints", "period": "Monthly", "description": "Earn {target} season points", "minTarget": 25, "maxTarget": 25, "points": 10 }
              ],
              "practiceRivals": { "names": [ "Practice A", "Practice B" ], "minPointsPerDay": 5, "maxPointsPerDay": 9 }
            }
            """);
    }

    /// <summary>A season file: 3 collection pieces, tiers at 20 and 100 points, completion at 25 points with a relic.</summary>
    private static JsonObject Season(string id, string startsAt, string endsAt) => new()
    {
        ["id"] = id,
        ["displayName"] = "Spec " + id,
        ["themeId"] = "frozen-kingdom",
        ["startsAt"] = startsAt,
        ["endsAt"] = endsAt,
        ["collection"] = new JsonObject
        {
            ["displayName"] = "Spec pieces",
            ["pieces"] = new JsonArray(Piece(1), Piece(2), Piece(3)),
            ["rewards"] = new JsonArray(Amount(Currencies.Coins, 100), Amount(Currencies.Gems, 1)),
        },
        ["track"] = new JsonArray(
            new JsonObject { ["points"] = 20, ["rewards"] = new JsonArray(Amount(Currencies.Coins, 40)) },
            new JsonObject { ["points"] = 100, ["rewards"] = new JsonArray(Amount(Currencies.Gems, 2)) }),
        ["completion"] = new JsonObject { ["points"] = 25, ["rewards"] = new JsonArray(Amount(Currencies.Coins, 300)) },
        ["relic"] = new JsonObject { ["id"] = "spec-relic", ["displayName"] = "Spec Relic", ["kind"] = RelicKinds.Title },
    };

    private static SeasonDefinition Definition(string id, string startsAt, string endsAt)
    {
        var report = FileSeasonCatalog.Parse(Season(id, startsAt, endsAt).ToJsonString(), "spec", out var season);
        Check.True(report.IsValid, "spec season: " + ConfigCases.Format(report.Issues));
        return season!;
    }

    private static JsonObject Piece(int n) => new() { ["id"] = $"piece-{n}", ["displayName"] = $"Piece {n}" };

    private static JsonObject Amount(string currency, long amount) => new() { ["rewardType"] = currency, ["amount"] = amount };

    private static JsonObject Edit(JsonObject season, Action<JsonObject> edit)
    {
        edit(season);
        return season;
    }

    private static void WriteSeason(TestWorld world, JsonObject season, string? fileName = null)
    {
        string directory = Path.Combine(world.ConfigDirectory, FileSeasonCatalog.DirectoryName);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, fileName ?? season["id"]!.GetValue<string>() + ".json"), season.ToJsonString());
    }

    private static PlayerState Fresh(string playerId) =>
        PlayerFactory.Create(playerId, "seq_spec", ConfigCases.Shipped, TestWorld.Epoch);

    /// <summary>A state with permanent progress everywhere the season must not touch.</summary>
    private static PlayerState PermanentRich(PlayerState state) => state with
    {
        Wallet = [new RewardAmount(Currencies.Coins, 123_456), new RewardAmount(Currencies.Gems, 789)],
        Machine = new MachineState { Tracks = [new TrackLevel("reward-engine", 9), new TrackLevel("capacity", 4)] },
        Empire = new EmpireState { Buildings = [new BuildingLevel("palace", 5)], PrestigeTier = 3, WorldIndex = 2 },
        Progression = state.Progression with { Level = 4, LifetimeCharge = 9_999 },
        Relics = [new Relic("old-relic", "spec-dec", "Old Relic", TestWorld.Epoch.AddDays(-5))],
    };

    private static DateTimeOffset At(int year, int month, int day, int hour = 0) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    private static QuestInstance Quest(PlayerState state, string questId) =>
        state.Season.Quests.FirstOrDefault(q => q.QuestId == questId) ?? throw new SpecFailedException($"quest {questId} not found in {string.Join(",", state.Season.Quests.Select(q => q.QuestId))}");

    private static List<QuestInstance> Of(PlayerState state, string period) => state.Season.Quests.Where(q => q.Period == period).ToList();

    private static AttackResult Attack(string zone) =>
        new("session", zone, 10_000, 500, 5_000, 1, 0, 10_000, 10_000, 100, 100, 0, 0, false, TestWorld.Epoch);

    private static async Task<ToppleRun> PlayAndToppleAsync(TestWorld world, int stones)
    {
        await world.PlaceManyAsync(stones);
        var topple = Check.Ok(await world.ToppleAsync(mode: AnimationModes.Skip), "topple");
        return await world.Host.Repository.LoadRunAsync(world.PlayerId, topple.RunId, CancellationToken.None) ?? throw new SpecFailedException("run file missing");
    }

    /// <summary>Completes and claims the daily and monthly quests (35 points), tier 1 and the completion (relic).</summary>
    private static async Task ClaimEverythingAsync(TestWorld world)
    {
        var seasons = world.Host.Seasons;
        if (!world.State().Season.Quests.Any(q => q.QuestId == DailyQuest && SeasonEngine.IsComplete(q)))
        {
            await PlayAndToppleAsync(world, 6);
        }

        foreach (string questId in new[] { DailyQuest, MonthlyQuest })
        {
            if (!Quest(world.State(), questId).Claimed)
            {
                Check.Ok(await seasons.ClaimQuestAsync(world.PlayerId, world.NextKey("quest"), world.State().Revision, questId, CancellationToken.None), "claim " + questId);
            }
        }

        Check.Ok(await seasons.ClaimTierAsync(world.PlayerId, world.NextKey("tier"), world.State().Revision, 1, CancellationToken.None), "claim tier 1");
        var completion = Check.Ok(await seasons.ClaimCompletionAsync(world.PlayerId, world.NextKey("done"), world.State().Revision, CancellationToken.None), "claim the completion");
        Check.True(completion.Relic is { RelicId: "spec-relic" }, "the completion grants the relic");
    }

    private static async Task ExpectAuditIntactAsync(TestWorld world)
    {
        var audit = await world.Host.AuditVerifier.VerifyAsync(world.PlayerId, CancellationToken.None);
        Check.True(audit.IsIntact, "audit: " + string.Join("; ", audit.Issues.Select(i => i.ToString())));
    }

    private static string ErrorCode(string body) =>
        JsonNode.Parse(body)?["error"]?["code"]?.GetValue<string>() ?? "(none)";
}
