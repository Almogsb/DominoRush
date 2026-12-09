namespace DominoRush.Domain;

// MetaTick and MetaEvents call these hooks; the four signatures are fixed. Hooks never change an audited balance
// (wallet, turns, Charge, progression, Legacy, Freeze bank, battle): rewards are claimed by intents (SeasonClaims).

/// <summary>Season rollover, quest generation and quest and collection progress (continuation spec 6, 7).</summary>
public static class SeasonEngine
{
    /// <summary>
    /// Starts the running season's progress when the stored one belongs to another season (or none), refreshes daily and
    /// weekly quests when their period changed, and queues SeasonStarted and SeasonEnding once each. Idempotent: ticking
    /// a ticked state changes nothing. Between seasons the stored progress is kept as it is.
    /// </summary>
    public static PlayerState Tick(PlayerState state, GameConfig active, SeasonDefinition? season, DateTimeOffset now)
    {
        if (active.Seasons is not { } rules || season is null || !season.IsRunning(now))
        {
            return state;
        }

        var progress = state.Season;
        bool changed = false;
        var quests = progress.Quests.ToList();
        if (!string.Equals(progress.SeasonId, season.Id, StringComparison.Ordinal))
        {
            // A new season: every seasonal value starts over; Machine, Empire, wallet and Relics are other members.
            progress = new SeasonProgress { SeasonId = season.Id };
            quests = [.. QuestGenerator.Generate(active, rules, state.PlayerId, season.Id, QuestPeriods.Monthly, QuestGenerator.SeasonKey)];
            changed = true;
        }

        string daily = QuestGenerator.DailyKey(now);
        if (progress.DailyKey != daily)
        {
            quests.RemoveAll(q => q.Period == QuestPeriods.Daily);
            quests.AddRange(QuestGenerator.Generate(active, rules, state.PlayerId, season.Id, QuestPeriods.Daily, daily));
            progress = progress with { DailyKey = daily };
            changed = true;
        }

        string weekly = QuestGenerator.WeeklyKey(now);
        if (progress.WeeklyKey != weekly)
        {
            quests.RemoveAll(q => q.Period == QuestPeriods.Weekly);
            quests.AddRange(QuestGenerator.Generate(active, rules, state.PlayerId, season.Id, QuestPeriods.Weekly, weekly));
            progress = progress with { WeeklyKey = weekly };
            changed = true;
        }

        if (!changed && progress.StartNotified && (progress.EndingNotified || !EndingSoon(season, rules, now)))
        {
            return state;
        }

        progress = progress with
        {
            Quests = quests.OrderBy(q => QuestPeriods.Order(q.Period)).ThenBy(q => q.QuestId, StringComparer.Ordinal).ToList(),
        };
        state = state with { Season = progress };
        if (!progress.StartNotified)
        {
            state = NotificationQueue.Push(state, active, NotificationTypes.SeasonStarted, $"{season.DisplayName} has begun", "A new monthly adventure: fresh quests, a reward track and a new collection.", now);
            state = state with { Season = state.Season with { StartNotified = true } };
        }

        if (!state.Season.EndingNotified && EndingSoon(season, rules, now))
        {
            state = NotificationQueue.Push(state, active, NotificationTypes.SeasonEnding, $"{season.DisplayName} is ending soon", "Claim your completed quests and season rewards before the season ends.", now);
            state = state with { Season = state.Season with { EndingNotified = true } };
        }

        return state;
    }

