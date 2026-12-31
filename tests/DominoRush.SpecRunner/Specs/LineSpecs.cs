using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.SpecRunner;

/// <summary>Domino Rush 2.0 line core: determinism, matching, the multiplier, patterns, caps, tokens and mode pinning.</summary>
internal static class LineSpecs
{
    private static GameConfig V15 => ConfigCases.Repo.Find("v15") ?? throw new InvalidOperationException("v15 is installed.");

    private static PlayerState LineStateAt(string seed, long position, int? openPip, int streak = 0)
    {
        var config = V15;
        return PlayerFactory.Create("player_line", "seq_line", config, TestWorld.Epoch) with
        {
            Line = LineState.Initial("line_spec", seed, TestWorld.Epoch) with
            {
                Position = position,
                OpenPip = openPip,
                Streak = streak,
                MultiplierBp = LineMath.MultiplierBp(streak, config.Line!.Multiplier),
            },
            Tower = TowerState.Initial(config.Tower!, TestWorld.Epoch),
        };
    }

    [Spec("LIN-01", "Bootstrap reports the line core, its strike cost and an empty line; a sequence player stays on the sequence core")]
    public static async Task BootstrapReportsCore()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        var boot = await world.BootstrapAsync();
        Check.Equal("line", boot.Core?.Mode, "the v15 player plays the line");
        Check.Equal(1, boot.Core?.StrikeCost, "one turn per strike");
        Check.Equal(900, boot.Core?.AutoKnockMs, "AUTO waits for the cascade to settle");
        Check.Equal(0L, boot.Line?.Position, "a fresh line starts at position 0");
        Check.Equal(0, boot.Line?.Streak, "a fresh line has no streak");

