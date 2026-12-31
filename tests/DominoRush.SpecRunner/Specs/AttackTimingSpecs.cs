using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>The line's attack side game: Stoke timing, Elo, real-rival ordering and cooldowns.</summary>
internal static class AttackTimingSpecs
{
    private static GameConfig V15 => ConfigCases.Repo.Find("v15") ?? throw new InvalidOperationException("v15 is installed.");

    [Spec("ATK-01", "A line attack is judged on the Stoke bar: the target is PERFECT, no tap is a MISS, an early tap is refused and an expired session times out")]
    public static void StokeJudgesTheAttack()
    {
        var config = V15;
        var rules = config.Battle!;
        var stoke = config.Stoke!;
        int seed = FindSeed(stoke, rules.Timing.MinReactionMs + 100);
        int target = StokeMath.TargetMs(seed, stoke);
        var createdAt = TestWorld.Epoch;
        var session = new AttackSession(
            "atk_spec", new AttackCharge("charge_spec", 1, "knock_spec", createdAt),
            new AttackTarget(AttackTargetKinds.Player, "player_rival", "Rival", 1),
            0, 1, BattleMath.PatternOf(1, rules.Timing), createdAt, createdAt.AddSeconds(5), AttackSessionStatus.Open)
        {
            TimingMode = AttackTimingModes.Stoke,
            StokeSeed = seed,
            BaseReward = 100,
            TargetRating = 1000,
        };

        var perfect = Check.Ok(BattleMath.JudgeStoke(session, target, createdAt.AddMilliseconds(target + 20), rules, stoke), "perfect");
        Check.Equal(TimingZones.Perfect, perfect.TimingZone, "the exact target is PERFECT");
        Check.Equal(20_000, perfect.TimingBonusBasisPoints, "PERFECT is x2");
        Check.True(perfect.AttackerReward >= 200, "PERFECT at least doubles the base reward");

        var miss = Check.Ok(BattleMath.JudgeStoke(session, null, createdAt.AddMilliseconds(target + 20), rules, stoke), "miss");
        Check.Equal(TimingZones.Miss, miss.TimingZone, "no tap is a MISS");
        Check.Equal(10_000, miss.TimingBonusBasisPoints, "MISS is x1");
        Check.False(miss.TimedOut, "the session is still open");

        var early = BattleMath.JudgeStoke(session, 1, createdAt.AddMilliseconds(20), rules, stoke);
        Check.Fails(early, GameErrorCode.InvalidTiming, "a sub-human tap is refused");

        var expired = Check.Ok(BattleMath.JudgeStoke(session, null, createdAt.AddSeconds(6), rules, stoke), "expired");
        Check.True(expired.TimedOut, "an expired session times out");
        Check.Equal(TimingZones.Miss, expired.TimingZone, "an expired session is a MISS");
    }

    [Spec("ATK-02", "Elo is zero-sum around equal ratings, moves K points and clamps the damage score to [0,1]")]
    public static void EloIsZeroSum()
    {
        Check.Equal(12, RatingMath.Delta(1000, 1000, 1.0, 24), "a win at equal rating gains K/2");
        Check.Equal(-12, RatingMath.Delta(1000, 1000, 0.0, 24), "a loss at equal rating loses K/2");
        Check.True(RatingMath.Delta(1400, 1000, 1.0, 24) is > 0 and < 12, "a favourite gains less");
        Check.True(RatingMath.Delta(1000, 1400, 1.0, 24) is > 12, "an underdog gains more");
        Check.Equal(0.0, RatingMath.Score(-5, 100), "negative damage clamps to 0");
        Check.Equal(1.0, RatingMath.Score(500, 100), "over-max damage clamps to 1");
        Check.Equal(0.5, RatingMath.Score(50, 100), "half damage is 0.5");
    }

    [Spec("ATK-03", "Rivals are real players ordered by rating within the band; a cooldown hides a target, and a revenge target leads the list")]
    public static async Task RivalOrderingAndCooldown()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        var active = world.Host.Configs.Active;
        foreach (var (id, rating) in new[] { ("player_a", 1000), ("player_b", 900), ("player_c", 1300) })
        {
            var state = PlayerFactory.Create(id, "seq_" + id, active, TestWorld.Epoch) with
            {
                Line = LineState.Initial("line_" + id, id + "-seed", TestWorld.Epoch),
                Tower = TowerState.Initial(active.Tower!, TestWorld.Epoch),
                Battle = new BattleState { Rating = rating },
            };
            await world.Host.FileRepository!.SaveAsync(new PlayerDocument(PlayerDocument.CurrentSchemaVersion, state, []), null, CancellationToken.None);
        }

        var document = world.Document();
        var mine = document.State with
        {
            Line = LineState.Initial("line_me", "my-seed", TestWorld.Epoch),
            Tower = TowerState.Initial(active.Tower!, TestWorld.Epoch),
            Battle = document.State.Battle with
            {
                Rating = 1000,
                Cooldowns = [new TargetCooldown("player_b", TestWorld.Epoch.AddHours(1))],
                Log =
                [
                    new AttackLogEntry("atk_old", AttackRoles.Defender, AttackTargetKinds.Player, "player_c", "player_c", TestWorld.Epoch.AddMinutes(-5), TimingZones.Great, 0, 0),
                ],
            },
        };
        await world.Host.FileRepository!.SaveAsync(document with { State = mine }, document.State.Revision, CancellationToken.None);

        var rivals = Check.Ok(await world.Host.Battle.RivalsAsync(world.PlayerId, CancellationToken.None), "rivals");
        Check.Equal(2, rivals.Rivals.Count, "the cooldown removes one of three real rivals");
        Check.Equal("player_c", rivals.Rivals[0].TargetId, "the revenge target leads");
        Check.True(rivals.Rivals[0].Revenge, "the revenge flag is set");
        Check.True(rivals.Rivals[0].RevengeOf is not null, "the revenge session is offered");
        Check.False(rivals.Rivals.Any(r => r.TargetId == "player_b"), "the cooldown hides its target");
        Check.Equal("player_a", rivals.Rivals[1].TargetId, "the closest rating follows revenge");
    }

    private static int FindSeed(StokeRules stoke, int minimum)
    {
        for (int seed = 0; seed < 10_000; seed++)
        {
            if (StokeMath.TargetMs(seed, stoke) >= minimum)
            {
                return seed;
            }
        }

        throw new InvalidOperationException("No Stoke seed found.");
    }
}
