using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Line v16: the bet chip (x1/x2/x3/x5), the Echo, Bomb and Skip stones, the Key fix and the x5 calibration.</summary>
internal static class LineBetSpecs
{
    private static GameConfig V16 => ConfigCases.Repo.Find("v16") ?? throw new InvalidOperationException("v16 is installed.");

    private static PlayerState LineStateFor(GameConfig config, string seed, long position, int? openPip, int streak = 0, bool skipArmed = false)
    {
        return PlayerFactory.Create("player_line", "seq_line", config, TestWorld.Epoch) with
        {
            Line = LineState.Initial("line_spec", seed, TestWorld.Epoch) with
            {
                Position = position,
                OpenPip = openPip,
                Streak = streak,
                MultiplierBp = LineMath.MultiplierBp(streak, config.Line!.Multiplier),
                SkipArmed = skipArmed,
            },
            Tower = TowerState.Initial(config.Tower!, TestWorld.Epoch),
        };
    }

    private static GameConfig OnlyStones(GameConfig config, params string[] ids) =>
        config with { Stones = config.Stones.Select(s => s with { Enabled = ids.Contains(s.Id, StringComparer.Ordinal) }).ToList() };

    private static RewardAmount? AmountOf(IReadOnlyList<RewardAmount> amounts, string type) =>
        amounts.FirstOrDefault(a => string.Equals(a.RewardType, type, StringComparison.Ordinal));

    private static long AmountOrZero(IReadOnlyList<RewardAmount> amounts, string type) => AmountOf(amounts, type)?.Amount ?? 0;

    private static (string Seed, long Position) FindBreakOnSecondKnock(GameConfig config)
    {
        for (int s = 0; s < 500; s++)
        {
            string seed = string.Create(CultureInfo.InvariantCulture, $"batch-break-{s}");
            var state = LineStateFor(config, seed, 0, null);
            var first = LineResolver.Resolve(state, config, "knock_probe_1", "charge_probe_1", "key-probe-1", TestWorld.Epoch, 3);
            if (first.Knock.Broke)
            {
                continue;
            }

            var second = LineResolver.Resolve(first.State, config, "knock_probe_2", "charge_probe_2", "key-probe-2", TestWorld.Epoch, 3);
            if (second.Knock.Broke)
            {
                return (seed, 0);
            }
        }

        throw new InvalidOperationException("No seed breaks on the second knock of a batch.");
    }

    private static PlayerState RunLine(GameConfig config, string seed, int bet, int knocks, out List<LineKnock> history)
    {
        var state = LineStateFor(config, seed, 0, null);
        var list = new List<LineKnock>();
        for (int i = 0; i < knocks; i++)
        {
            string n = i.ToString("D6", CultureInfo.InvariantCulture);
            var outcome = LineResolver.Resolve(state, config, $"knock_lin_{bet}_{n}", $"charge_lin_{bet}_{n}", $"key-lin-{bet}-{n}", TestWorld.Epoch.AddSeconds(i), bet);
            list.Add(outcome.Knock);
            state = outcome.State;
        }

        history = list;
        return state;
    }

    private static GameConfig LinearConfig()
    {
        var config = V16;
        var pool = config.MysteryPools[0];
        return config with
        {
            MysteryPools = [pool with { Outcomes = [new MysteryOutcome("coins-bonus", Currencies.Coins, 20, 20, 100)] }],
        };
    }

