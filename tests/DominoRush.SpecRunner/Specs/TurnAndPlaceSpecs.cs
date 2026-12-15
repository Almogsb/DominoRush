using System.Globalization;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

internal static class TurnSpecs
{
    private static readonly DateTimeOffset T0 = TestWorld.Epoch;

    [Spec("TURN-01", "Exactly 179 seconds gives no new turn")]
    public static async Task NoTurnAt179Seconds()
    {
        var wallet = new TurnWallet(10, 30, 180, T0);
        var regenerated = TurnMath.Regenerate(wallet, T0.AddSeconds(179));
        Check.Equal(10, regenerated.Current, "turns after 179 s");
        Check.Equal(T0, regenerated.LastRegenerationAt, "anchor after 179 s");

        using var world = TestWorld.Create(c => c["turns"]!["startingTurns"] = 10);
        world.Clock.Advance(TimeSpan.FromSeconds(179));
        Check.Equal(10, (await world.BootstrapAsync()).TurnWallet.Current, "bootstrap turns after 179 s");
    }

    [Spec("TURN-02", "180 seconds gives exactly one turn and the anchor moves by whole intervals")]
    public static async Task OneTurnAt180Seconds()
    {
        var wallet = new TurnWallet(10, 30, 180, T0);
        var at180 = TurnMath.Regenerate(wallet, T0.AddSeconds(180));
        Check.Equal(11, at180.Current, "turns after 180 s");
        Check.Equal(T0.AddSeconds(180), at180.LastRegenerationAt, "anchor after 180 s");

        var at359 = TurnMath.Regenerate(wallet, T0.AddSeconds(359));
        Check.Equal(11, at359.Current, "turns after 359 s");
        Check.Equal(T0.AddSeconds(180), at359.LastRegenerationAt, "partial progress kept (no drift)");
        Check.Equal(T0.AddSeconds(360), TurnMath.NextTurnAt(at359), "next turn after 359 s");
        Check.Equal(12, TurnMath.Regenerate(at359, T0.AddSeconds(360)).Current, "turns after 360 s");

        using var world = TestWorld.Create(c => c["turns"]!["startingTurns"] = 10);
        world.Clock.Advance(TimeSpan.FromSeconds(180));
        var view = (await world.BootstrapAsync()).TurnWallet;
        Check.Equal(11, view.Current, "bootstrap turns after 180 s");
        Check.Equal(T0.AddSeconds(360), view.NextTurnAt, "bootstrap next turn");
    }

    [Spec("TURN-03", "A long absence never exceeds capacity")]
    public static async Task NeverExceedsCapacity()
    {
        var wallet = new TurnWallet(3, 30, 180, T0);
        var later = T0.AddDays(10);
        var regenerated = TurnMath.Regenerate(wallet, later);
        Check.Equal(30, regenerated.Current, "turns after 10 days");
        Check.True(regenerated.LastRegenerationAt <= later && regenerated.LastRegenerationAt > later.AddSeconds(-180), "anchor within the last interval");
        Check.Equal(0L, (regenerated.LastRegenerationAt - T0).Ticks % TimeSpan.FromSeconds(180).Ticks, "anchor moved by whole intervals");
        Check.Equal<DateTimeOffset?>(null, TurnMath.NextTurnAt(regenerated), "a full wallet has no next turn");

        using var world = TestWorld.Create(c => c["turns"]!["startingTurns"] = 3);
        world.Clock.Advance(TimeSpan.FromDays(365));
        var view = (await world.BootstrapAsync()).TurnWallet;
        Check.Equal(30, view.Current, "bootstrap turns after a year");
        Check.Equal<DateTimeOffset?>(null, view.NextTurnAt, "bootstrap next turn when full");
        Check.Ok(await world.PlaceAsync(), "place after a long absence");
        Check.Equal(29, world.State().TurnWallet.Current, "no banked turns beyond capacity");
    }

    [Spec("TURN-04", "A clock moving backwards gives no negative credit and no corruption")]
    public static async Task ClockBackwards()
    {
        var wallet = new TurnWallet(10, 30, 180, T0);
        Check.Equal(wallet, TurnMath.Regenerate(wallet, T0.AddHours(-1)), "regeneration with an earlier clock");

        using var world = TestWorld.Create();
        Check.Ok(await world.PlaceAsync(), "first place");
        world.Clock.Set(T0.AddDays(-1));
        Check.Equal(29, (await world.BootstrapAsync()).TurnWallet.Current, "turns with the clock moved back");
        Check.Ok(await world.PlaceAsync(), "place with the clock moved back");
        var state = world.State();
        Check.Equal(28, state.TurnWallet.Current, "turns after that place");
        Check.Equal(T0, state.TurnWallet.LastRegenerationAt, "regeneration anchor unchanged");
        Check.Empty(StateInvariants.Check(state), "invariants");
        world.Clock.Set(T0.AddSeconds(180));
        Check.Equal(29, (await world.BootstrapAsync()).TurnWallet.Current, "regeneration resumes from the stored anchor");
    }

