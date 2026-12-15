using System.Globalization;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.SpecRunner;

/// <summary>Daily gift and login streak (continuation spec 6) and the in-app notification queue (continuation spec 10).</summary>
internal static class DailySpecs
{
    private const string ClaimPath = "/api/v1/daily/claim";
    private const string ReadPath = "/api/v1/notifications/read";

    private static readonly DateTimeOffset Noon = TestWorld.Epoch.AddHours(12);

    [Spec("DAY-01", "The 7-day cycle escalates day by day, grants the configured Coins, Gems and day-7 chest through the ledger, and restarts at day 1 after day 7")]
    public static async Task CycleProgression()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        var rules = world.Host.Context.Configs.Active.Daily!;
        world.Clock.Set(Noon);
        long coins = Balance(world.State(), Currencies.Coins);
        long gems = Balance(world.State(), Currencies.Gems);
        for (int day = 1; day <= 8; day++)
        {
            var answer = Check.Ok(await ClaimAsync(world), $"claim on day {day}");
            int expectedDay = (day - 1) % 7 + 1;
            var config = rules.Days[expectedDay - 1];
            Check.Equal(expectedDay, answer.Day, $"cycle day of claim {day}");
            Check.Equal((long)day, answer.Streak, $"streak after claim {day}");
            Check.Equal(Text(config.TotalRewards()), Text(answer.Granted), $"rewards of day {expectedDay}");
            Check.Equal(config.Chest?.DisplayName, answer.ChestName, $"chest of day {expectedDay}");
            coins += config.TotalRewards().Where(r => r.RewardType == Currencies.Coins).Sum(r => r.Amount);
            gems += config.TotalRewards().Where(r => r.RewardType == Currencies.Gems).Sum(r => r.Amount);
            Check.Equal(coins, Balance(world.State(), Currencies.Coins), $"Coins after claim {day}");
            Check.Equal(gems, Balance(world.State(), Currencies.Gems), $"Gems after claim {day}");
            world.Clock.Advance(TimeSpan.FromDays(1));
        }