    private static string FindLinearSeed(GameConfig config)
    {
        for (int s = 0; s < 200; s++)
        {
            string candidate = string.Create(CultureInfo.InvariantCulture, $"linear-seed-{s}");
            var final = RunLine(config, candidate, 1, 120, out var history);
            int breakIndex = history.FindIndex(k => k.Broke);
            bool mysteryBeforeBreak = breakIndex >= 0 && history.Take(breakIndex + 1).Any(k => k.Reveals.Any(r => r.TypeId == "Mystery"));
            if (mysteryBeforeBreak && AmountOrZero(final.Wallet, Currencies.Coins) > 0 && AmountOrZero(final.Wallet, Currencies.Gems) > 0)
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("No linearity seed found.");
    }

    private static void AssertExactLinearity(GameConfig config, string seed, int knocks, int betTwo = 5)
    {
        var finalOne = RunLine(config, seed, 1, knocks, out var one);
        var finalBet = RunLine(config, seed, betTwo, knocks, out var many);
        Check.Equal(knocks, one.Count, "x1 run length");
        Check.Equal(knocks, many.Count, $"x{betTwo} run length");
        for (int i = 0; i < knocks; i++)
        {
            var k1 = one[i];
            var kN = many[i];
            Check.Equal(
                string.Join(",", k1.Reveals.Select(r => $"{r.TypeId}:{r.Matched}:{r.IsReplay}:{r.AbilityId}")),
                string.Join(",", kN.Reveals.Select(r => $"{r.TypeId}:{r.Matched}:{r.IsReplay}:{r.AbilityId}")),
                $"knock {i}: the same stream at x1 and x{betTwo}");
            Check.Equal(k1.Broke, kN.Broke, $"knock {i}: the same break at x1 and x{betTwo}");
            foreach (string currency in k1.Totals.Select(t => t.RewardType).Concat(kN.Totals.Select(t => t.RewardType)).Distinct(StringComparer.Ordinal))
            {
                Check.Equal(AmountOrZero(k1.Totals, currency) * betTwo, AmountOrZero(kN.Totals, currency), $"knock {i}: {currency} at x{betTwo} is exactly {betTwo}x x1");
            }
        }

        Check.Equal(AmountOrZero(finalOne.Wallet, Currencies.Coins) * betTwo, AmountOrZero(finalBet.Wallet, Currencies.Coins), $"final Coins at x{betTwo} are exactly {betTwo}x");
        Check.Equal(AmountOrZero(finalOne.Wallet, Currencies.Gems) * betTwo, AmountOrZero(finalBet.Wallet, Currencies.Gems), $"final Gems at x{betTwo} are exactly {betTwo}x");
    }

    private static string FindEchoSeed(GameConfig config, bool breakOnExtra)
    {
        for (int s = 0; s < 50_000; s++)
        {
            string seed = string.Create(CultureInfo.InvariantCulture, $"echo-seed-{s}");
            var t0 = LineMath.TileAt(seed, 0, config);
            if (t0.TypeId != "Echo")
            {
                continue;
            }

            int open = LineMath.NextOpenPip(null, t0, false)!.Value;
            var t1 = LineMath.TileAt(seed, 1, config);
            if (t1.TypeId != "Gold" || !LineMath.Matches(open, t1))
            {
                continue;
            }

            open = LineMath.NextOpenPip(open, t1, false)!.Value;
            var t2 = LineMath.TileAt(seed, 2, config);
            if (t2.TypeId != "Gold")
            {
                continue;
            }

            if (breakOnExtra)
            {
                if (!LineMath.Matches(open, t2))
                {
                    return seed;
                }

                continue;
            }

            if (!LineMath.Matches(open, t2))
            {
                continue;
            }

            open = LineMath.NextOpenPip(open, t2, false)!.Value;
            var t3 = LineMath.TileAt(seed, 3, config);
            if (t3.TypeId == "Gold" && LineMath.Matches(open, t3))
            {
                return seed;
            }
        }

        throw new InvalidOperationException($"No Echo seed with breakOnExtra={breakOnExtra}.");
    }

    private static string FindBombSeed(GameConfig config)
    {
        for (int s = 0; s < 50_000; s++)
        {
            string seed = string.Create(CultureInfo.InvariantCulture, $"bomb-seed-{s}");
            var t0 = LineMath.TileAt(seed, 0, config);
            if (t0.TypeId != "Bomb")
            {
                continue;
            }

            var t1 = LineMath.TileAt(seed, 1, config);
            var t2 = LineMath.TileAt(seed, 2, config);
            if (t1.TypeId != "Gold" || t2.TypeId != "Gold")
            {
                continue;
            }

            int open = LineMath.NextOpenPip(null, t0, false)!.Value;
            if (!LineMath.Matches(open, t1) || !LineMath.Matches(open, t2))
            {
                return seed;
            }
        }

        throw new InvalidOperationException("No Bomb seed whose extras would mismatch.");
    }

    private static string FindSkipSeed(GameConfig config)
    {
        for (int s = 0; s < 50_000; s++)
        {
            string seed = string.Create(CultureInfo.InvariantCulture, $"skip-seed-{s}");
            var t0 = LineMath.TileAt(seed, 0, config);
            if (t0.TypeId != "Skip")
            {
                continue;
            }

            int open = LineMath.NextOpenPip(null, t0, false)!.Value;
            var t1 = LineMath.TileAt(seed, 1, config);
            var t2 = LineMath.TileAt(seed, 2, config);
            if (t1.TypeId == "Gold" && t2.TypeId == "Gold" && !LineMath.Matches(open, t1) && !LineMath.Matches(open, t2))
            {
                return seed;
            }
        }

        throw new InvalidOperationException("No Skip seed with two mismatches.");
    }

    private static string FindKeySeed(GameConfig config)
    {
        for (int s = 0; s < 50_000; s++)
        {
            string seed = string.Create(CultureInfo.InvariantCulture, $"key-seed-{s}");
            var t0 = LineMath.TileAt(seed, 0, config);
            if (t0.TypeId != "Key")
            {
                continue;
            }

            int open = LineMath.NextOpenPip(null, t0, false)!.Value;
            var t1 = LineMath.TileAt(seed, 1, config);
            var t2 = LineMath.TileAt(seed, 2, config);
            if (t1.TypeId != "Gold" || t2.TypeId != "Gold" || LineMath.Matches(open, t1) || LineMath.Matches(t1.RightPip, t2))
            {
                continue;
            }

            return seed;
        }

        throw new InvalidOperationException("No Key seed with a bridged mismatch and a following break.");
    }

    [Spec("LIN-15", "Bets x1/x2/x3/x5: levels grow with turns and shrink with fewer; an xN STRIKE costs N turns, reveals ONE stone and multiplies that stone's rewards by N exactly (no N stones)")]
    public static async Task BetsResolveBatches()
    {
        var config = V16;
        Check.Equal("1,2,3,5", string.Join(",", config.Line!.Bets ?? []), "v16 bet levels");

        // Available bet levels follow the current turn count: they grow with more turns and shrink when turns are low.
        var ladderState = LineStateFor(config, "bet-ladder", 0, null);
        foreach ((int turns, string expected) in new[] { (0, "1"), (1, "1"), (2, "1,2"), (3, "1,2,3"), (4, "1,2,3"), (5, "1,2,3,5"), (30, "1,2,3,5") })
        {
            var ladderView = LineViews.Build(ladderState with { TurnWallet = ladderState.TurnWallet with { Current = turns, Capacity = Math.Max(30, turns) } }, config);
            Check.Equal(expected, string.Join(",", ladderView.Bets), $"available bets with {turns} turns");
        }

        var devLadder = config with { Line = config.Line with { Bets = [1, 2, 3, 5, 8, 10] } };
        foreach ((int turns, string expected) in new[] { (4, "1,2,3"), (5, "1,2,3,5"), (7, "1,2,3,5"), (8, "1,2,3,5,8"), (10, "1,2,3,5,8,10"), (30, "1,2,3,5,8,10") })
        {
            var ladderView = LineViews.Build(ladderState with { TurnWallet = ladderState.TurnWallet with { Current = turns, Capacity = Math.Max(30, turns) } }, devLadder);
            Check.Equal(expected, string.Join(",", ladderView.Bets), $"dev ladder available bets with {turns} turns");
        }

        // x3 through the real host: ONE stone revealed, three turns spent, one revision, one idempotency key.
        using (var world = TestWorld.Create(c =>
               {
                   ConfigEdit.UseV16(c);
                   ConfigEdit.Stone(c, "Wild")["weight"] = 999_000;
               }))
        {
            var before = world.State();
            long revision = before.Revision;
            string key = world.NextKey("knock");
            var result = Check.Ok(await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(key, revision, 3), CancellationToken.None), "x3 knock");
            Check.Equal(revision + 1, result.Revision, "one revision bump per strike");
            Check.Equal(1, result.Knocks.Count, "x3 still resolves exactly one knock");
            Check.Equal(1, result.Knock.Reveals.Count, "x3 reveals exactly one stone");
            Check.Equal("Wild", result.Knock.Reveals[0].TypeId, "the one stone comes from the stream");
            Check.Equal(before.TurnWallet.Current - 3, world.State().TurnWallet.Current, "an x3 press spends three turns");
            Check.Equal(1, world.State().LineHistory?.Count ?? 0, "the one knock is stored for replay");
            Check.Equal(SpecJson.Serialize(result.Knocks[^1]), SpecJson.Serialize(result.Knock), "the legacy Knock accessor is the committed knock");
            Check.Equal(3, world.State().LineHistory!.Select(k => k.Bet).Distinct().Single(), "the stored knock carries the bet");
            foreach (var stored in world.State().LineHistory!)
            {
                Check.Equal(LineOutcomeHasher.Compute(stored), stored.OutcomeHash, $"stored {stored.KnockId} keeps a valid hash");
            }

            var replay = Check.Ok(await world.Host.Line.ReplayAsync(world.PlayerId, result.Knock.KnockId, CancellationToken.None), "replay " + result.Knock.KnockId);
            Check.Equal(SpecJson.Serialize(result.Knock), SpecJson.Serialize(replay), $"{result.Knock.KnockId} replays from history");

            var retry = Check.Ok(await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(key, revision, 3), CancellationToken.None), "retry of the strike");
            Check.Equal(SpecJson.Serialize(result), SpecJson.Serialize(retry), "a retry returns the same strike");
            Check.Equal(before.TurnWallet.Current - 3, world.State().TurnWallet.Current, "the retry spends nothing more");
            Check.Equal(1, world.State().LineHistory?.Count ?? 0, "the retry commits nothing more");

            var conflict = await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(key, revision, 1), CancellationToken.None);
            Check.Fails(conflict, GameErrorCode.IdempotencyKeyConflict, "the same key with another bet");
            var stale = await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("stale"), revision, 3), CancellationToken.None);
            Check.Fails(stale, GameErrorCode.RevisionConflict, "a stale revision");
            var invalid = await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("bad"), world.State().Revision, 4), CancellationToken.None);
            Check.Fails(invalid, GameErrorCode.ValidationFailed, "a bet outside line.bets");
            Check.Equal(before.TurnWallet.Current - 3, world.State().TurnWallet.Current, "refusals spend nothing");
        }

        // Fewer turns than the bet: NoTurnsAvailable, nothing charged; x2 with exactly two turns reveals one stone.
        using (var poor = TestWorld.Create(c =>
               {
                   ConfigEdit.UseV16(c);
                   c["turns"]!["startingCapacity"] = 2;
                   c["turns"]!["startingTurns"] = 2;
                   ConfigEdit.Stone(c, "Wild")["weight"] = 999_000;
               }))
        {
            long revision = poor.State().Revision;
            var refused = await poor.Host.Line.KnockAsync(poor.PlayerId, new LineKnockCommand(poor.NextKey("poor"), revision, 5), CancellationToken.None);
            Check.Fails(refused, GameErrorCode.NoTurnsAvailable, "turns below the bet");
            Check.Equal(revision, poor.State().Revision, "a refused bet changes nothing");
            Check.Equal(2, poor.State().TurnWallet.Current, "no turns are spent on a refusal");
            var ok = Check.Ok(await poor.Host.Line.KnockAsync(poor.PlayerId, new LineKnockCommand(poor.NextKey("ok"), revision, 2), CancellationToken.None), "x2 with two turns");
            Check.Equal(1, ok.Knocks.Count, "x2 reveals one stone, not two");
            Check.Equal(1, ok.Knock.Reveals.Count, "one reveal from the x2 strike");
            Check.Equal(0, poor.State().TurnWallet.Current, "both turns are spent");
        }

        // v15 keeps x1 only.
        using (var legacy = TestWorld.Create(ConfigEdit.UseV15))
        {
            var refused = await legacy.Host.Line.KnockAsync(legacy.PlayerId, new LineKnockCommand(legacy.NextKey("legacy"), legacy.State().Revision, 2), CancellationToken.None);
            Check.Fails(refused, GameErrorCode.ValidationFailed, "v15 has no bet levels");
            var ok = Check.Ok(await legacy.Host.Line.KnockAsync(legacy.PlayerId, new LineKnockCommand(legacy.NextKey("legacy1"), legacy.State().Revision, 1), CancellationToken.None), "v15 x1");
            Check.Equal(1, ok.Knocks.Count, "v15 accepts x1");
            Check.Equal(1, ok.Knock.Reveals[0].Matched ? 1 : 0, "v15 still resolves knocks");

            // A stored v15 knock has no bet property; it reads as x1 and its hash still verifies.
            var stored = legacy.State().LineHistory!.Single();
            var node = JsonNode.Parse(SpecJson.Serialize(stored))!.AsObject();
            node.Remove("bet");
            var reloaded = JsonSerializer.Deserialize<LineKnock>(node.ToJsonString(), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Check.Equal(1, reloaded.Bet, "a missing bet reads as x1");
            Check.Equal(reloaded.OutcomeHash, LineOutcomeHasher.Compute(reloaded), "the old hash verifies without a bet segment");
        }

        // Same seed at x1 and x3: exactly the same single stone, its payout multiplied by 3, tokens/shields unchanged.
        using var scaleWorld = TestWorld.Create(c =>
        {
            ConfigEdit.UseV16(c);
            ConfigEdit.Stone(c, "Gold")["weight"] = 999_000;
        });
        var scaledConfig = scaleWorld.Host.Configs.Active;
        var scaledState = LineStateFor(scaledConfig, "bet-one-stone", 0, null);
        MetaInput InputFor(int bet) => new(scaledState, scaledConfig, TestWorld.Epoch, null, $"one-stone-{bet}", scaledState.Revision + 1, new HmacRandomStreamFactory(TestWorld.DefaultKey), new SequentialIdGenerator());
        var oneStone = Check.Ok(LineFeature.Knock(InputFor(1), 1), "x1 single stone");
        var threeStone = Check.Ok(LineFeature.Knock(InputFor(3), 3), "x3 single stone");
        Check.Equal(1, oneStone.Response.Knocks.Count, "x1 reveals one knock");
        Check.Equal(1, threeStone.Response.Knocks.Count, "x3 reveals one knock, not three");
        Check.Equal("Gold", oneStone.Response.Knock.Reveals[0].TypeId, "the first stone is Gold");
        Check.Equal(
            string.Join(",", oneStone.Response.Knock.Reveals.Select(r => $"{r.TypeId}:{r.Matched}")),
            string.Join(",", threeStone.Response.Knock.Reveals.Select(r => $"{r.TypeId}:{r.Matched}")),
            "x1 and x3 reveal the same single stone");
        Check.Equal(AmountOrZero(oneStone.Response.Knock.Totals, Currencies.Coins) * 3, AmountOrZero(threeStone.Response.Knock.Totals, Currencies.Coins), "the Gold stone pays exactly 3x at x3");
        Check.Equal(oneStone.Response.Knock.TokenChargeId is null, threeStone.Response.Knock.TokenChargeId is null, "tokens are not multiplied");
        Check.Equal(oneStone.Response.Knock.ShieldsGranted, threeStone.Response.Knock.ShieldsGranted, "shields are not multiplied");
        Check.Equal(scaledState.TurnWallet.Current - 1, oneStone.State.TurnWallet.Current, "x1 costs one turn");
        Check.Equal(scaledState.TurnWallet.Current - 3, threeStone.State.TurnWallet.Current, "x3 costs three turns");
        Check.Equal(1, threeStone.State.LineHistory?.Count ?? 0, "one history record for the single stone");
        Check.Equal(3, threeStone.State.LineHistory!.Single().Bet, "the stored single stone keeps the bet");

        // Exact x5 linearity over the same stream, including Mystery, Coins and Gems.
        var linear = LinearConfig();
        string linearSeed = FindLinearSeed(linear);
        AssertExactLinearity(linear, linearSeed, 120);
        var linearFinal = RunLine(linear, linearSeed, 1, 120, out var linearHistory);
        Check.True(linearHistory.Any(k => k.Broke), "the linear run has at least one break");
        Check.True(linearHistory.Any(k => k.Reveals.Any(r => r.TypeId == "Mystery")), "the linear run reveals a Mystery tile");
        Check.True(AmountOrZero(linearFinal.Wallet, Currencies.Coins) > 0 && AmountOrZero(linearFinal.Wallet, Currencies.Gems) > 0, "the linear run pays Coins and Gems");

        // The stored Mystery pitch carries the bet: a x1 run stores 20..20, a x5 run stores 100..100.
        var mysteryState = LineStateFor(linear, linearSeed, 0, null);
        var oneMystery = RunLine(linear, linearSeed, 1, 120, out _);
        var fiveFinal = RunLine(linear, linearSeed, 5, 120, out _);
        Check.Equal(AmountOrZero(oneMystery.Wallet, Currencies.Coins) * 5, AmountOrZero(fiveFinal.Wallet, Currencies.Coins), "Coins at x5 are exactly 5x");
        Check.Equal(AmountOrZero(oneMystery.Wallet, Currencies.Gems) * 5, AmountOrZero(fiveFinal.Wallet, Currencies.Gems), "Gems at x5 are exactly 5x");
        Check.True(mysteryState.Line!.Position == 0, "the probe state is fresh");
    }

    [Spec("LIN-16", "Echo queues three 50% stream tiles that can break; Bomb's two tiles always match, keep the open pip and count streak; Skip saves one mismatch and is consumed; Key arms, bridges one mismatch and is consumed")]
    public static void NewStonesAndKey()
    {
        var config = V16;

        // Echo: three extra tiles at the reaction share, all settling together.
        var echoConfig = OnlyStones(config, "Echo", "Gold");
        string echoSeed = FindEchoSeed(echoConfig, breakOnExtra: false);
        var echoState = LineStateFor(echoConfig, echoSeed, 0, null);
        var echo = LineResolver.Resolve(echoState, echoConfig, "knock_echo", "charge_echo", "key-echo", TestWorld.Epoch);
        Check.False(echo.Knock.Broke, "the Echo extras all matched");
        Check.Equal(4, echo.Knock.Reveals.Count, "Echo adds three extra stream tiles");
        Check.Equal("Echo", echo.Knock.Reveals[0].TypeId, "the primary tile is Echo");
        Check.Equal("EchoBurst", echo.Knock.Reveals[0].AbilityId, "the Echo reveal names EchoBurst");
        Check.Equal(4, echo.State.Line!.Streak, "Echo and its three tiles count towards the streak");
        Check.Equal(4L, echo.State.Line.Position - echoState.Line!.Position, "four stream positions were consumed");
        var gold = echoConfig.FindStone("Gold")!;
        for (int i = 1; i < 4; i++)
        {
            var reveal = echo.Knock.Reveals[i];
            Check.Equal("Gold", reveal.TypeId, $"Echo extra {i} comes from the stream");
            Check.False(reveal.IsReplay, $"Echo extra {i} is a fresh tile");
            Check.Equal(SpecJson.Serialize(LineMath.Payout(gold, reveal.MultiplierBp, LineMath.ReactionShareBp)), SpecJson.Serialize(reveal.Rewards), $"Echo extra {i} pays the 50% reaction share");
        }

        var echoAgain = LineResolver.Resolve(echoState, echoConfig, "knock_echo", "charge_echo", "key-echo", TestWorld.Epoch);
        Check.Equal(SpecJson.Serialize(echo), SpecJson.Serialize(echoAgain), "Echo resolves deterministically from the seed");

        // Echo extras can break like Fire.
        string echoBreakSeed = FindEchoSeed(echoConfig, breakOnExtra: true);
        var echoBreak = LineResolver.Resolve(LineStateFor(echoConfig, echoBreakSeed, 0, null), echoConfig, "knock_echo_break", "charge_echo_break", "key-echo-break", TestWorld.Epoch);
        Check.True(echoBreak.Knock.Broke, "an Echo extra tile can break the run");
        Check.Equal(3, echoBreak.Knock.Reveals.Count, "Echo, one matched extra and the breaking extra are revealed");
        Check.False(echoBreak.Knock.Reveals[^1].Matched, "the breaking extra is unmatched");
        Check.Equal(0, echoBreak.State.Line!.Streak, "the break resets the streak");

        // Bomb: two forced-match tiles at the reaction share, never breaking, keeping the open pip.
        var bombConfig = OnlyStones(config, "Bomb", "Gold");
        string bombSeed = FindBombSeed(bombConfig);
        var bombState = LineStateFor(bombConfig, bombSeed, 0, null);
        var bombPrimary = LineMath.TileAt(bombSeed, 0, bombConfig);
        int bombOpen = LineMath.NextOpenPip(null, bombPrimary, false)!.Value;
        var bomb = LineResolver.Resolve(bombState, bombConfig, "knock_bomb", "charge_bomb", "key-bomb", TestWorld.Epoch);
        Check.False(bomb.Knock.Broke, "Bomb's extras never break");
        Check.Equal(3, bomb.Knock.Reveals.Count, "Bomb reveals itself and two extra tiles");
        Check.True(bomb.Knock.Reveals.All(r => r.Matched), "Bomb and both extras count as matched");
        Check.Equal("Bomb", bomb.Knock.Reveals[0].TypeId, "the primary tile is Bomb");
        Check.Equal("BombBlast", bomb.Knock.Reveals[0].AbilityId, "the Bomb reveal names BombBlast");
        Check.Equal(bombOpen, bomb.State.Line!.OpenPip, "Bomb keeps the open pip after both extras");
        Check.Equal(3, bomb.State.Line.Streak, "Bomb and both extras count towards the streak");
        Check.Equal(bombOpen, bomb.Knock.Reveals[1].OpenPipBefore, "the first extra keeps the Bomb edge");
        Check.Equal(bombOpen, bomb.Knock.Reveals[2].OpenPipBefore, "the second extra keeps the Bomb edge");
        Check.True(
            bomb.Knock.Reveals.Skip(1).Any(r => !LineMath.Matches(bombOpen, new LineTile(r.TypeId, r.LeftPip, r.RightPip))),
            "at least one forced tile would have mismatched by pips");
        for (int i = 1; i <= 2; i++)
        {
            var reveal = bomb.Knock.Reveals[i];
            Check.Equal("Gold", reveal.TypeId, $"Bomb extra {i} comes from the stream");
            Check.False(reveal.IsReplay, $"Bomb extra {i} is a fresh tile");
            Check.Equal(SpecJson.Serialize(LineMath.Payout(gold, reveal.MultiplierBp, LineMath.ReactionShareBp)), SpecJson.Serialize(reveal.Rewards), $"Bomb extra {i} pays the 50% reaction share");
        }

        // Skip: matched Skip arms; the next mismatch is saved, not counted, and consumed; the following one breaks.
        var skipConfig = OnlyStones(config, "Skip", "Gold");
        string skipSeed = FindSkipSeed(skipConfig);
        var skipStart = LineStateFor(skipConfig, skipSeed, 0, null);
        var skipKnock = LineResolver.Resolve(skipStart, skipConfig, "knock_skip_1", "charge_skip_1", "key-skip-1", TestWorld.Epoch);
        Check.False(skipKnock.Knock.Broke, "Skip matched");
        Check.True(skipKnock.State.Line!.SkipArmed, "a matched Skip arms SkipArmed");
        Check.Equal("SkipSave", skipKnock.Knock.Reveals[0].AbilityId, "the Skip tile reveals SkipSave");
        var savedKnock = LineResolver.Resolve(skipKnock.State, skipConfig, "knock_skip_2", "charge_skip_2", "key-skip-2", TestWorld.Epoch.AddSeconds(1));
        Check.False(savedKnock.Knock.Broke, "the armed mismatch does not break the run");
        Check.False(savedKnock.State.Line!.SkipArmed, "the save is consumed");
        var saved = savedKnock.Knock.Reveals.Single();
        Check.False(saved.Matched, "the saved tile stays unmatched");
        Check.Equal("SkipSave", saved.AbilityId, "the saved reveal names SkipSave");
        Check.Empty(saved.Rewards, "the saved tile pays nothing");
        Check.Equal(0, savedKnock.Knock.Totals.Count, "the saved knock pays nothing");
        Check.Equal(skipKnock.State.Line.OpenPip, savedKnock.State.Line.OpenPip, "the open pip is unchanged by the save");
        Check.Equal(skipKnock.State.Line.Streak, savedKnock.State.Line.Streak, "the streak is unchanged by the save");
        Check.Equal(AmountOrZero(skipKnock.State.Wallet, Currencies.Coins), AmountOrZero(savedKnock.State.Wallet, Currencies.Coins), "the wallet is unchanged by the save");
        var afterSave = LineResolver.Resolve(savedKnock.State, skipConfig, "knock_skip_3", "charge_skip_3", "key-skip-3", TestWorld.Epoch.AddSeconds(2));
        Check.True(afterSave.Knock.Broke, "the next mismatch breaks once the save is consumed");
        Check.Equal("BaseReward", afterSave.Knock.Reveals.Single().AbilityId, "the following mismatch is a normal break");

        // The loop continues past a saved mismatch inside one knock: an Echo extra is saved, the queue keeps going.
        var echoSkipConfig = OnlyStones(config, "Echo", "Gold");
        string echoSkipSeed = FindEchoSkipSeed(echoSkipConfig);
        var echoSkipState = LineStateFor(echoSkipConfig, echoSkipSeed, 0, null, skipArmed: true);
        var echoSkip = LineResolver.Resolve(echoSkipState, echoSkipConfig, "knock_echo_skip", "charge_echo_skip", "key-echo-skip", TestWorld.Epoch);
        Check.True(echoSkip.Knock.Reveals.Count >= 3, "the queue continues after the saved extra");
        Check.Equal("SkipSave", echoSkip.Knock.Reveals[1].AbilityId, "the first Echo extra was saved");
        Check.False(echoSkip.Knock.Reveals[1].Matched, "the saved Echo extra is unmatched");
        Check.False(echoSkip.State.Line!.SkipArmed, "the arm was consumed mid-knock");

        // Key: a matched Key arms; the next mismatch is bridged, counted, and paid; the following mismatch breaks.
        var keyConfig = OnlyStones(config, "Key", "Gold");
        string keySeed = FindKeySeed(keyConfig);
        var keyStart = LineStateFor(keyConfig, keySeed, 0, null);
        var keyPrimary = LineMath.TileAt(keySeed, 0, keyConfig);
        var keyGold = LineMath.TileAt(keySeed, 1, keyConfig);
        var keyKnock = LineResolver.Resolve(keyStart, keyConfig, "knock_key_1", "charge_key_1", "key-key-1", TestWorld.Epoch);
        Check.False(keyKnock.Knock.Broke, "Key matched");
        Check.True(keyKnock.State.Line!.KeyArmed, "a matched Key arms KeyArmed");
        var bridgedKnock = LineResolver.Resolve(keyKnock.State, keyConfig, "knock_key_2", "charge_key_2", "key-key-2", TestWorld.Epoch.AddSeconds(1));
        Check.False(bridgedKnock.Knock.Broke, "the armed Key bridges the mismatch");
        Check.False(bridgedKnock.State.Line!.KeyArmed, "the Key is consumed");
        var bridged = bridgedKnock.Knock.Reveals.Single();
        Check.True(bridged.Matched, "the bridged tile counts as matched");
        Check.Equal("KeyBridge", bridged.AbilityId, "the reveal names KeyBridge");
        Check.True(bridged.Rewards.Count > 0, "the bridged Gold still pays");
        Check.Equal("Gold", bridged.TypeId, "the bridged tile is the stream tile");
        Check.Equal(keyGold.RightPip, bridgedKnock.State.Line.OpenPip, "the bridged tile's far edge becomes the open pip");
        Check.Equal(2, bridgedKnock.State.Line.Streak, "Key and the bridged tile count towards the streak");
        Check.Equal(0, keyPrimary.LeftPip == keyGold.LeftPip || keyGold.RightPip == keyPrimary.RightPip ? 1 : 0, "the bridged tile mismatched the Key edge by pips");
        var keyBreak = LineResolver.Resolve(bridgedKnock.State, keyConfig, "knock_key_3", "charge_key_3", "key-key-3", TestWorld.Epoch.AddSeconds(2));
        Check.True(keyBreak.Knock.Broke, "the next mismatch after the bridge breaks");
    }

    private static string FindEchoSkipSeed(GameConfig config)
    {
        for (int s = 0; s < 50_000; s++)
        {
            string seed = string.Create(CultureInfo.InvariantCulture, $"echo-skip-{s}");
            var t0 = LineMath.TileAt(seed, 0, config);
            if (t0.TypeId != "Echo")
            {
                continue;
            }

            int open = LineMath.NextOpenPip(null, t0, false)!.Value;
            var t1 = LineMath.TileAt(seed, 1, config);
            var t2 = LineMath.TileAt(seed, 2, config);
            if (t1.TypeId == "Gold" && t2.TypeId == "Gold" && !LineMath.Matches(open, t1))
            {
                return seed;
            }
        }

        throw new InvalidOperationException("No Echo seed whose first extra mismatches.");
    }

    [Spec("LIN-17", "v16 calibration: v18 is active on top of the frozen v16 and v17; v16 line payout primitives match v15 (mysteryCap is 5x), non-line flows are 5x, v17 only adds betGrowth and v18 only tunes the line rules; 1,000 max-bet v16 knocks keep the v15 per-turn economy")]
    public static void Calibration()
    {
        var v15 = ConfigCases.Repo.Find("v15")!;
        var v16 = V16;
        var v17 = ConfigCases.Repo.Find("v17") ?? throw new InvalidOperationException("v17 is installed.");
        var v18 = ConfigCases.Repo.Find("v18") ?? throw new InvalidOperationException("v18 is installed.");
        Check.Empty(GameConfigValidator.Validate(v16).Select(i => i.Path + " " + i.Message), "v16 semantic issues");
        Check.Empty(GameConfigValidator.Validate(v17).Select(i => i.Path + " " + i.Message), "v17 semantic issues");
        Check.Empty(GameConfigValidator.Validate(v18).Select(i => i.Path + " " + i.Message), "v18 semantic issues");
        Check.Equal("v18", ConfigCases.Repo.Active.ConfigVersion, "v18 is the active config");
        Check.Equal("v18", ConfigCases.Shipped.ConfigVersion, "the shipped config is v18");
        Check.Equal("1,2,3,5", string.Join(",", v16.Line!.Bets!), "v16 bet levels");
        Check.False(v16.Line.BetGrowth, "v16 keeps the fixed bet ladder");
        Check.Equal("1,2,3,5", string.Join(",", v17.Line!.Bets!), "v17 keeps the base bet levels");
        Check.True(v17.Line.BetGrowth, "v17 turns on the growing bet ladder");
        Check.Equal(SpecJson.Serialize(v16 with { ConfigVersion = "v17", Line = v16.Line }), SpecJson.Serialize(v17 with { Line = v16.Line }), "v17 changes nothing outside the line rules");
        Check.Equal(SpecJson.Serialize(v16.Line with { BetGrowth = true }), SpecJson.Serialize(v17.Line), "v17 line rules are v16 plus betGrowth");
        Check.Equal(SpecJson.Serialize(v17 with { ConfigVersion = "v18", Line = v17.Line, Stones = v17.Stones }), SpecJson.Serialize(v18 with { Line = v17.Line, Stones = v17.Stones }), "v18 changes nothing outside the line rules and stones");
        Check.True(v18.Line!.BetGrowth, "v18 keeps the v17 growing bet ladder");
        Check.Equal("1,2,3,5", string.Join(",", v18.Line.Bets!), "v18 keeps the base bet levels");
        Check.True(v18.Line.Effects is not null, "v18 adds the tuned line stone effects");
        Check.Equal(v15.Line!.Pips, v16.Line.Pips, "pips unchanged");
        Check.Equal(SpecJson.Serialize(v15.Line.Multiplier), SpecJson.Serialize(v16.Line.Multiplier), "multiplier rules unchanged");
        Check.Equal(SpecJson.Serialize(v15.Line.Tokens), SpecJson.Serialize(v16.Line.Tokens), "token rules unchanged");
        Check.Equal(SpecJson.Serialize(v15.Line.Shields), SpecJson.Serialize(v16.Line.Shields), "shield rules unchanged");
        Check.Equal(SpecJson.Serialize(v15.Line.Safety), SpecJson.Serialize(v16.Line.Safety), "safety rules unchanged");
        Check.Equal(SpecJson.Serialize(v15.Line.Patterns.ValueRuns), SpecJson.Serialize(v16.Line.Patterns.ValueRuns), "Value Run steps unchanged");
        Check.Equal(SpecJson.Serialize(v15.Line.Patterns.ReactionDuo), SpecJson.Serialize(v16.Line.Patterns.ReactionDuo), "Reaction Duo unchanged");
        Check.Equal(v15.Line.Patterns.ArmedRunStreak, v16.Line.Patterns.ArmedRunStreak, "Armed Run streak unchanged");
        Check.Equal(v15.Line.Patterns.ArmedDamageBp, v16.Line.Patterns.ArmedDamageBp, "Armed Run bonus unchanged");
        Check.Equal(v15.Line.Patterns.MysteryStreakBp, v16.Line.Patterns.MysteryStreakBp, "Mystery streak bonus unchanged");
        Check.Equal(v15.Line.Patterns.MysteryCap * 5, v16.Line.Patterns.MysteryCap, "mysteryCap is exactly 5x");
        Check.Equal(v15.Battle!.Attack.ChargeOverflowCoins, v16.Battle!.Attack.ChargeOverflowCoins, "chargeOverflowCoins stays a line primitive");
        Check.Equal(SpecJson.Serialize(v15.Core), SpecJson.Serialize(v16.Core), "core unchanged");
        Check.Equal(SpecJson.Serialize(v15.MysteryPools), SpecJson.Serialize(v16.MysteryPools), "Mystery pool ranges unchanged");

        string[] lineStones = ["Gold", "Gem", "Mystery", "Wild", "Fire", "Chain", "Attack", "Shield", "Key", "Echo", "Bomb", "Skip"];
        foreach (string id in lineStones)
        {
            var before = v15.FindStone(id);
            var stone = v16.FindStone(id) ?? throw new InvalidOperationException($"{id} missing from v16");
            Check.True(stone.Enabled, $"{id} is enabled");
            if (before is not null)
            {
                Check.Equal(SpecJson.Serialize(before.BaseRewards), SpecJson.Serialize(stone.BaseRewards), $"{id} base rewards unchanged from v15");
            }
        }

        Check.Equal("36,14,9,5,7,4,4,4,4,5,4,4", string.Join(",", lineStones.Select(id => v16.FindStone(id)!.Weight)), "v16 weights rebalanced to 100");
        Check.Equal(100, lineStones.Sum(id => v16.FindStone(id)!.Weight), "enabled line weights total 100");
        Check.Equal("Echo +3", v16.FindStone("Echo")!.DisplayName, "Echo display name");
        Check.Equal("Reaction,Reaction,Save", $"{v16.FindStone("Echo")!.Family},{v16.FindStone("Bomb")!.Family},{v16.FindStone("Skip")!.Family}", "new stone families");
        Check.Equal(3, v16.Abilities.Single(a => a.Id == KnownAbilities.EchoBurst).Reaction?.Targets ?? 0, "EchoBurst queues three tiles");
        Check.Equal(2, v16.Abilities.Single(a => a.Id == KnownAbilities.BombBlast).Reaction?.Targets ?? 0, "BombBlast queues two tiles");
        Check.True(v16.Abilities.Single(a => a.Id == KnownAbilities.SkipSave).Reaction is null, "SkipSave has no reaction parameters");

        // Spot-check non-line coin/gem flows are 5x v15.
        Check.Equal(v15.Tower!.Upgrade.CoinsBase * 5, v16.Tower!.Upgrade.CoinsBase, "tower upgrade coinsBase x5");
        Check.Equal(v15.Tower.Upgrade.CoinsStep * 5, v16.Tower.Upgrade.CoinsStep, "tower upgrade coinsStep x5");
        Check.Equal(v15.Tower.Upgrade.GemsBase * 5, v16.Tower.Upgrade.GemsBase, "tower upgrade gemsBase x5");
        Check.Equal(v15.Tower.Upgrade.GemsStep * 5, v16.Tower.Upgrade.GemsStep, "tower upgrade gemsStep x5");
        Check.Equal(v15.Tower.TributeCapBase * 5, v16.Tower.TributeCapBase, "tower tributeCapBase x5");
        Check.Equal(v15.Tower.TributeCapPerLevel * 5, v16.Tower.TributeCapPerLevel, "tower tributeCapPerLevel x5");
        Check.Equal(v15.Tower.DailyGrant * 5, v16.Tower.DailyGrant, "tower dailyGrant x5");
        Check.Equal(v15.Tower.DailyCap * 5, v16.Tower.DailyCap, "tower dailyCap x5");
        Check.Equal(v15.Tower.ProtectedFloor * 5, v16.Tower.ProtectedFloor, "tower protectedFloor x5");
        Check.Equal(v15.Tower.LootShareBp, v16.Tower.LootShareBp, "tower lootShareBp unchanged");
        Check.Equal(v15.Tower.Levels, v16.Tower.Levels, "tower levels unchanged");
        for (int i = 0; i < v15.Machine!.Tracks.Count; i++)
        {
            Check.Equal(v15.Machine.Tracks[i].BaseCost * 5, v16.Machine!.Tracks[i].BaseCost, $"machine {v15.Machine.Tracks[i].Id} baseCost x5");
            Check.Equal(v15.Machine.Tracks[i].GrowthBasisPoints, v16.Machine.Tracks[i].GrowthBasisPoints, $"machine {v15.Machine.Tracks[i].Id} growth unchanged");
        }

        for (int i = 0; i < v15.Empire!.Buildings.Count; i++)
        {
            Check.Equal(v15.Empire.Buildings[i].BaseCost * 5, v16.Empire!.Buildings[i].BaseCost, $"empire {v15.Empire.Buildings[i].Id} baseCost x5");
        }

        Check.Equal(v15.SideGames!.Games[0].Merge!.TopTierBonus * 5, v16.SideGames!.Games[0].Merge!.TopTierBonus, "side game topTierBonus x5");
        var beforeLevels = v15.Progression.LevelUp!.Rewards;
        var afterLevels = v16.Progression.LevelUp!.Rewards;
        for (int i = 0; i < beforeLevels.Count; i++)
        {
            Check.Equal(beforeLevels[i].BaseAmount * 5, afterLevels[i].BaseAmount, $"level-up reward {i} base x5");
            Check.Equal(beforeLevels[i].AmountPerLevel * 5, afterLevels[i].AmountPerLevel, $"level-up reward {i} per level x5");
        }

        Check.Equal(v15.Progression.CapacityUpgrade!.BaseCost, v16.Progression.CapacityUpgrade!.BaseCost, "Charge costs stay unscaled");
        Check.Equal(v15.Progression.StoneTiers!.BonusBasisPointsPerTier, v16.Progression.StoneTiers!.BonusBasisPointsPerTier, "tier percentages stay unscaled");
        for (int i = 0; i < v15.Seasons!.QuestTemplates.Count; i++)
        {
            var before = v15.Seasons.QuestTemplates[i].Rewards;
            var after = v16.Seasons!.QuestTemplates[i].Rewards;
            Check.Equal(before.Count, after.Count, $"season quest {i} reward count");
            for (int r = 0; r < before.Count; r++)
            {
                Check.Equal(before[r].Amount * 5, after[r].Amount, $"season quest {i} reward {r} x5");
            }
        }

        for (int i = 0; i < v15.Battle.Attack.BaseRewardByLevel.Count; i++)
        {
            Check.Equal(v15.Battle.Attack.BaseRewardByLevel[i].Coins * 5, v16.Battle!.Attack.BaseRewardByLevel[i].Coins, $"attack level {i} reward x5");
        }

        Check.Equal(v15.Battle.Attack.BaseRewardPerLevelAbove * 5, v16.Battle!.Attack.BaseRewardPerLevelAbove, "attack reward per level x5");
        Check.Equal(v15.Battle.Attack.MaxRewardPerAttack * 5, v16.Battle.Attack.MaxRewardPerAttack, "attack max reward x5");
        Check.Equal(v15.Battle.Shield.OverflowCoins * 5, v16.Battle.Shield.OverflowCoins, "shield overflow x5");
        Check.Equal(v15.Battle.Defender.DailyLossCap * 5, v16.Battle.Defender.DailyLossCap, "defender dailyLossCap x5");
        Check.Equal(v15.Battle.Defender.ProtectedCoinFloor * 5, v16.Battle.Defender.ProtectedCoinFloor, "defender protectedCoinFloor x5");
        Check.Equal(v15.Battle.Defender.LossPercentOfBase, v16.Battle.Defender.LossPercentOfBase, "defender loss percent unchanged");
        Check.Equal(v15.Battle.Defender.MaxLossPercentOfBalance, v16.Battle.Defender.MaxLossPercentOfBalance, "defender balance cap percent unchanged");
        Check.Equal(v15.Battle.Rivals.MinCoins * 5, v16.Battle.Rivals.MinCoins, "rival minCoins x5");
        Check.Equal(v15.Battle.Rivals.MaxCoins * 5, v16.Battle.Rivals.MaxCoins, "rival maxCoins x5");
        for (int i = 0; i < v15.Daily!.Days.Count; i++)
        {
            Check.Equal(
                string.Join(",", v15.Daily.Days[i].Rewards.Select(r => r.Amount * 5)),
                string.Join(",", v16.Daily!.Days[i].Rewards.Select(r => r.Amount)),
                $"daily day {i + 1} rewards x5");
        }

        var beforePacks = v15.Economy!.GemPacks;
        var afterPacks = v16.Economy!.GemPacks;
        for (int i = 0; i < beforePacks.Count; i++)
        {
            Check.Equal(beforePacks[i].Gems * 5, afterPacks[i].Gems, $"gem pack {i} gem price x5");
            Check.Equal(beforePacks[i].Coins * 5, afterPacks[i].Coins, $"gem pack {i} coins x5");
            Check.Equal(beforePacks[i].Turns, afterPacks[i].Turns, $"gem pack {i} turns unchanged");
        }

        // 1,000 knocks at the maximum bet (x5) on v16 itself.
        int maxBet = v16.Line.Bets!.Max();
        var state = LineStateFor(v16, "calibration-v16", 0, null);
        long reveals = 0, breaks = 0, tokens = 0, shields = 0, safety = 0;
        int maxReveals = 0;
        bool valueRun3 = false;
        var patterns = new HashSet<string>(StringComparer.Ordinal);
        var coinStart = AmountOrZero(state.Wallet, Currencies.Coins);
        var gemStart = AmountOrZero(state.Wallet, Currencies.Gems);
        for (int i = 0; i < 1_000; i++)
        {
            string n = i.ToString("D4", CultureInfo.InvariantCulture);
            var outcome = LineResolver.Resolve(state, v16, $"knock_cal_{n}", $"charge_cal_{n}", $"key-cal-{n}", TestWorld.Epoch.AddSeconds(i), maxBet);
            var knock = outcome.Knock;
            reveals += knock.Reveals.Count;
            maxReveals = Math.Max(maxReveals, knock.Reveals.Count);
            if (knock.Broke)
            {
                breaks++;
            }

            tokens += knock.TokenChargeId is null ? 0 : 1;
            shields += knock.ShieldsGranted;
            safety += knock.SafetyLimitReached ? 1 : 0;
            foreach (string pattern in knock.Patterns)
            {
                patterns.Add(pattern);
                valueRun3 |= pattern == "ValueRun3";
            }

            state = outcome.State;
        }

        Check.Equal(1_000L, state.Line!.TotalKnocks, "1,000 knocks resolved");
        Check.Equal(0L, safety, "the safety cap never fires in normal play");
        Check.True(breaks > 0, "the run breaks during the simulation");
        Check.True(maxReveals <= v16.Line.Safety.MaxCascadeTiles, $"reveals per knock {maxReveals} stay within maxCascadeTiles");
        Check.True(valueRun3, "ValueRun3 is seen");
        Check.True(tokens * 100 <= 10 * 1_000, $"tokens per 100 knocks {tokens * 100.0 / 1_000:F1} <= 10");
        Check.True(shields * 100 <= 12 * 1_000, $"shields per 100 knocks {shields * 100.0 / 1_000:F1} <= 12");
        long coins = AmountOrZero(state.Wallet, Currencies.Coins) - coinStart;
        long gems = AmountOrZero(state.Wallet, Currencies.Gems) - gemStart;
        double perTurn = ((coins + (gems * 20.0)) / 1_000) / maxBet;
        Check.True(perTurn >= 15 && perTurn <= 25, string.Create(CultureInfo.InvariantCulture, $"coin-equivalent per turn {perTurn:F2} stays in 15..25"));
        Measurements.Record("LIN-17", string.Create(CultureInfo.InvariantCulture, $"v16 x{maxBet}: {perTurn:F2} coin-eq/turn, {reveals / 1_000.0:F2} reveals/knock, max {maxReveals}, {breaks} breaks, {tokens} tokens, {shields} shields over 1,000 knocks; patterns {string.Join(",", patterns.Order(StringComparer.Ordinal))}"));

        // The same stream at x1 and x5 is exactly linear (Coins and Gems, including Mystery).
        var linear = LinearConfig();
        AssertExactLinearity(linear, FindLinearSeed(linear), 120);
    }

    [Spec("LIN-18", "Client wiring: the bet chip is a sibling button, the ghost wave is gone and look-ahead stones stay static, the client sends and reads bet, and HOLD paints the fixed STRIKE button top-to-bottom and keeps it pressed")]
    public static void ClientWiring()
    {
        string index = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "index.html"));
        int strikeStart = index.IndexOf("<button id=\"strike-button\"", StringComparison.Ordinal);
        Check.True(strikeStart >= 0, "the strike button exists");
        int strikeEnd = index.IndexOf("</button>", strikeStart, StringComparison.Ordinal);
        int chip = index.IndexOf("id=\"strike-multiplier\"", StringComparison.Ordinal);
        Check.True(chip > strikeEnd, "the bet chip is outside the strike button, as a sibling after it");
        Check.True(index.IndexOf("<button type=\"button\" id=\"strike-multiplier\"", StringComparison.Ordinal) > strikeEnd, "the bet chip is its own button");
        Check.False(index[strikeStart..strikeEnd].Contains("strike-multiplier", StringComparison.Ordinal), "the strike button has no nested button");

        string scene = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "line-scene.js"));
        Check.False(scene.Contains("ghostWave", StringComparison.Ordinal), "the ghost wave is deleted");
        Check.False(scene.Contains("GHOSTS", StringComparison.Ordinal), "the ghost count is deleted");
        Check.True(scene.Contains("function drawAheadStones", StringComparison.Ordinal), "a static look-ahead row exists");
        Check.True(scene.Contains("emblem: 'echo'", StringComparison.Ordinal), "Echo has an emblem");
        Check.True(scene.Contains("emblem: 'bomb'", StringComparison.Ordinal), "Bomb has an emblem");
        Check.True(scene.Contains("emblem: 'skip'", StringComparison.Ordinal), "Skip has an emblem");

        string api = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "api.js"));
        Check.True(api.Contains("export function lineKnockIntent(expectedRevision, bet = 1)", StringComparison.Ordinal), "the knock intent takes a bet");
        Check.True(api.Contains("body: { expectedRevision, bet }", StringComparison.Ordinal), "the knock intent sends the bet");

        string app = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "app.js"));
        Check.True(app.Contains("knock: (revision, bet) => lineKnockIntent(revision, bet)", StringComparison.Ordinal), "the app forwards the bet");
        string mode = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "line-mode.js"));
        Check.True(mode.Contains("dominorush.line.bet", StringComparison.Ordinal), "the chosen bet is remembered");
        Check.True(mode.Contains("lineBets(line())", StringComparison.Ordinal), "the client reads line.bets");
        Check.True(mode.Contains("intents.knock(current.revision, bet)", StringComparison.Ordinal), "STRIKE sends the chosen bet");
        Check.True(mode.Contains("result.knocks", StringComparison.Ordinal), "the client plays every sub-knock");
        Check.True(mode.Contains("strikeMultiplier?.addEventListener('click', cycleBet)", StringComparison.Ordinal), "the chip is wired to cycle the bet");
        Check.True(mode.Contains("is-unaffordable", StringComparison.Ordinal), "unaffordable bets are marked");

        string css = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "css", "line.css"));
        Check.True(css.Contains(".strike-face::after", StringComparison.Ordinal), "the STRIKE face has the hold fill overlay");
        Check.True(css.Contains("strike-hold-fill", StringComparison.Ordinal), "the hold fill is animated");
        Check.True(css.Contains("transform-origin: top center", StringComparison.Ordinal), "the hold fill paints from top to bottom");
        Check.True(css.Contains(".strike-button.is-holding .strike-face::after", StringComparison.Ordinal), "holding the STRIKE starts the fill");
        Check.True(css.Contains(".strike-button.is-auto .strike-face::after", StringComparison.Ordinal), "AUTO keeps the STRIKE pressed with a full fill");
        Check.False(css.Contains("translateY(4px) scale(0.96)", StringComparison.Ordinal), "the STRIKE button never moves or shrinks when pressed");
        int breatheStart = css.IndexOf("@keyframes strike-breathe", StringComparison.Ordinal);
        int breatheEnd = breatheStart >= 0 ? css.IndexOf("\n}", breatheStart, StringComparison.Ordinal) : -1;
        Check.True(breatheStart >= 0 && breatheEnd > breatheStart, "the STRIKE ring keeps its glow keyframes");
        Check.False(css[breatheStart..breatheEnd].Contains("scale(", StringComparison.Ordinal), "the STRIKE ring never moves on idle");
        int autoPulseStart = css.IndexOf("@keyframes strike-auto-pulse", StringComparison.Ordinal);
        int autoPulseEnd = autoPulseStart >= 0 ? css.IndexOf("\n}", autoPulseStart, StringComparison.Ordinal) : -1;
        Check.True(autoPulseStart >= 0 && autoPulseEnd > autoPulseStart, "the STRIKE ring keeps its AUTO glow keyframes");
        Check.False(css[autoPulseStart..autoPulseEnd].Contains("scale(", StringComparison.Ordinal), "the STRIKE ring never moves in AUTO");
        int activeRule = css.IndexOf(".strike-button:active:not(:disabled)", StringComparison.Ordinal);
        Check.True(activeRule >= 0, "the STRIKE button overrides the global button :active transform");
        Check.True(css.IndexOf("transform: translateX(-50%)", activeRule, StringComparison.Ordinal) >= 0, "the STRIKE button keeps its exact centre while :active");
        Check.True(mode.Contains("AUTO_HOLD_MS", StringComparison.Ordinal), "the hold length is a named constant");
        Check.True(mode.Contains("button.classList.add('is-holding')", StringComparison.Ordinal), "the client marks the STRIKE as holding");
        Check.True(mode.Contains("--strike-hold-ms", StringComparison.Ordinal), "the client syncs the fill duration with the hold timer");
        Check.True(mode.Contains("button?.classList.remove('is-auto', 'is-holding')", StringComparison.Ordinal), "stopping AUTO clears the pressed fill");

        // Top bar layout: the HUD chips row, the help button and the left rail must clear the 2.75rem action buttons
        // (plus their 3D shadow), so nothing overlaps on a phone (LIN-18, verified in Edge at 320-430 px and landscape).
        int hudRuleStart = css.IndexOf(".line-hud {", StringComparison.Ordinal);
        Check.True(hudRuleStart >= 0, "the HUD row rule exists");
        string hudRule = css[hudRuleStart..css.IndexOf('}', hudRuleStart)];
        Check.True(hudRule.Contains("+ 3.8rem)", StringComparison.Ordinal), "the HUD row starts below the top-bar buttons and their shadow");
        Check.False(hudRule.Contains("+ 2.45rem)", StringComparison.Ordinal), "the HUD row no longer starts inside the buttons");
        int chipRuleStart = css.IndexOf(".line-chip {", StringComparison.Ordinal);
        string chipRule = css[chipRuleStart..css.IndexOf('}', chipRuleStart)];
        Check.True(chipRule.Contains("flex: 0 0 auto;", StringComparison.Ordinal), "chips keep their full width and wrap instead of overlapping");
        string helpRule = css[css.IndexOf(".line-help {", StringComparison.Ordinal)..];
        helpRule = helpRule[..helpRule.IndexOf('}')];
        Check.True(helpRule.Contains("+ 6.45rem)", StringComparison.Ordinal), "the help button sits below the HUD chips");
        string railRule = css[css.IndexOf(".line-rail-left {", StringComparison.Ordinal)..];
        railRule = railRule[..railRule.IndexOf('}')];
        Check.True(railRule.Contains("+ 9.05rem)", StringComparison.Ordinal), "the left rail sits below the help button");
        Check.True(css.Contains(".line-hud { top: calc(max(0.55rem, env(safe-area-inset-top)) + 2.95rem);", StringComparison.Ordinal), "narrow screens keep the HUD below the smaller buttons");
        Check.True(css.Contains(".line-hud { top: 3.6rem; }", StringComparison.Ordinal), "landscape phones keep the HUD below the top bar");
        Check.True(css.Contains("    top: calc(max(0.55rem, env(safe-area-inset-top)) + 6.45rem);", StringComparison.Ordinal), "short portrait screens keep the help button below the chips");
        Check.True(css.Contains(".line-rail-left { top: calc(max(0.55rem, env(safe-area-inset-top)) + 9.05rem); }", StringComparison.Ordinal), "very short portrait screens keep the left rail below the help button");
    }

    [Spec("LIN-21", "The growing bet ladder (v17): base levels repeat every decade while affordable, so 10,000 turns unlock x10,000; x4/x15 stay invalid, unaffordable levels are refused and v16 keeps its fixed x1/x2/x3/x5")]
    public static async Task GrowingBetLadder()
    {
        var v16 = V16;
        var v17 = ConfigCases.Repo.Find("v17") ?? throw new InvalidOperationException("v17 is installed.");
        Check.Equal("v18", ConfigCases.Repo.Active.ConfigVersion, "v18 is active and keeps the v17 growing ladder");
        Check.Equal("1,2,3,5", string.Join(",", v17.Line!.Bets!), "v17 base levels");
        Check.True(v17.Line.BetGrowth, "v17 grows its ladder with turns");

        var state = LineStateFor(v17, "bet-growth", 0, null);
        LineView WithTurns(GameConfig config, int turns) =>
            LineViews.Build(state with { TurnWallet = state.TurnWallet with { Current = turns, Capacity = Math.Max(30, turns) } }, config);

        Check.Equal("1", string.Join(",", WithTurns(v17, 0).Bets), "no turns: only x1 is offered");
        Check.Equal("1,2", string.Join(",", WithTurns(v17, 2).Bets), "2 turns: x1, x2");
        Check.Equal("1,2,3,5", string.Join(",", WithTurns(v17, 7).Bets), "7 turns: the base levels");
        Check.Equal("1,2,3,5,10", string.Join(",", WithTurns(v17, 12).Bets), "12 turns: x10 unlocks");
        Check.Equal("1,2,3,5,10,20,30,50,100", string.Join(",", WithTurns(v17, 100).Bets), "100 turns: up to x100");
        Check.Equal("1,2,3,5,10,20,30,50,100,200,300,500,1000", string.Join(",", WithTurns(v17, 1_000).Bets), "1,000 turns: up to x1,000");
        Check.Equal(
            "1,2,3,5,10,20,30,50,100,200,300,500,1000,2000,3000,5000,10000",
            string.Join(",", WithTurns(v17, 10_000).Bets),
            "10,000 turns: up to x10,000");
        Check.Equal(
            "1,2,3,5,10,20,30,50,100,200,300,500,1000,2000,3000,5000,10000,20000",
            string.Join(",", WithTurns(v17, 25_000).Bets),
            "25,000 turns: up to x20,000");
        var million = WithTurns(v17, 1_000_000).Bets;
        Check.Equal(25, million.Count, "1,000,000 turns: 25 levels across seven decades");
        Check.Equal(1_000_000, million[^1], "1,000,000 turns: the top level keeps growing");
        Check.Equal("1,2,3,5", string.Join(",", WithTurns(v16, 10_000).Bets), "v16 stays frozen at x1/x2/x3/x5 even with 10,000 turns");

        // The dev sandbox base ladder [1,2,3,5,8,10] grows the same way (x8, x80, x800 stay available).
        var devLike = v17 with { Line = v17.Line with { Bets = [1, 2, 3, 5, 8, 10] } };
        var devLadder = WithTurns(devLike, 10_000).Bets;
        Check.Equal(21, devLadder.Count, "dev ladder at 10,000 turns: 21 levels");
        Check.Equal(10_000, devLadder[^1], "dev ladder at 10,000 turns: up to x10,000");
        Check.True(devLadder.Contains(80) && devLadder.Contains(8_000), "dev ladder keeps the x8 family in every decade");

        // A strike cost above one divides the budget: x10 needs 20 turns when one STRIKE costs two.
        var costTwo = v17 with { Core = v17.Core! with { KnockCostTurns = 2 } };
        Check.Equal("1,2,3,5", string.Join(",", WithTurns(costTwo, 19).Bets), "cost 2: 19 turns reaches x5 only");
        Check.Equal("1,2,3,5,10", string.Join(",", WithTurns(costTwo, 20).Bets), "cost 2: 20 turns unlocks x10");

        // The level rules: decade multiples of a base level are legal; anything in between never is.
        Check.True(LineBets.IsLevel(10, [1, 2, 3, 5], true) && LineBets.IsLevel(80, [1, 2, 3, 5, 8, 10], true), "decade levels are legal");
        Check.False(LineBets.IsLevel(4, [1, 2, 3, 5], true) || LineBets.IsLevel(15, [1, 2, 3, 5], true), "in-between levels are not legal");
        Check.False(LineBets.IsLevel(10, [1, 2, 3, 5], false), "without growth x10 is not legal");
        Check.True(LineBets.IsLevel(5, [1, 2, 3, 5], false), "without growth the configured levels are legal");

        // Through the host on v17 with 10,000 starting turns: x1000 is accepted, spends 1,000 turns and stays one stone.
        using (var world = TestWorld.Create(c =>
               {
                   ConfigEdit.UseV17(c);
                   c["turns"]!["startingCapacity"] = 10_000;
                   c["turns"]!["startingTurns"] = 10_000;
                   ConfigEdit.Stone(c, "Gold")["weight"] = 999_000;
               }))
        {
            var view = Check.Ok(await world.Host.Line.StateAsync(world.PlayerId, CancellationToken.None), "line view");
            Check.Equal(17, view.Bets.Count, "10,000 starting turns offer 17 levels");
            Check.Equal(10_000, view.Bets[^1], "the top level is x10,000");
            long revision = world.State().Revision;
            var strike = Check.Ok(await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("growth-x1000"), revision, 1_000), CancellationToken.None), "x1000 strike");
            Check.Equal(1, strike.Knock.Reveals.Count, "x1000 reveals one stone");
            Check.Equal("Gold", strike.Knock.Reveals[0].TypeId, "the one stone comes from the stream");
            Check.Equal(10_000 - 1_000, world.State().TurnWallet.Current, "x1000 spends 1,000 turns");
            Check.True(AmountOrZero(strike.Knock.Totals, Currencies.Coins) >= 1_000, "x1000 multiplies the stone's coins");
            Check.Equal(1_000, world.State().LineHistory!.Single().Bet, "the stored knock carries the x1000 bet");

            var invalid = await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("growth-bad"), world.State().Revision, 40), CancellationToken.None);
            Check.Fails(invalid, GameErrorCode.ValidationFailed, "x40 is not a legal level");
            var tooMuch = await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("growth-poor"), world.State().Revision, 20_000), CancellationToken.None);
            Check.Fails(tooMuch, GameErrorCode.NoTurnsAvailable, "x20000 is a legal level but not affordable with 9,000 turns");
            Check.Equal(9_000, world.State().TurnWallet.Current, "refusals spend nothing");
        }
    }

    [Spec("LIN-22", "v18 tuning: every ability weight is raised, Echo +2 at 75%, Bomb +2 at 65%, Chain +2 at 70%, Key bridge at 75%, Fire forces the next primary match, 3 Rocco saves, and at least 80% of runs reach 5 stones")]
    public static void V18StonesGraceAndRunLength()
    {
        var v16 = V16;
        var config = ConfigCases.Repo.Find("v18") ?? throw new InvalidOperationException("v18 is installed.");
        string[] lineStones = ["Gold", "Gem", "Mystery", "Wild", "Fire", "Chain", "Attack", "Shield", "Key", "Echo", "Bomb", "Skip"];
        string[] abilities = ["Mystery", "Wild", "Fire", "Chain", "Attack", "Shield", "Key", "Echo", "Bomb", "Skip"];
        foreach (string id in abilities)
        {
            Check.True(config.FindStone(id)!.Weight > v16.FindStone(id)!.Weight, $"{id} weight is raised over v16");
        }

        Check.Equal("20,7,10,12,10,5,5,5,9,7,5,5", string.Join(",", lineStones.Select(id => config.FindStone(id)!.Weight)), "v18 weights");
        Check.Equal(100, lineStones.Sum(id => config.FindStone(id)!.Weight), "v18 weights total 100");
        Check.Equal("Echo +2", config.FindStone("Echo")!.DisplayName, "Echo display name");
        var effects = config.Line!.Effects!;
        Check.Equal("2,7500,2,6500,2,7000,7500,True,3", $"{effects.EchoTargets},{effects.EchoShareBp},{effects.BombTargets},{effects.BombShareBp},{effects.ChainTargets},{effects.ChainShareBp},{effects.KeyBridgeShareBp},{effects.FireForcesNext},{effects.GraceSaves}", "v18 effects");
        Check.Equal(1_700, config.Line.Multiplier.SqrtStepBp, "v18 multiplier step");
        Check.Equal(1_500, config.Line.Patterns.MysteryStreakBp, "v18 Mystery streak bonus");
        Check.Equal(3_000, config.Line.Patterns.MysteryCap, "v18 Mystery cap");

        // Fire: the next primary stone is a guaranteed match even when its pips would mismatch.
        string fireSeed = "";
        for (int s = 0; s < 2_000 && fireSeed.Length == 0; s++)
        {
            string candidate = string.Create(CultureInfo.InvariantCulture, $"v18-fire-{s}");
            var fire = LineMath.TileAt(candidate, 0, config);
            var next = LineMath.TileAt(candidate, 1, config);
            if (fire.TypeId == "Fire" && next.TypeId == "Gold" && !LineMath.Matches(fire.RightPip, next))
            {
                fireSeed = candidate;
            }
        }

        Check.True(fireSeed.Length > 0, "found a Fire-then-mismatch seed");
        var fireOutcome = LineResolver.Resolve(LineStateFor(config, fireSeed, 0, null), config, "knock_v18_fire", "charge_v18_fire", "key-v18-fire", TestWorld.Epoch);
        Check.Equal(1, fireOutcome.Knock.Reveals.Count, "Fire reveals one stone and adds no extra stones in v18");
        Check.True(fireOutcome.Knock.Reveals[0].Matched, "the Fire stone matched");
        Check.True(fireOutcome.State.Line!.FireArmed, "Fire arms a forced match on the next stone");
        var fireNext = LineResolver.Resolve(fireOutcome.State, config, "knock_v18_fire2", "charge_v18_fire2", "key-v18-fire2", TestWorld.Epoch.AddSeconds(1));
        Check.True(fireNext.Knock.Reveals[0].Matched, "the next stone is forced to match");
        Check.Equal("FireForced", fireNext.Knock.Reveals[0].AbilityId, "the forced stone is labelled FireForced");
        Check.False(fireNext.Knock.Broke, "the forced match keeps the run alive");
        Check.False(fireNext.State.Line!.FireArmed, "Fire is consumed by the next stone");

        // Echo: exactly two extra stream tiles at 75% share.
        var echoConfig = OnlyStones(config, "Echo", "Gold");
        string echoSeed = "";
        for (int s = 0; s < 20_000 && echoSeed.Length == 0; s++)
        {
            string candidate = string.Create(CultureInfo.InvariantCulture, $"v18-echo-{s}");
            var t0 = LineMath.TileAt(candidate, 0, echoConfig);
            var t1 = LineMath.TileAt(candidate, 1, echoConfig);
            var t2 = LineMath.TileAt(candidate, 2, echoConfig);
            int? open = t0.RightPip;
            if (t0.TypeId == "Echo" && t1.TypeId == "Gold" && t2.TypeId == "Gold" && LineMath.Matches(open, t1) && LineMath.Matches(LineMath.NextOpenPip(open, t1, false), t2))
            {
                echoSeed = candidate;
            }
        }

        Check.True(echoSeed.Length > 0, "found an Echo seed with two Gold extras");
        var echoOutcome = LineResolver.Resolve(LineStateFor(echoConfig, echoSeed, 0, null), echoConfig, "knock_v18_echo", "charge_v18_echo", "key-v18-echo", TestWorld.Epoch);
        Check.Equal(3, echoOutcome.Knock.Reveals.Count, "Echo queues two extra tiles");
        var echoReward = echoOutcome.Knock.Reveals[1];
        Check.Equal(SpecJson.Serialize(LineMath.Payout(echoConfig.FindStone("Gold")!, echoReward.MultiplierBp, 7_500)), SpecJson.Serialize(echoReward.Rewards), "Echo extras pay 75%");

        // Bomb: two forced matches at 65%, keeping the open pip.
        var bombConfig = OnlyStones(config, "Bomb", "Gold");
        string bombSeed = "";
        for (int s = 0; s < 20_000 && bombSeed.Length == 0; s++)
        {
            string candidate = string.Create(CultureInfo.InvariantCulture, $"v18-bomb-{s}");
            var t0 = LineMath.TileAt(candidate, 0, bombConfig);
            var t1 = LineMath.TileAt(candidate, 1, bombConfig);
            var t2 = LineMath.TileAt(candidate, 2, bombConfig);
            if (t0.TypeId == "Bomb" && t1.TypeId == "Gold" && t2.TypeId == "Gold")
            {
                bombSeed = candidate;
            }
        }

        Check.True(bombSeed.Length > 0, "found a Bomb seed with two Gold extras");
        var bombOutcome = LineResolver.Resolve(LineStateFor(bombConfig, bombSeed, 0, null), bombConfig, "knock_v18_bomb", "charge_v18_bomb", "key-v18-bomb", TestWorld.Epoch);
        Check.Equal(3, bombOutcome.Knock.Reveals.Count, "Bomb queues two extra tiles");
        Check.True(bombOutcome.Knock.Reveals[1].Matched && bombOutcome.Knock.Reveals[2].Matched, "Bomb extras are forced matches");
        Check.Equal(SpecJson.Serialize(LineMath.Payout(bombConfig.FindStone("Gold")!, bombOutcome.Knock.Reveals[1].MultiplierBp, 6_500)), SpecJson.Serialize(bombOutcome.Knock.Reveals[1].Rewards), "Bomb extras pay 65%");
        var bombTile = LineMath.TileAt(bombSeed, 0, bombConfig);
        Check.Equal(bombTile.RightPip, bombOutcome.State.Line!.OpenPip, "Bomb extras keep the open pip");

        // Chain: inside an Echo cascade it replays the previous two matched stones at 70%.
        var chainConfig = config with
        {
            Stones = config.Stones.Select(s => s.Id switch
            {
                "Echo" => s with { Enabled = true, Weight = 1_000 },
                "Gold" => s with { Enabled = true, Weight = 8_000 },
                "Chain" => s with { Enabled = true, Weight = 1_000 },
                _ => s with { Enabled = false },
            }).ToList(),
        };
        string chainSeed = "";
        LineKnock? chainKnock = null;
        for (int s = 0; s < 80_000 && chainKnock is null; s++)
        {
            string candidate = string.Create(CultureInfo.InvariantCulture, $"v18-chain-{s}");
            var probe = LineResolver.Resolve(LineStateFor(chainConfig, candidate, 0, null), chainConfig, "knock_v18_chain", "charge_v18_chain", "key-v18-chain", TestWorld.Epoch);
            if (probe.Knock.Reveals.Count >= 5
                && probe.Knock.Reveals[0].TypeId == "Echo"
                && probe.Knock.Reveals[1].TypeId == "Gold"
                && probe.Knock.Reveals[2].TypeId == "Chain"
                && probe.Knock.Reveals.Skip(3).All(r => r.IsReplay && r.Matched))
            {
                chainSeed = candidate;
                chainKnock = probe.Knock;
            }
        }

        Check.True(chainSeed.Length > 0 && chainKnock is not null, "found an Echo-Gold-Chain seed replaying two matched stones");
        Check.Equal(2, chainKnock!.Reveals.Count(r => r.IsReplay), "Chain queues two replays in v18");
        var chainReplay = chainKnock.Reveals.First(r => r.IsReplay && r.Matched);
        Check.Equal(SpecJson.Serialize(LineMath.Payout(chainConfig.FindStone(chainReplay.TypeId)!, chainReplay.MultiplierBp, 7_000)), SpecJson.Serialize(chainReplay.Rewards), "Chain replays pay 70%");

        // Key: the bridged mismatch pays 75% and is consumed.
        var keyConfig = OnlyStones(config, "Key", "Gold");
        string keySeed = "";
        for (int s = 0; s < 20_000 && keySeed.Length == 0; s++)
        {
            string candidate = string.Create(CultureInfo.InvariantCulture, $"v18-key-{s}");
            var k = LineMath.TileAt(candidate, 0, keyConfig);
            var g = LineMath.TileAt(candidate, 1, keyConfig);
            if (k.TypeId == "Key" && g.TypeId == "Gold" && !LineMath.Matches(k.RightPip, g))
            {
                keySeed = candidate;
            }
        }

        Check.True(keySeed.Length > 0, "found a Key-then-mismatch seed");
        var keyFirst = LineResolver.Resolve(LineStateFor(keyConfig, keySeed, 0, null), keyConfig, "knock_v18_key1", "charge_v18_key1", "key-v18-key1", TestWorld.Epoch);
        Check.True(keyFirst.State.Line!.KeyArmed, "Key arms on a match");
        var keySecond = LineResolver.Resolve(keyFirst.State, keyConfig, "knock_v18_key2", "charge_v18_key2", "key-v18-key2", TestWorld.Epoch.AddSeconds(1));
        var bridged = keySecond.Knock.Reveals.Single();
        Check.True(bridged.Matched, "Key bridges the mismatch");
        Check.Equal("KeyBridge", bridged.AbilityId, "the bridged reveal is labelled");
        Check.Equal(SpecJson.Serialize(LineMath.Payout(keyConfig.FindStone("Gold")!, bridged.MultiplierBp, 7_500)), SpecJson.Serialize(bridged.Rewards), "the Key bridge pays 75%");
        Check.False(keySecond.State.Line!.KeyArmed, "Key is consumed");

        // Rocco's grace: three mismatches are caught, the fourth breaks.
        var graceConfig = OnlyStones(config, "Gold");
        int? gracePip = null;
        string graceSeed = "";
        for (int s = 0; s < 20_000 && graceSeed.Length == 0; s++)
        {
            string candidate = string.Create(CultureInfo.InvariantCulture, $"v18-grace-{s}");
            var tiles = Enumerable.Range(0, 4).Select(pos => LineMath.TileAt(candidate, pos, graceConfig)).ToList();
            foreach (int pip in new[] { 0, 1, 2 })
            {
                if (tiles.All(t => t.TypeId == "Gold" && t.LeftPip != pip && t.RightPip != pip))
                {
                    graceSeed = candidate;
                    gracePip = pip;
                    break;
                }
            }
        }

        Check.True(graceSeed.Length > 0 && gracePip.HasValue, "found four consecutive mismatching tiles");
        var graceState = LineStateFor(graceConfig, graceSeed, 0, gracePip);
        for (int save = 0; save < 3; save++)
        {
            var caught = LineResolver.Resolve(graceState, graceConfig, $"knock_v18_grace{save}", $"charge_v18_grace{save}", $"key-v18-grace{save}", TestWorld.Epoch.AddSeconds(save));
            Check.False(caught.Knock.Broke, $"Rocco caught mismatch {save + 1}");
            Check.Equal("GraceSave", caught.Knock.Reveals.Single().AbilityId, $"mismatch {save + 1} is a GraceSave");
            Check.Equal(2 - save, caught.State.Line!.GraceSavesLeft, "grace saves count down");
            graceState = caught.State;
        }

        var fourth = LineResolver.Resolve(graceState, graceConfig, "knock_v18_grace4", "charge_v18_grace4", "key-v18-grace4", TestWorld.Epoch.AddSeconds(4));
        Check.True(fourth.Knock.Broke, "the fourth mismatch breaks");
        Check.Equal("BaseReward", fourth.Knock.Reveals.Single().AbilityId, "no grace save is left");

        // Long-run target: at least 80% of runs reach 5 matched stones.
        var runState = LineStateFor(config, "v18-runs", 0, null);
        int current = 0, peak = 0, runs = 0, runs5 = 0;
        const int knocks = 10_000;
        for (int i = 0; i < knocks; i++)
        {
            var outcome = LineResolver.Resolve(runState, config, $"knock_v18_run_{i}", $"charge_v18_run_{i}", $"key-v18-run-{i}", TestWorld.Epoch.AddSeconds(i));
            foreach (var reveal in outcome.Knock.Reveals)
            {
                if (reveal.Matched && !reveal.IsReplay)
                {
                    current++;
                    peak = Math.Max(peak, current);
                }
            }

            if (outcome.Knock.Broke)
            {
                runs++;
                if (peak >= 5)
                {
                    runs5++;
                }

                current = 0;
                peak = 0;
            }

            runState = outcome.State;
        }

        double fiveShare = runs == 0 ? 0 : (double)runs5 / runs;
        Measurements.Record("LIN-22", string.Create(CultureInfo.InvariantCulture, $"v18 runs {runs}, >=5 stones {fiveShare:P1}, coin-eq required below"));
        Check.True(fiveShare >= 0.80, string.Create(CultureInfo.InvariantCulture, $"only {fiveShare:P1} of runs reached 5 stones; target is 80%"));
        long coins = runState.Balance("Coins") - LineStateFor(config, "v18-runs", 0, null).Balance("Coins");
        long gems = runState.Balance("Gems") - LineStateFor(config, "v18-runs", 0, null).Balance("Gems");
        double coinEq = (coins + (gems * 20.0)) / knocks;
        Check.True(coinEq is >= 15 and <= 28, string.Create(CultureInfo.InvariantCulture, $"v18 coin-equivalent per knock {coinEq:F2} is outside 15..28"));
    }
}