    /// <summary>Stones collected, TOPPLEs with enough stones, chain reactions and shields of the committed run.</summary>
    public static PlayerState AfterTopple(PlayerState state, ToppleRun run, GameConfig active, SeasonDefinition? season, DateTimeOffset now)
    {
        if (Running(ref state, active, season, now) is null)
        {
            return state;
        }

        int shields = run.Battle is { } battle ? Math.Max(0, battle.ShieldsAfter - battle.ShieldsBefore) : 0;
        return Advance(state, active, now, quest => quest.Kind switch
        {
            QuestKinds.CollectStones => run.Stones.Count(s => string.Equals(s.DefinitionId, quest.StoneId, StringComparison.Ordinal)),
            QuestKinds.ToppleWithStones => run.Stones.Count >= (quest.MinStones ?? 1) ? 1 : 0,
            QuestKinds.ChainReactions => run.Reactions.Count,
            QuestKinds.CollectShields => shields,
            _ => 0,
        });
    }

    /// <summary>Attacks made and PERFECT hits count for the attacker only.</summary>
    public static PlayerState AfterAttack(PlayerState state, AttackResult result, string role, GameConfig active, SeasonDefinition? season, DateTimeOffset now)
    {
        if (role != AttackRoles.Attacker || Running(ref state, active, season, now) is null)
        {
            return state;
        }

        return Advance(state, active, now, quest => quest.Kind switch
        {
            QuestKinds.Attacks => 1,
            QuestKinds.PerfectHits => result.TimingZone == TimingZones.Perfect ? 1 : 0,
            _ => 0,
        });
    }

    /// <summary>The monthly login collection: a daily gift claim earns one piece per UTC day until the set is complete.</summary>
    public static PlayerState AfterDailyClaim(PlayerState state, GameConfig active, SeasonDefinition? season, DateTimeOffset now)
    {
        if (Running(ref state, active, season, now) is not { Collection: { } collection })
        {
            return state;
        }

        string day = now.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var days = state.Season.CollectionDays;
        if (days.Count >= collection.Pieces.Count || days.Contains(day, StringComparer.Ordinal))
        {
            return state;
        }

        return state with { Season = state.Season with { CollectionDays = [.. days, day] } };
    }

    /// <summary>Adds <paramref name="points"/> to the points quests (EarnSeasonPoints) after a quest claim.</summary>
    public static PlayerState AfterPoints(PlayerState state, long points, GameConfig active, DateTimeOffset now) =>
        points <= 0 ? state : Advance(state, active, now, quest => quest.Kind == QuestKinds.EarnSeasonPoints ? points : 0);

    public static bool EndingSoon(SeasonDefinition season, SeasonRules rules, DateTimeOffset now) =>
        now >= season.EndsAt - TimeSpan.FromHours(rules.EndingSoonHours);

    public static bool IsComplete(QuestInstance quest) => quest.Progress >= quest.Target;

    /// <summary>The running season after the tick, or null when seasons are off or none is running.</summary>
    private static SeasonDefinition? Running(ref PlayerState state, GameConfig active, SeasonDefinition? season, DateTimeOffset now)
    {
        if (active.Seasons is null || season is null || !season.IsRunning(now))
        {
            return null;
        }

        state = Tick(state, active, season, now);
        return season;
    }

    private static PlayerState Advance(PlayerState state, GameConfig active, DateTimeOffset now, Func<QuestInstance, long> amount)
    {
        bool changed = false;
        var completed = new List<QuestInstance>();
        var quests = new List<QuestInstance>(state.Season.Quests.Count);
        foreach (var quest in state.Season.Quests)
        {
            long gained = quest.Claimed || IsComplete(quest) ? 0 : amount(quest);
            if (gained <= 0)
            {
                quests.Add(quest);
                continue;
            }

            var next = quest with { Progress = Math.Min(quest.Target, quest.Progress + gained) };
            if (IsComplete(next))
            {
                next = next with { CompletedAt = now };
                completed.Add(next);
            }

            quests.Add(next);
            changed = true;
        }

        if (!changed)
        {
            return state;
        }

        state = state with { Season = state.Season with { Quests = quests } };
        foreach (var quest in completed)
        {
            state = NotificationQueue.Push(state, active, NotificationTypes.QuestCompleted, "Quest completed", $"{quest.Description}: claim {quest.Points} season points.", now);
        }

        return state;
    }
}