        Check.Equal("Coins=1000,Gems=10", Text(rules.Days[6].TotalRewards()), "the v5 day 7 includes its chest");
        var gifts = world.State().Ledger.Recent.Where(t => t.Reason == LedgerReasons.DailyGift).ToList();
        Check.Equal(8 + 3, gifts.Count, "one DailyGift transaction per currency and claim (Gems on days 3, 5 and 7)");
        var view = DailyViews.Build(world.State(), world.Host.Context.Configs.Active, world.Clock.UtcNow)!;
        Check.Equal("2 Claimed,Today,Upcoming,Upcoming,Upcoming,Upcoming,Upcoming", $"{view.TodayDay} {string.Join(",", view.Days.Select(d => d.Status))}", "the calendar after the restart");
        Check.True(view.CanClaim && view.StreakContinues && view.Streak == 8, "the streak goes on through the restart");
        await ExpectIntactAsync(world);
    }

    [Spec("DAY-02", "Missing up to streakGraceDays days keeps the streak and records the grace; a longer gap restarts the streak at day 1")]
    public static async Task GraceAndReset()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        world.Clock.Set(Noon);
        Check.Ok(await ClaimAsync(world), "day 1");
        world.Clock.Advance(TimeSpan.FromDays(2));
        var preview = DailyViews.Build(world.State(), world.Host.Context.Configs.Active, world.Clock.UtcNow)!;
        Check.Equal("2 1 True False", $"{preview.TodayDay} {preview.MissedDays} {preview.StreakContinues} {preview.StreakBroken}", "the view announces the grace day");
        var graced = Check.Ok(await ClaimAsync(world), "after one missed day");
        Check.Equal("2 2 1 False", $"{graced.Day} {graced.Streak} {graced.GraceDaysUsed} {graced.StreakReset}", "the grace keeps the streak");
        Check.Equal(1, world.State().Daily.GraceUsed, "the grace use is recorded");

        world.Clock.Advance(TimeSpan.FromDays(3));
        var broken = DailyViews.Build(world.State(), world.Host.Context.Configs.Active, world.Clock.UtcNow)!;
        Check.Equal("1 2 False True 0", $"{broken.TodayDay} {broken.MissedDays} {broken.StreakContinues} {broken.StreakBroken} {broken.Streak}", "two missed days are more than the grace");
        var reset = Check.Ok(await ClaimAsync(world), "after two missed days");
        Check.Equal("1 1 0 True", $"{reset.Day} {reset.Streak} {reset.GraceDaysUsed} {reset.StreakReset}", "the streak restarts at day 1");
        var daily = world.State().Daily;
        Check.Equal("1 0 1 3", $"{daily.StreakDay} {daily.GraceUsed} {daily.Streak} {daily.TotalClaims}", "the stored streak");
        await ExpectIntactAsync(world);
    }

    [Spec("DAY-03", "One claim per server day: a second claim is AlreadyClaimed until the reset hour starts the next day")]
    public static async Task OneClaimPerServerDay()
    {
        using var world = TestWorld.Create(c =>
        {
            ConfigEdit.UseV5(c);
            c["daily"]!["resetHour"] = 6;
        });
        world.Clock.Set(TestWorld.Epoch.AddHours(1));
        var first = Check.Ok(await ClaimAsync(world), "01:00 belongs to the previous server day");
        Check.Equal("2025-12-31", world.State().Daily.LastClaimDate, "the server day before the reset hour");
        Check.Equal(TestWorld.Epoch.AddHours(6), first.NextClaimAt, "the next claim opens at the reset hour");
        world.Clock.Set(TestWorld.Epoch.AddHours(6).AddTicks(-1));
        var error = Check.Fails(await ClaimAsync(world), GameErrorCode.AlreadyClaimed, "just before the reset hour");
        Check.True(error.Details is not null && error.Details.ContainsKey("nextClaimAt"), "the error tells when the next claim opens");
        long revision = world.State().Revision;
        world.Clock.Set(TestWorld.Epoch.AddHours(6));
        var second = Check.Ok(await ClaimAsync(world), "at the reset hour");
        Check.Equal("2 2026-01-01", $"{second.Day} {world.State().Daily.LastClaimDate}", "a new server day");
        Check.Equal(revision + 1, world.State().Revision, "the refused claim committed nothing");
        Check.Fails(await ClaimAsync(world), GameErrorCode.AlreadyClaimed, "again the same day");
    }

    [Spec("DAY-04", "A retried claim returns the stored answer and grants once: one DailyGift transaction per currency; the audit stays intact")]
    public static async Task IdempotentClaim()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        world.Clock.Set(Noon);
        await EditAsync(world, s => s with { Daily = new DailyRewardState { StreakDay = 2, LastClaimDate = "2025-12-31", Streak = 2, TotalClaims = 2 } });
        long revision = world.State().Revision;
        string key = world.NextKey("daily");
        var first = Check.Ok(await world.Host.Daily.ClaimAsync(world.PlayerId, key, revision, CancellationToken.None), "the claim");
        var wallet = world.State().Wallet;
        world.Clock.Advance(TimeSpan.FromMinutes(5));
        var retry = Check.Ok(await world.Host.Daily.ClaimAsync(world.PlayerId, key, revision, CancellationToken.None), "the retry");
        Check.Equal(SpecJson.Serialize(first), SpecJson.Serialize(retry), "the retry gets the stored answer");
        Check.Equal(revision + 1, world.State().Revision, "one commit");
        Check.Equal(Text(wallet), Text(world.State().Wallet), "granted once");
        var transactions = world.State().Ledger.Recent.Where(t => t.IdempotencyKey == key).ToList();
        Check.Equal("Coins:100:DailyGift,Gems:2:DailyGift", string.Join(",", transactions.Select(t => $"{t.Currency}:{t.Amount}:{t.Reason}")), "one DailyGift transaction per currency of day 3");
        Check.Fails(await world.Host.Daily.ClaimAsync(world.PlayerId, key, revision + 1, CancellationToken.None), GameErrorCode.IdempotencyKeyConflict, "the key with another request");
        await ExpectIntactAsync(world);
    }

    [Spec("DAY-05", "Gift turns settle regeneration first and are added in full even above capacity: the answer reports what was given")]
    public static async Task TurnsMayExceedCapacity()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        world.Clock.Set(Noon);
        var wallet = world.State().TurnWallet;
        long interval = wallet.RegenerationIntervalSeconds;
        await EditAsync(world, s => s with
        {
            Daily = new DailyRewardState { StreakDay = 1, LastClaimDate = "2025-12-31", Streak = 1, TotalClaims = 1 },
            TurnWallet = wallet with { Current = wallet.Capacity - 10, LastRegenerationAt = Noon.AddSeconds(-4 * interval) },
        });
        var answer = Check.Ok(await ClaimAsync(world), "day 2 (5 turns) after 4 regenerated turns");
        Check.Equal("5 5", $"{answer.TurnsOffered} {answer.TurnsGranted}", "all 5 turns are given");
        Check.Equal(wallet.Capacity - 1, world.State().TurnWallet.Current, "6 free after regeneration, 5 given");
        Check.Equal(Noon, world.State().TurnWallet.LastRegenerationAt, "regeneration settled before the gift");

        world.Clock.Advance(TimeSpan.FromDays(1));
        Check.Ok(await ClaimAsync(world), "day 3 has no turns");
        world.Clock.Advance(TimeSpan.FromDays(1));
        await EditAsync(world, s => s with { TurnWallet = s.TurnWallet with { Current = s.TurnWallet.Capacity - 3, LastRegenerationAt = world.Clock.UtcNow } });
        answer = Check.Ok(await ClaimAsync(world), "day 4 (10 turns) with 3 free");
        Check.Equal("10 10", $"{answer.TurnsOffered} {answer.TurnsGranted}", "the gift adds all 10 turns");
        Check.Equal(world.State().TurnWallet.Capacity + 7, world.State().TurnWallet.Current, "the bonus leaves the wallet above capacity");
        Check.Equal(answer.TurnWallet.Current, world.State().TurnWallet.Current, "the answer shows the wallet");
        await ExpectIntactAsync(world);
    }

    [Spec("DAY-06", "The daily and notification sections are validated (exactly 7 days, positive Coins and Gems only, hours 0-23, caps >= 0); without a daily section the claim is FeatureUnavailable")]
    public static async Task ValidationAndFeatureOff()
    {
        Check.True(ConfigCases.Validate(ConfigEdit.UseV5).IsValid, "the shipped v5 config is valid");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => { ConfigEdit.UseV5(c); c["daily"]!["days"]!.AsArray().RemoveAt(6); }), "daily", "six days");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => { ConfigEdit.UseV5(c); Day(c, 0)["rewards"]![0]!["amount"] = 0; }), "daily", "a zero amount");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => { ConfigEdit.UseV5(c); Day(c, 0)["rewards"]![0]!["rewardType"] = "Rubies"; }), "daily.days[0].rewards[0].rewardType", "an unknown reward type");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => { ConfigEdit.UseV5(c); Day(c, 1)["day"] = 3; }), "daily.days[1].day", "days out of order");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => { ConfigEdit.UseV5(c); Day(c, 0).Remove("rewards"); }), "daily.days[0]", "a day without rewards");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => { ConfigEdit.UseV5(c); c["daily"]!["resetHour"] = 24; }), "resetHour", "reset hour 24");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => { ConfigEdit.UseV5(c); c["daily"]!["surprise"] = 1; }), "daily", "an unknown daily field");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => { ConfigEdit.UseV5(c); c["notifications"]!["quietHours"]!["startHour"] = 24; }), "notifications", "quiet hour 24");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c => { ConfigEdit.UseV5(c); c["notifications"]!["defaultMaxPerType"] = -1; }), "notifications", "a negative cap");
        ConfigCases.ExpectIssue(ConfigCases.Validate(c =>
        {
            ConfigEdit.UseV5(c);
            c["notifications"]!["perType"]!.AsArray().Add(new JsonObject { ["type"] = "StreakAtRisk", ["maxPerDay"] = 3 });
        }), "notifications.perType", "a type capped twice");

        using var world = TestWorld.Create(ConfigEdit.UseV4);
        Check.Fails(await ClaimAsync(world), GameErrorCode.FeatureUnavailable, "the v4 config has no daily gift");
        var boot = await world.BootstrapAsync();
        Check.True(boot.Meta is { Daily: null, Notifications: null }, "and bootstrap hides both features");
    }

    [Spec("DAY-07", "Over HTTP: POST /api/v1/daily/claim answers 200, 422 AlreadyClaimed the second time and 400 without an Idempotency-Key; bootstrap carries meta.daily and meta.notifications")]
    public static async Task ClaimOverHttp()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5, start: false);
        world.Clock.Set(Noon);
        await using var server = await TestServer.StartAsync(world);
        var boot = await server.BootstrapAsync();
        var daily = boot["meta"]!["daily"]!;
        Check.Equal("7 1 true", $"{daily["days"]!.AsArray().Count} {daily["todayDay"]} {Lower(daily["canClaim"])}", "the daily view");
        var inbox = boot["meta"]!["notifications"]!;
        Check.Equal("120", inbox["breakReminderMinutes"]!.ToJsonString(), "the break reminder");
        Check.True(inbox["items"]!.AsArray().Any(i => i!["type"]!.GetValue<string>() == NotificationTypes.DailyGiftAvailable), "the gift reminder is shown by the tick");
        long revision = boot["revision"]!.GetValue<long>();

        var missingKey = await server.SendAsync(() => server.PostAsync(ClaimPath, Revision(revision), null));
        Check.Equal("400 ValidationFailed", $"{missingKey.Status} {ErrorCode(missingKey.Body)}", "no Idempotency-Key");
        var claimed = await server.SendAsync(() => server.PostAsync(ClaimPath, Revision(revision), "day07-claim"));
        Check.Equal(200, claimed.Status, "the claim " + claimed.Body);
        var answer = JsonNode.Parse(claimed.Body)!;
        Check.Equal($"{revision + 1} 1 1 Coins=50", $"{answer["revision"]} {answer["day"]} {answer["streak"]} {string.Join(",", answer["granted"]!.AsArray().Select(g => $"{g!["rewardType"]}={g["amount"]}"))}", "the answer");
        var again = await server.SendAsync(() => server.PostAsync(ClaimPath, Revision(revision + 1), "day07-claim-again"));
        Check.Equal("422 AlreadyClaimed", $"{again.Status} {ErrorCode(again.Body)}", "the second claim the same day");
        var extra = await server.SendAsync(() => server.PostAsync(ClaimPath, "{\"expectedRevision\":" + (revision + 1) + ",\"day\":7}", "day07-extra"));
        Check.Equal(400, extra.Status, "the client cannot choose the day");

        boot = await server.BootstrapAsync();
        Check.Equal("false true", $"{Lower(boot["meta"]!["daily"]!["canClaim"])} {Lower(boot["meta"]!["daily"]!["claimedToday"])}", "the view after the claim");
        var items = boot["meta"]!["notifications"]!["items"]!.AsArray();
        Check.True(items.Count > 0 && items.All(i => i!["type"]!.GetValue<string>() != NotificationTypes.DailyGiftAvailable || i["read"]!.GetValue<bool>()), "the claim marked the gift reminder read");
        var read = await server.SendAsync(() => server.PostAsync(ReadPath, Revision(revision + 1), "day07-read"));
        Check.Equal(200, read.Status, "mark all read " + read.Body);
        Check.Equal("0", JsonNode.Parse(read.Body)!["unread"]!.ToJsonString(), "nothing unread");
        var unknown = await server.SendAsync(() => server.PostAsync(ReadPath, "{\"expectedRevision\":" + (revision + 2) + ",\"notificationId\":\"ntf-999\"}", "day07-read-unknown"));
        Check.Equal("404 NotFound", $"{unknown.Status} {ErrorCode(unknown.Body)}", "an unknown notification");
        var get = await server.Client.GetAsync("/api/v1/daily");
        Check.Equal(200, (int)get.StatusCode, "GET /api/v1/daily");
    }

    [Spec("NOT-01", "Push applies the per-type caps (default and per type) and the per-day cap; the counters restart on the next server day")]
    public static void TypeAndDayCaps()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        var active = world.Host.Context.Configs.Active;
        var state = world.State();
        for (int i = 0; i < 3; i++)
        {
            state = NotificationQueue.Push(state, active, NotificationTypes.Attacked, "Attacked", "x", Noon);
            state = NotificationQueue.Push(state, active, NotificationTypes.DailyGiftAvailable, "Gift", "x", Noon);
        }

        Check.Equal("Attacked:2,DailyGiftAvailable:1", Counts(state), "2 per type by default, 1 for the gift");
        var tight = active with { Notifications = active.Notifications! with { MaxPerDay = 4 } };
        foreach (string type in new[] { "QuestCompleted", "SeasonEnding", "ShieldConsumed" })
        {
            state = NotificationQueue.Push(state, tight, type, type, "x", Noon);
        }

        Check.Equal(4, state.Notifications.Items.Count, "the per-day cap over all types");
        var unchanged = NotificationQueue.Push(state, tight, "QuestCompleted", "q", "x", Noon.AddHours(1));
        Check.True(ReferenceEquals(unchanged, state), "a capped message changes nothing");
        state = NotificationQueue.Push(state, tight, NotificationTypes.Attacked, "Attacked", "x", Noon.AddDays(1));
        Check.Equal("5 Attacked:1", $"{state.Notifications.Items.Count} {Counts(state)}", "a new server day restarts the counters");
        var off = active with { Notifications = null };
        Check.True(ReferenceEquals(state, NotificationQueue.Push(state, off, "Attacked", "a", "b", Noon)), "no notifications section: nothing is queued");
    }

    [Spec("NOT-02", "During quiet hours (22-7 UTC, wrapping midnight) a message is queued silently: listed in the inbox, never announced, and it still counts toward the caps")]
    public static void QuietHours()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        var active = world.Host.Context.Configs.Active;
        var state = world.State();
        var times = new[] { TestWorld.Epoch.AddHours(21).AddMinutes(59), TestWorld.Epoch.AddHours(22), TestWorld.Epoch.AddHours(30).AddMinutes(59), TestWorld.Epoch.AddHours(31) };
        foreach (var time in times)
        {
            state = NotificationQueue.Push(state, active with { Notifications = active.Notifications! with { DefaultMaxPerType = 10 } }, "Attacked", "a", "b", time);
        }

        Check.Equal("False,True,True,False", string.Join(",", state.Notifications.Items.Select(i => i.Silent)), "21:59 loud, 22:00 and 06:59 silent, 07:00 loud");
        var view = NotificationViews.Build(state, active, times[^1])!;
        Check.Equal(4, view.Unread, "silent messages are unread inbox items");
        var capped = NotificationQueue.Push(world.State(), active, "Attacked", "a", "b", TestWorld.Epoch.AddHours(23));
        capped = NotificationQueue.Push(capped, active, "Attacked", "a", "b", TestWorld.Epoch.AddHours(23));
        capped = NotificationQueue.Push(capped, active, "Attacked", "a", "b", TestWorld.Epoch.AddHours(23).AddMinutes(30));
        Check.Equal(2, capped.Notifications.Items.Count, "silent messages count toward the caps");
    }

    [Spec("NOT-03", "The queue is bounded by maxItems and keeps the newest; ids are never reused")]
    public static void QueueBound()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        var active = world.Host.Context.Configs.Active;
        active = active with { Notifications = active.Notifications! with { MaxItems = 5, MaxPerDay = 100, DefaultMaxPerType = 100 } };
        var state = world.State();
        for (int i = 1; i <= 8; i++)
        {
            state = NotificationQueue.Push(state, active, "QuestCompleted", "Quest " + i.ToString(CultureInfo.InvariantCulture), "x", Noon.AddMinutes(i));
        }

        Check.Equal("ntf-4,ntf-5,ntf-6,ntf-7,ntf-8", string.Join(",", state.Notifications.Items.Select(i => i.NotificationId)), "the newest five");
        Check.Equal(8L, state.Notifications.Serial, "the serial keeps counting");
        var view = NotificationViews.Build(state, active, Noon)!;
        Check.Equal("ntf-8", view.Items[0].Id, "the inbox lists the newest first");
    }

    [Spec("NOT-04", "The read intent marks one notification or all of them, is idempotent, refuses unknown ids and changes no balance")]
    public static async Task ReadMarking()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        world.Clock.Set(Noon);
        var active = world.Host.Context.Configs.Active;
        await EditAsync(world, s =>
        {
            // Claimed today, so the meta tick of the intents adds no gift reminder.
            s = s with { Daily = new DailyRewardState { StreakDay = 1, LastClaimDate = "2026-01-01", Streak = 1, TotalClaims = 1 } };
            foreach (string type in new[] { "Attacked", "QuestCompleted", "ShieldConsumed" })
            {
                s = NotificationQueue.Push(s, active, type, type, "x", Noon.AddMinutes(-5));
            }

            return s;
        });
        var before = world.State();
        int unread = before.Notifications.Items.Count(i => !i.Read);
        string key = world.NextKey("read");
        var one = Check.Ok(await world.Host.Daily.ReadNotificationsAsync(world.PlayerId, key, before.Revision, "ntf-2", CancellationToken.None), "mark ntf-2");
        Check.Equal($"1 {unread - 1}", $"{one.Marked} {one.Unread}", "one marked");
        var retry = Check.Ok(await world.Host.Daily.ReadNotificationsAsync(world.PlayerId, key, before.Revision, "ntf-2", CancellationToken.None), "retry");
        Check.Equal(SpecJson.Serialize(one), SpecJson.Serialize(retry), "the stored answer");
        Check.True(world.State().Notifications.Items.Single(i => i.NotificationId == "ntf-2").Read, "ntf-2 is read");
        Check.Fails(await world.Host.Daily.ReadNotificationsAsync(world.PlayerId, world.NextKey("read"), world.State().Revision, "ntf-99", CancellationToken.None), GameErrorCode.NotFound, "an unknown id");
        var all = Check.Ok(await world.Host.Daily.ReadNotificationsAsync(world.PlayerId, world.NextKey("read"), world.State().Revision, null, CancellationToken.None), "mark all");
        Check.Equal(0, all.Unread, "nothing unread");
        Check.True(world.State().Notifications.Items.All(i => i.Read), "every message is read");
        var after = world.State();
        Check.Equal(Text(before.Wallet) + " " + before.TurnWallet, Text(after.Wallet) + " " + after.TurnWallet, "no balance changed");
        await ExpectIntactAsync(world);
    }

    [Spec("NOT-05", "The tick adds TurnsFull, DailyGiftAvailable and StreakAtRisk at most once per day and never changes an audited balance")]
    public static void TickMessages()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        var active = world.Host.Context.Configs.Active;
        var start = world.State();
        long interval = start.TurnWallet.RegenerationIntervalSeconds;
        var drained = start with { TurnWallet = start.TurnWallet with { Current = 0, LastRegenerationAt = Noon.AddSeconds(-interval * start.TurnWallet.Capacity) } };

        var ticked = NotificationQueue.Tick(drained, active, Noon);
        Check.Equal("TurnsFull,DailyGiftAvailable", Types(ticked), "turns became full and the gift is available");
        Check.True(ticked with { Notifications = drained.Notifications } == drained, "only the queue changed");
        var again = NotificationQueue.Tick(ticked, active, Noon.AddHours(3));
        Check.True(ReferenceEquals(again, ticked), "at most once per day");
        var nextDay = NotificationQueue.Tick(again, active, Noon.AddDays(1));
        Check.Equal("TurnsFull,DailyGiftAvailable,TurnsFull,DailyGiftAvailable", Types(nextDay), "again on the next server day");
        var full = start with { TurnWallet = start.TurnWallet with { Current = start.TurnWallet.Capacity } };
        Check.Equal("DailyGiftAvailable", Types(NotificationQueue.Tick(full, active, Noon)), "a wallet that was already full when stored is not news");

        // Grace 1: claimed on day 0, day 1 is still safe; day 2 is the last day the streak continues.
        var streak = drained with { Daily = new DailyRewardState { StreakDay = 3, LastClaimDate = "2026-01-01", Streak = 3, TotalClaims = 3 } };
        Check.False(Types(NotificationQueue.Tick(streak, active, TestWorld.Epoch.AddDays(1).AddHours(21))).Contains(NotificationTypes.StreakAtRisk, StringComparison.Ordinal), "a grace day remains: not at risk");
        Check.False(Types(NotificationQueue.Tick(streak, active, TestWorld.Epoch.AddDays(2).AddHours(19))).Contains(NotificationTypes.StreakAtRisk, StringComparison.Ordinal), "last day, before the at-risk hour");
        var risk = NotificationQueue.Tick(streak, active, TestWorld.Epoch.AddDays(2).AddHours(21));
        Check.True(Types(risk).Contains(NotificationTypes.StreakAtRisk, StringComparison.Ordinal), "last day after 20:00: at risk");
        Check.False(risk.Notifications.Items.Last().Silent, "21:00 is before the quiet hours");
        Check.True(ReferenceEquals(risk, NotificationQueue.Tick(risk, active, TestWorld.Epoch.AddDays(2).AddHours(23))), "once per day");
        Check.True(risk with { Notifications = streak.Notifications } == streak, "the streak itself is untouched");
        Check.True(ReferenceEquals(drained, NotificationQueue.Tick(drained, active with { Notifications = null }, Noon)), "no notifications section: no tick");
    }

    private static Task<GameResult<DailyClaimResponse>> ClaimAsync(TestWorld world) =>
        world.Host.Daily.ClaimAsync(world.PlayerId, world.NextKey("daily"), world.State().Revision, CancellationToken.None);

    private static async Task EditAsync(TestWorld world, Func<PlayerState, PlayerState> edit)
    {
        var document = (await world.Host.Repository.LoadAsync(world.PlayerId, CancellationToken.None))!;
        long revision = document.State.Revision;
        var state = edit(document.State) with { Revision = revision + 1 };
        await world.Host.Repository.SaveAsync(document with { State = state }, revision, CancellationToken.None);
    }

    private static async Task ExpectIntactAsync(TestWorld world)
    {
        var report = await world.Host.AuditVerifier.VerifyAsync(world.PlayerId, CancellationToken.None);
        Check.True(report.IsIntact, "audit: " + string.Join("; ", report.Issues.Select(i => $"{i.Code} {i.Message}")));
    }

    private static JsonObject Day(JsonObject config, int index) => config["daily"]!["days"]![index]!.AsObject();

    private static long Balance(PlayerState state, string currency) => state.Wallet.FirstOrDefault(b => b.RewardType == currency)?.Amount ?? 0;

    private static string Text(IEnumerable<RewardAmount> amounts) => string.Join(",", amounts.Where(a => a.Amount != 0).Select(a => $"{a.RewardType}={a.Amount}"));

    private static string Counts(PlayerState state) => string.Join(",", state.Notifications.SentToday.Select(c => $"{c.Type}:{c.Count}"));

    private static string Types(PlayerState state) => string.Join(",", state.Notifications.Items.Select(i => i.Type));

    private static string Revision(long revision) => "{\"expectedRevision\":" + revision.ToString(CultureInfo.InvariantCulture) + "}";

    private static string Lower(JsonNode? node) => node!.ToJsonString();

    private static string ErrorCode(string body) => JsonNode.Parse(body)?["error"]?["code"]?.GetValue<string>() ?? "?";
}