    [Spec("TURN-05", "Restart restores the same regeneration state and reads persist nothing")]
    public static async Task RestartKeepsRegeneration()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(3);
        world.Clock.Advance(TimeSpan.FromSeconds(200));
        byte[] bytes = world.StateBytes();
        var before = (await world.BootstrapAsync()).TurnWallet;
        Check.True(bytes.AsSpan().SequenceEqual(world.StateBytes()), "bootstrap does not write state");
        world.Restart();
        var after = (await world.BootstrapAsync()).TurnWallet;
        Check.Equal(before, after, "turn wallet after restart");
        Check.Equal(28, after.Current, "27 turns plus one regenerated");
        Check.Equal(T0.AddSeconds(360), after.NextTurnAt, "next turn after restart");
    }

    [Spec("TURN-06", "Bonus turns may exceed capacity; free regeneration only adds while below capacity and never reduces the wallet")]
    public static void BonusTurnsAboveCapacity()
    {
        var bonus = new TurnWallet(230, 30, 180, T0);
        var afterHours = TurnMath.Regenerate(bonus, T0.AddHours(3));
        Check.Equal(230, afterHours.Current, "regeneration never reduces bonus turns");
        Check.Equal<DateTimeOffset?>(null, TurnMath.NextTurnAt(afterHours), "no free turn is due above capacity");

        var state = PlayerFactory.Create("player_bonus", "seq_bonus", ConfigCases.Shipped, T0) with { TurnWallet = bonus };
        Check.Empty(StateInvariants.Check(state), "a wallet above capacity is valid");

        var spent = bonus with { Current = 25, LastRegenerationAt = T0.AddHours(3) };
        var regenerated = TurnMath.Regenerate(spent, T0.AddHours(3).AddSeconds(180));
        Check.Equal(26, regenerated.Current, "free regeneration resumes below capacity");
    }
}

internal static class PlaceSpecs
{
    [Spec("PLACE-01", "PLACE consumes exactly one turn and persists exactly one contiguous stone")]
    public static async Task ConsumesOneTurn()
    {
        using var world = TestWorld.Create();
        for (int i = 0; i < 3; i++)
        {
            var before = world.State();
            var response = Check.Ok(await world.PlaceAsync(), $"place {i}");
            var after = world.State();
            Check.Equal(before.TurnWallet.Current - 1, after.TurnWallet.Current, "turns");
            Check.Equal(before.ActiveSequence.Stones.Count + 1, after.ActiveSequence.Stones.Count, "stones");
            Check.Equal(i, response.PlacedStone.Position, "position");
            Check.Equal(before.Revision + 1, after.Revision, "revision");
            Check.Equal(after.Revision, response.Revision, "response revision");
            Check.Equal(after.TurnWallet.Current, response.TurnWallet.Current, "response turns");
            Check.True(before.Wallet.SequenceEqual(after.Wallet), "PLACE never grants rewards");
            Check.Empty(StateInvariants.Check(after), "invariants");
        }

        Check.Equal("v1", world.State().ActiveSequence.ConfigVersion, "the first PLACE stamps the config version");
    }

    [Spec("PLACE-02", "Without turns PLACE is rejected and nothing changes")]
    public static async Task NoTurnsNoChange()
    {
        using var world = TestWorld.Create(c => c["turns"]!["startingTurns"] = 1);
        Check.Ok(await world.PlaceAsync(), "the last turn");
        byte[] bytes = world.StateBytes();
        var error = Check.Fails(await world.PlaceAsync(), GameErrorCode.NoTurnsAvailable, "place without turns");
        Check.True(error.Details is not null && error.Details.ContainsKey("nextTurnAt"), "the error says when the next turn comes");
        Check.True(bytes.AsSpan().SequenceEqual(world.StateBytes()), "state file unchanged");
        world.Clock.Advance(TimeSpan.FromSeconds(180));
        Check.Ok(await world.PlaceAsync(), "place after regeneration");
    }

    [Spec("PLACE-03", "Retry with the same key and payload returns the same stone and revision")]
    public static async Task RetryReturnsSameResponse()
    {
        using var world = TestWorld.Create();
        var first = Check.Ok(await world.PlaceAsync("retry-key-1", 1), "first");
        var second = Check.Ok(await world.PlaceAsync("retry-key-1", 1), "retry");
        Check.Equal(SpecJson.Serialize(first), SpecJson.Serialize(second), "retry response");
        world.Clock.Advance(TimeSpan.FromMinutes(30));
        world.Restart();
        var third = Check.Ok(await world.PlaceAsync("retry-key-1", 1), "retry after restart");
        Check.Equal(SpecJson.Serialize(first), SpecJson.Serialize(third), "retry response after restart");
        var state = world.State();
        Check.Equal(1, state.ActiveSequence.Stones.Count, "one stone persisted");
        Check.Equal(2L, state.Revision, "one revision step");
        Check.Equal(29, state.TurnWallet.Current, "one turn consumed");
    }