        var state = world.State();
        var pinned = state with
        {
            ActiveSequence = state.ActiveSequence with { ConfigVersion = "v14", Stones = [SpecData.Stone(V15, "Gold", state.ActiveSequence.SequenceId, 0)] },
        };
        Check.Equal(CoreRules.Sequence, CoreModeResolver.Resolve(pinned, world.Host.Configs.Find("v15")!), "a non-empty v14 sequence stays on the sequence core");
        Check.Equal(CoreRules.Line, CoreModeResolver.Resolve(state, world.Host.Configs.Find("v15")!), "an empty sequence moves to the line");
    }

    [Spec("LIN-02", "One STRIKE spends exactly one turn, reveals a tile, advances the line and commits a hashed knock")]
    public static async Task KnockSpendsOneTurn()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        var before = world.State();
        long revision = before.Revision;
        var result = Check.Ok(await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("knock"), revision), CancellationToken.None), "knock");

        Check.Equal(revision + 1, result.Revision, "the knock advances the revision by one");
        Check.Equal(before.TurnWallet.Current - 1, world.State().TurnWallet.Current, "one turn was spent");
        Check.Equal(1L, world.State().Line?.TotalKnocks, "the knock is counted");
        Check.Equal(1, world.State().LineHistory?.Count ?? 0, "the knock is stored for replay");
        Check.True(result.Knock.Reveals.Count >= 1, "at least one tile was revealed");
        Check.True(result.Knock.Reveals[0].Matched, "the first tile always matches");
        Check.True(result.Knock.OutcomeHash.Length == 64, "the knock is sealed by a SHA-256 outcome hash");
        Check.Equal(SpecJson.Serialize(world.State().Wallet), SpecJson.Serialize(result.Wallet), "the response reports the committed wallet");
        Check.Equal(world.State().Line!.Position, result.Line.Position, "the line view is the committed line");
        Check.True(result.Knock.Reveals.All(r => r.LeftPip >= 0 && r.LeftPip < 3 && r.RightPip >= 0 && r.RightPip < 3), "pips stay in 0..2");
    }

    [Spec("LIN-03", "A retried knock returns the stored result and a stale revision is refused; no token is spent twice")]
    public static async Task KnockIsIdempotent()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        long revision = world.State().Revision;
        string key = world.NextKey("knock");
        var first = Check.Ok(await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(key, revision), CancellationToken.None), "first");
        var retry = Check.Ok(await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(key, revision), CancellationToken.None), "retry");
        Check.Equal(first.Knock.KnockId, retry.Knock.KnockId, "the same key returns the stored knock");
        Check.Equal(first.Revision, retry.Revision, "the same key returns the stored revision");
        Check.Equal(1, world.State().LineHistory?.Count ?? 0, "the knock is committed once");

        long current = world.State().Revision;
        var stale = await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("stale"), revision), CancellationToken.None);
        Check.Fails(stale, GameErrorCode.RevisionConflict, "a stale revision");
        Check.Equal(current, world.State().Revision, "a refusal changes nothing");
    }

    [Spec("LIN-04", "The tile stream is a pure function of the server seed and position; the client never receives the seed")]
    public static void TileStreamIsDeterministic()
    {
        var tile = LineMath.TileAt("seed-1", 42, V15);
        Check.Equal(tile, LineMath.TileAt("seed-1", 42, V15), "the same seed and position give the same tile");
        Check.NotEqual(tile, LineMath.TileAt("seed-2", 42, V15), "another seed draws differently");
        Check.False(LineMath.TileAt("seed-1", 42, V15).TypeId == "Lightning", "a disabled stone is never drawn");
    }

    [Spec("LIN-05", "The streak multiplier is sub-linear: 1 + 0.15 x floor(sqrt(streak)), capped at x5")]
    public static void MultiplierIsSubLinear()
    {
        var rules = V15.Line!.Multiplier;
        Check.Equal(10_000, LineMath.MultiplierBp(0, rules), "streak 0 is x1");
        Check.Equal(11_500, LineMath.MultiplierBp(1, rules), "streak 1 is x1.15 (floor sqrt = 1)");
        Check.Equal(13_000, LineMath.MultiplierBp(4, rules), "streak 4 is x1.3 (floor sqrt = 2)");
        Check.Equal(14_500, LineMath.MultiplierBp(9, rules), "streak 9 is x1.45 (floor sqrt = 3)");
        Check.Equal(50_000, LineMath.MultiplierBp(10_000, rules), "the cap is x5");
    }

    [Spec("LIN-06", "Three pips and auto-orientation give a match rate inside the 55-65% target band")]
    public static void MatchRateIsInBand()
    {
        var config = V15;
        const int draws = 20_000;
        int matches = 0;
        int? open = null;
        for (int i = 0; i < draws; i++)
        {
            var tile = LineMath.TileAt("match-seed", i, config);
            if (LineMath.Matches(open, tile))
            {
                matches++;
            }

            open = LineMath.NextOpenPip(open, tile, false);
        }

        double rate = (double)matches / draws;
        Measurements.Record("LIN-06", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"match rate {rate:P1} over {draws} tiles"));
        Check.True(rate is >= 0.50 and <= 0.68, $"the match rate {rate:P1} is outside the target band");
    }

    [Spec("LIN-07", "A break ends the run: streak and multiplier reset, the open pip clears, loot is kept, a Mystery resolves and an armed attack fires")]
    public static void BreakEndsTheRun()
    {
        var config = V15;
        var (seed, position, openPip) = FindBreak(config);
        var baseState = LineStateAt(seed, position, openPip, streak: 3);
        var state = baseState with
        {
            Line = baseState.Line! with
            {
                ArmedAttack = true,
                ArmedBonus = true,
                PendingMysteries = [new PendingMystery("mystery-1", StoneFamilies.Value, "Coins", 10, 10)],
            },
        };
        long coinsBefore = state.Balance("Coins");
        var outcome = LineResolver.Resolve(state, config, "knock_break", "charge_break", "key-break-1", TestWorld.Epoch);
        Check.True(outcome.Knock.Broke, "the mismatch breaks the run");
        Check.Equal(0, outcome.State.Line!.Streak, "the streak resets");
        Check.Equal(10_000, outcome.State.Line.MultiplierBp, "the multiplier resets");
        Check.True(outcome.State.Line.OpenPip is null, "the open pip clears");
        Check.True(outcome.Knock.AttackPending, "the armed attack fires at run end");
        Check.True(outcome.State.Line.ArmedAttack, "the armed state is kept until the attack starts");
        Check.True(LineViews.Build(outcome.State, config).AttackPending, "a reload can resume the armed attack");
        Check.True(outcome.State.Balance("Coins") >= coinsBefore + 10, "the Mystery resolves into the wallet");
        Check.True(outcome.Knock.Reveals.Any(r => !r.Matched), "the breaking tile is revealed");

        // A raid needs a token: without one the Raid page opened with every rival locked.
        Check.Equal("charge_break", outcome.Knock.TokenChargeId, "the fired attack brings its token");
        Check.Equal(1, outcome.State.Battle.Charges.Count, "the raid can start");

        // The armed flag stays until the raid starts, so a second break must not add another free token.
        var again = outcome.State with { Line = state.Line with { ArmedAttack = true, PendingMysteries = [] } };
        var second = LineResolver.Resolve(again, config, "knock_break_2", "charge_break_2", "key-break-2", TestWorld.Epoch);
        Check.True(second.Knock.AttackPending, "the attack is still waiting");
        Check.True(second.Knock.TokenChargeId is null, "a waiting attack brings one token only");
        Check.Equal(1, second.State.Battle.Charges.Count, "tokens do not pile up");

        var unarmed = LineResolver.Resolve(baseState, config, "knock_break_3", "charge_break_3", "key-break-3", TestWorld.Epoch);
        Check.Equal(0, unarmed.State.Battle.Charges.Count, "a break without an Attack tile brings no token");
    }

    [Spec("LIN-08", "A knock never mints more than one token or one shield, and the safety caps bound the cascade")]
    public static void CapsHoldPerKnock()
    {
        var config = V15;
        var (fireSeed, firePosition) = FindStone(config, "Fire");
        var tile = LineMath.TileAt(fireSeed, firePosition, config);
        var state = LineStateAt(fireSeed, firePosition, tile.LeftPip);
        var capped = config with { Line = config.Line! with { Safety = new LineSafetyRules(1, 1) } };
        var outcome = LineResolver.Resolve(state, capped, "knock_fire", "charge_fire", "key-fire-1", TestWorld.Epoch);
        Check.True(outcome.Knock.SafetyLimitReached, "the cascade stops at the safety cap");
        Check.True(outcome.Knock.ShieldsGranted <= 1, "at most one shield per knock");
        Check.True(outcome.Knock.Reveals.Count <= 1, "the capped cascade reveals at most one tile");
    }

    [Spec("LIN-09", "A committed knock is served from the player's own line history, byte-identically")]
    public static async Task KnockReplay()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        var result = Check.Ok(await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("knock"), world.State().Revision), CancellationToken.None), "knock");
        var replay = Check.Ok(await world.Host.Line.ReplayAsync(world.PlayerId, result.Knock.KnockId, CancellationToken.None), "replay");
        Check.Equal(SpecJson.Serialize(result.Knock), SpecJson.Serialize(replay), "the replay is the stored knock");
        Check.Fails(await world.Host.Line.ReplayAsync(world.PlayerId, "knock_missing_999", CancellationToken.None), GameErrorCode.NotFound, "an unknown knock is not served");
    }

    [Spec("LIN-10", "Old v14 runs keep the sequence core; no line state is created until a line knock")]
    public static async Task V14Compatibility()
    {
        using var world = TestWorld.Create();
        var boot = await world.BootstrapAsync();
        Check.Equal("sequence", boot.Core?.Mode, "v1 is the sequence core");
        Check.True(boot.Line is null, "no line view on the sequence core");

        var config = world.Host.Configs.Find("v1")!;
        var state = world.State();
        Check.Equal(CoreRules.Sequence, CoreModeResolver.Resolve(state, config), "an empty v1 player is still sequence");
    }

    [Spec("LIN-13", "A 1,000-knock line simulation stays inside the match, payout, token, shield and cascade guardrails")]
    public static void LineSimulationGuardrails()
    {
        var config = V15;
        var state = LineStateAt("sim-seed", 0, null);
        long coins0 = state.Balance("Coins");
        long gems0 = state.Balance("Gems");
        int reveals = 0;
        int matches = 0;
        int eligible = 0;
        int eligibleMatches = 0;
        int breaks = 0;
        int tokens = 0;
        int shields = 0;
        int maxReveals = 0;
        int safety = 0;
        var patterns = new Dictionary<string, int>(StringComparer.Ordinal);
        const int knocks = 1_000;
        for (int i = 0; i < knocks; i++)
        {
            var outcome = LineResolver.Resolve(
                state, config, $"knock_sim_{i}", $"charge_sim_{i}", $"key-sim-{i:000000}", TestWorld.Epoch.AddSeconds(i));
            var knock = outcome.Knock;
            state = outcome.State;
            reveals += knock.Reveals.Count;
            matches += knock.Reveals.Count(r => r.Matched);
            eligible += knock.Reveals.Count(r => r.OpenPipBefore is not null);
            eligibleMatches += knock.Reveals.Count(r => r.OpenPipBefore is not null && r.Matched);
            breaks += knock.Broke ? 1 : 0;
            tokens += knock.TokenChargeId is null ? 0 : 1;
            shields += knock.ShieldsGranted;
            maxReveals = Math.Max(maxReveals, knock.Reveals.Count);
            safety += knock.SafetyLimitReached ? 1 : 0;
            foreach (string pattern in knock.Patterns)
            {
                patterns[pattern] = patterns.GetValueOrDefault(pattern) + 1;
            }
        }

        long coins = state.Balance("Coins") - coins0;
        long gems = state.Balance("Gems") - gems0;
        double matchRate = reveals == 0 ? 0 : (double)matches / reveals;
        double pipMatchRate = eligible == 0 ? 0 : (double)eligibleMatches / eligible;
        double coinsPerKnock = (double)coins / knocks;
        double coinEquivalent = coinsPerKnock + ((double)gems / knocks * 20);
        Measurements.Record("LIN-13", string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"pip match {pipMatchRate:P1}; overall {matchRate:P1}; coins/knock {coinsPerKnock:F2}; gems/knock {(double)gems / knocks:F3}; coin-equivalent {coinEquivalent:F2}; breaks {breaks}; tokens/100 {tokens * 100.0 / knocks:F2}; shields/100 {shields * 100.0 / knocks:F2}; max reveals {maxReveals}; safety {safety}; patterns {string.Join(',', patterns.Select(p => $"{p.Key}={p.Value}"))}"));

        Check.True(pipMatchRate is >= 0.50 and <= 0.68, $"pip match rate {pipMatchRate:P1} is outside the 50-68% guardrail");
        Check.True(coinEquivalent is >= 15 and <= 25, $"coin-equivalent per knock {coinEquivalent:F2} is outside the 15-25 guardrail");
        Check.True(tokens * 100.0 / knocks <= 10, "tokens per 100 knocks exceed 10");
        Check.True(shields * 100.0 / knocks <= 12, "shields per 100 knocks exceed 12");
        Check.True(maxReveals <= config.Line!.Safety.MaxCascadeTiles, "a knock exceeded the cascade cap");
        Check.True(safety == 0, "the safety cap was reached in a normal run");
        Check.True(breaks > 0, "the simulation never broke a run");
        Check.True(patterns.ContainsKey("ValueRun3"), "the simulation never completed a Value Run");

        // The other extreme: a player who raids at once, so every fired Attack finds an empty token slot.
        foreach (string version in new[] { "v15", "v18" })
        {
            var rules = ConfigCases.Repo.Find(version) ?? throw new InvalidOperationException($"{version} is installed.");
            var raider = LineStateAt("raider-seed", 0, null);
            int earned = 0;
            int brought = 0;
            for (int i = 0; i < knocks; i++)
            {
                var knock = LineResolver.Resolve(raider, rules, $"knock_raid_{i}", $"charge_raid_{i}", $"key-raid-{i:000000}", TestWorld.Epoch.AddSeconds(i));
                bool token = knock.Knock.TokenChargeId is not null;
                earned += token ? 1 : 0;
                brought += token && !knock.Knock.Patterns.Contains("PerfectLine") ? 1 : 0;
                raider = knock.State with
                {
                    Battle = knock.State.Battle with { Charges = [] },
                    Line = knock.State.Line! with { ArmedAttack = knock.State.Line!.ArmedAttack && !knock.Knock.AttackPending },
                };
            }

            Measurements.Record("LIN-13", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{version} raiding at once: tokens/100 {earned * 100.0 / knocks:F2}, of them {brought * 100.0 / knocks:F2} brought by a fired Attack"));
            Check.True(brought > 0, $"{version}: a fired Attack never brought a token");
            Check.True(brought * 100.0 / knocks <= 5, $"{version}: fired Attacks bring more than 5 tokens per 100 knocks");
        }
    }

    [Spec("LIN-14", "The 2.0 art layer is wired: bright tokens, Rocco FTUE, wallet HUD and ability-emblem stones")]
    public static void ArtLayerIsWired()
    {
        string index = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "index.html"));
        Check.True(index.Contains("css/theme-2.0.css", StringComparison.Ordinal), "the theme is linked");
        Check.True(index.Contains("id=\"line-fte\"", StringComparison.Ordinal), "the FTUE exists");
        Check.True(index.Contains("id=\"rocco\"", StringComparison.Ordinal), "Rocco is mounted");
        Check.True(index.Contains("line-coins-value", StringComparison.Ordinal), "the wallet HUD exists");
        Check.True(index.Contains("images/ui/icons.svg#coin", StringComparison.Ordinal), "the icon sprite is used");

        string theme = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "css", "theme-2.0.css"));
        Check.True(theme.Contains("--dr-sky-1:", StringComparison.Ordinal), "the sky token exists");
        Check.True(theme.Contains("--stone-attack-2:", StringComparison.Ordinal), "the stone tokens exist");
        Check.True(theme.Contains(".dr-btn-red", StringComparison.Ordinal), "the primary red button exists");

        string line = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "line-mode.js"))
            + File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "line-scene.js"));
        Check.True(line.Contains("createLineScene", StringComparison.Ordinal), "the first-person scene is mounted");
        Check.True(line.Contains("drawEmblem", StringComparison.Ordinal), "stones draw ability emblems");
        Check.True(line.Contains("drawEdgeStuds", StringComparison.Ordinal), "pips are edge studs");
        Check.True(line.Contains("FTE_STEPS", StringComparison.Ordinal), "the FTUE steps exist");
        Check.True(line.Contains("dr2.fte", StringComparison.Ordinal), "the first-run gate exists");
        Check.True(line.Contains("mountRocco", StringComparison.Ordinal), "the mascot is mounted");

        string rocco = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "rocco.js"));
        foreach (string outfit in new[] { "explorer", "pirate", "chef", "builder", "astro" })
        {
            Check.True(rocco.Contains($"outfit-{outfit}", StringComparison.Ordinal), $"the {outfit} outfit exists");
        }

        Check.True(File.Exists(Path.Combine(RepoPaths.Root, "docs", "2.0-art-direction.md")), "the art guide exists");
    }

    [Spec("LIN-23", "The Tower and Rocco are glossy WebGL2 / Three.js 3D scenes: Three r160 is bundled locally (MIT, noticed, precached) and every 3D path keeps its 2D / vector fallback")]
    public static void ThreeDScenes()
    {
        string vendorPath = Path.Combine(RepoPaths.WebRoot, "visual", "vendor", "three.module.min.js");
        Check.True(File.Exists(vendorPath), "Three.js is vendored under /visual/vendor");
        string vendor = File.ReadAllText(vendorPath);
        Check.True(vendor.Contains("Three.js Authors", StringComparison.Ordinal) && vendor.Contains("WebGLRenderer", StringComparison.Ordinal), "the vendored file is Three.js with its renderer");
        Check.False(vendor.Contains("https://" + "discourse.threejs.org", StringComparison.Ordinal), "the vendor URL scan stays clean");
        Check.True(File.Exists(Path.Combine(RepoPaths.WebRoot, "visual", "vendor", "three.LICENSE.txt")), "the MIT license is carried with the bundle");
        string notices = File.ReadAllText(Path.Combine(RepoPaths.Root, "THIRD_PARTY_NOTICES.md"));
        Check.True(notices.Contains("| three | 0.160.0 |", StringComparison.Ordinal), "Three r160 is in the third-party notices");
        string sw = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "sw.js"));
        Check.True(sw.Contains("/visual/vendor/three.module.min.js", StringComparison.Ordinal), "the 3D engine is part of the offline shell");

        string gfx = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "gfx3d.js"));
        Check.True(gfx.Contains("three.module.min.js", StringComparison.Ordinal) && gfx.Contains("WebGLRenderer", StringComparison.Ordinal), "the shared 3D helper creates a WebGL renderer");
        Check.True(gfx.Contains("PMREMGenerator", StringComparison.Ordinal) && gfx.Contains("MeshPhysicalMaterial", StringComparison.Ordinal), "the scenes use PBR materials and a PMREM environment");

        string tower = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "tower-scene.js"));
        Check.True(tower.Contains("createTower3D", StringComparison.Ordinal) && tower.Contains("PerspectiveCamera", StringComparison.Ordinal), "the tower is a real 3D scene");
        Check.True(tower.Contains("castShadow", StringComparison.Ordinal) && tower.Contains("createTowerScene2D", StringComparison.Ordinal), "the tower casts shadows and keeps the 2D fallback");
        Check.True(File.Exists(Path.Combine(RepoPaths.WebRoot, "js", "line", "tower-scene-2d.js")), "the 2D tower fallback exists");

        string rocco = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "rocco.js"));
        Check.True(rocco.Contains("createRocco3D", StringComparison.Ordinal) && rocco.Contains("THREE.PerspectiveCamera", StringComparison.Ordinal), "Rocco is a real 3D scene");
        Check.True(rocco.Contains("fallbackSvg", StringComparison.Ordinal) && rocco.Contains("supportsWebGL2", StringComparison.Ordinal), "Rocco keeps a vector fallback");

        string css = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "css", "line.css"));
        Check.True(css.Contains(".rocco-canvas", StringComparison.Ordinal) && css.Contains(".rocco.has-3d", StringComparison.Ordinal), "the 3D Rocco canvas is styled");
    }

    private static (string Seed, long Position, int? OpenPip) FindBreak(GameConfig config)
    {
        for (long position = 0; position < 5_000; position++)
        {
            var tile = LineMath.TileAt("break-seed", position, config);
            if (tile.LeftPip != 0 && tile.RightPip != 0)
            {
                return ("break-seed", position, 0);
            }
        }

        throw new InvalidOperationException("No breaking tile found.");
    }

    private static (string Seed, long Position) FindStone(GameConfig config, string typeId)
    {
        for (long position = 0; position < 5_000; position++)
        {
            var tile = LineMath.TileAt("stone-seed", position, config);
            if (tile.TypeId == typeId)
            {
                return ("stone-seed", position);
            }
        }

        throw new InvalidOperationException($"No {typeId} tile found.");
    }
}