    [Spec("PLACE-04", "The same key with a different payload is a conflict")]
    public static async Task SameKeyDifferentPayloadConflicts()
    {
        using var world = TestWorld.Create();
        Check.Ok(await world.PlaceAsync("conflict-key", 1), "first");
        byte[] bytes = world.StateBytes();
        Check.Fails(await world.PlaceAsync("conflict-key", 2), GameErrorCode.IdempotencyKeyConflict, "same key, other revision");
        var state = world.State();
        var topple = await world.Host.ToppleSequence.ExecuteAsync(world.PlayerId, new ToppleCommand("conflict-key", state.Revision, state.ActiveSequence.SequenceId, AnimationModes.Normal), CancellationToken.None);
        Check.Fails(topple, GameErrorCode.IdempotencyKeyConflict, "same key used for TOPPLE");
        Check.True(bytes.AsSpan().SequenceEqual(world.StateBytes()), "conflicts change nothing");
    }

    [Spec("PLACE-05", "The stone draw respects unlock levels and weights")]
    public static async Task DrawRespectsUnlocksAndWeights()
    {
        using (var world = TestWorld.Create(c => ConfigEdit.Stone(c, "Gem")["unlockLevel"] = 2))
        {
            await world.PlaceManyAsync(30);
            Check.False(world.State().ActiveSequence.Stones.Any(s => s.DefinitionId == "Gem"), "a locked Gem is never drawn");
            var config = world.Host.Configs.Active;
            Check.False(PlaceRules.EligibleStones(config, 1).Any(s => s.Id == "Gem"), "Gem not eligible at level 1");
            Check.True(PlaceRules.EligibleStones(config, 2).Any(s => s.Id == "Gem"), "Gem eligible at level 2");
        }

        var eligible = PlaceRules.EligibleStones(ConfigCases.Shipped, 1);
        var factory = new HmacRandomStreamFactory(TestWorld.DefaultKey);
        var counts = eligible.ToDictionary(s => s.Id, _ => 0);
        const int draws = 100_000;
        for (int i = 0; i < draws; i++)
        {
            var stream = factory.Create(PlaceRules.RandomPurpose, PlaceRules.RandomContextId(SpecData.PlayerId, "seq_draw", i));
            counts[WeightedDraw.Pick(eligible, s => s.Weight, stream).Id]++;
        }

        long totalWeight = eligible.Sum(s => (long)s.Weight);
        foreach (var stone in eligible)
        {
            double expected = (double)stone.Weight / totalWeight;
            double actual = (double)counts[stone.Id] / draws;
            Check.True(Math.Abs(expected - actual) < 0.01, string.Create(CultureInfo.InvariantCulture, $"{stone.Id}: expected share {expected:P1}, got {actual:P2}"));
        }

        Measurements.Record("PLACE-05", string.Join(", ", eligible.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Id} {(double)counts[s.Id] / draws:P2} (weight {s.Weight})"))) + " over 100,000 draws");
    }

    [Spec("PLACE-06", "A stale expectedRevision is a conflict and changes nothing")]
    public static async Task StaleRevisionConflicts()
    {
        using var world = TestWorld.Create();
        Check.Ok(await world.PlaceAsync(), "first");
        byte[] bytes = world.StateBytes();
        var error = Check.Fails(await world.PlaceAsync(expectedRevision: 1), GameErrorCode.RevisionConflict, "stale revision");
        Check.Equal(2L, Convert.ToInt64(error.Details!["currentRevision"], CultureInfo.InvariantCulture), "current revision reported");
        Check.True(bytes.AsSpan().SequenceEqual(world.StateBytes()), "unchanged");
    }

    [Spec("PLACE-07", "The technical maximum sequence length is enforced")]
    public static async Task TechnicalMaximum()
    {
        using var world = TestWorld.Create(c =>
        {
            c["sequence"]!["maxTechnicalLength"] = 3;
            c["sequence"]!["minimumQualifyingLength"] = 2;
        });
        await world.PlaceManyAsync(3);
        byte[] bytes = world.StateBytes();
        Check.Fails(await world.PlaceAsync(), GameErrorCode.SequenceFull, "fourth stone");
        Check.True(bytes.AsSpan().SequenceEqual(world.StateBytes()), "unchanged");
    }

    [Spec("PLACE-08", "A retry after the idempotency window is refused by the revision check and never applied twice")]
    public static async Task RetryAfterWindowIsSafe()
    {
        using var world = TestWorld.Create(start: false);
        world.IdempotencyRetention = 2;
        world.Restart();
        Check.Ok(await world.PlaceAsync("window-key-1", 1), "first");
        await world.PlaceManyAsync(2);
        Check.False(world.Document().Idempotency.Any(r => r.Key == "window-key-1"), "the first record left the window");
        int stones = world.State().ActiveSequence.Stones.Count;
        Check.Fails(await world.PlaceAsync("window-key-1", 1), GameErrorCode.RevisionConflict, "late retry");
        Check.Equal(stones, world.State().ActiveSequence.Stones.Count, "nothing applied twice");
    }
}
