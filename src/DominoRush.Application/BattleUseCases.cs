using System.Globalization;
using System.Text.Json;
using DominoRush.Domain;

namespace DominoRush.Application;

public sealed record AttackStartResponse(long Revision, AttackSessionView Session, int ChargesLeft);

public sealed record AttackSubmitResponse(long Revision, AttackResult Result, AttackTarget Target, IReadOnlyList<RewardAmount> Wallet, int ChargesLeft);

public sealed record AttackLogResponse(IReadOnlyList<AttackLogView> Log, int Shields, int MaxShields, long AttacksMade, long AttacksReceived);

/// <summary>A possible target and the shields it held when it was read (the snapshot of a session against it).</summary>
public sealed record AttackCandidate(AttackTarget Target, int Shields)
{
    /// <summary>The player's Elo rating (Domino Rush 2.0 line attacks); 1000 for a v14 target.</summary>
    public int Rating { get; init; } = 1000;

    /// <summary>The tower zone ids the attacker may pick; null when the target has no tower.</summary>
    public IReadOnlyList<string>? TowerZones { get; init; }

    /// <summary>The visible tower floors with the tribute they hold, for the raid picker; null without a tower.</summary>
    public IReadOnlyList<AttackRivalZoneView>? TowerZoneDetails { get; init; }
}

/// <summary>One visible tower floor of a rival: what the raid screen shows before the attacker picks it.</summary>
public sealed record AttackRivalZoneView(string Id, string DisplayName, long Tribute, long TributeCap, int Level);

/// <summary>A real rival the line's attack screen can show: a revenge target first, then players of similar rating.</summary>
public sealed record AttackRivalView(string Kind, string TargetId, string DisplayName, int Level, int Rating, int Shields, bool Revenge, string? RevengeOf = null)
{
    /// <summary>The rival's visible tower floors in tower order, with their current tribute; empty without a tower.</summary>
    public IReadOnlyList<AttackRivalZoneView> Zones { get; init; } = [];
}

/// <summary><see cref="NextMultiplier"/> is the multiplier of the oldest armed attack token, the one the next raid uses.</summary>
public sealed record AttackRivalsResponse(IReadOnlyList<AttackRivalView> Rivals, int Rating, int Charges, int Shields, int NextMultiplier = 0);

/// <summary>
/// Attack start, submit and log (continuation spec 3, 4). Never holds two player locks: real targets are read without a
/// lock before the attacker's intent, and the defender's impact is committed under the defender's lock alone, before the
/// attacker's commit. That impact is idempotent per session (<see cref="BattleState.Incoming"/>) and independent of the
/// tap, so a retried or concurrent submit can never hit a defender twice or consume a shield twice.
/// </summary>
public sealed class BattleFeature(GameContext context)
{
    public const string StartOperation = "attack-start";
    public const string SubmitOperation = "attack-submit";
    public const string DefendOperation = "attack-defend";

    /// <summary>Stream purpose of the target draw; the context is the session id.</summary>
    public const string TargetPurpose = "battle-target";

    /// <summary>Players read per start at most (pilot scale; a database adapter would index levels instead).</summary>
    public const int MaxPlayersScanned = 500;

    public const int IncomingKept = 100;

    /// <summary>v14-compatible overload: an attack without a chosen tower zone or a pinned rival.</summary>
    public Task<GameResult<AttackStartResponse>> StartAsync(string playerId, string idempotencyKey, long expectedRevision, string? revengeOf, CancellationToken cancellationToken) =>
        StartAsync(playerId, idempotencyKey, expectedRevision, revengeOf, null, null, cancellationToken);

    public Task<GameResult<AttackStartResponse>> StartAsync(string playerId, string idempotencyKey, long expectedRevision, string? revengeOf, string? zoneId, CancellationToken cancellationToken) =>
        StartAsync(playerId, idempotencyKey, expectedRevision, revengeOf, zoneId, null, cancellationToken);

    public async Task<GameResult<AttackStartResponse>> StartAsync(string playerId, string idempotencyKey, long expectedRevision, string? revengeOf, string? zoneId, string? targetId, CancellationToken cancellationToken)
    {
        if (revengeOf is not null && !RequestValidation.IsValidEntityId(revengeOf))
        {
            return GameErrors.Validation("revengeOf has an invalid format.");
        }

        if (zoneId is not null && !RequestValidation.IsValidEntityId(zoneId))
        {
            return GameErrors.Validation("zoneId has an invalid format.");
        }

        if (targetId is not null && !RequestValidation.IsValidEntityId(targetId))
        {
            return GameErrors.Validation("targetId has an invalid format.");
        }

        var candidates = context.Configs.Active.Battle is null ? [] : await CandidatesAsync(playerId, cancellationToken);
        return await MetaMutation.ExecuteAsync(
            context, playerId, idempotencyKey, expectedRevision, StartOperation,
            MetaFingerprint.Of(StartOperation, expectedRevision, revengeOf ?? string.Empty, zoneId ?? string.Empty, targetId ?? string.Empty),
            input => Start(input, candidates, revengeOf, zoneId, targetId),
            cancellationToken);
    }

    /// <summary>
    /// The line's attack screen targets: a revenge target first, then real players of similar rating. When no real
    /// rival is available (solo/offline play or everyone is on cooldown) a practice rival fills in so raids stay playable.
    /// </summary>
    public async Task<GameResult<AttackRivalsResponse>> RivalsAsync(string playerId, CancellationToken cancellationToken)
    {
        if (context.Configs.Active.Battle is not { } rules)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "Attacks are not part of the active configuration.");
        }

        var candidates = await CandidatesAsync(playerId, cancellationToken);
        return await MetaRead.ExecuteAsync(context, playerId, input =>
        {
            var now = input.Now;
            var state = input.State;
            int rating = state.Battle.Rating;
            var cooldowns = state.Battle.Cooldowns.Where(c => c.Until > now).ToList();
            bool OnCooldown(string id) => cooldowns.Any(c => string.Equals(c.TargetId, id, StringComparison.Ordinal));
            var revengeEntry = state.Battle.Log.LastOrDefault(l => l.Role == AttackRoles.Defender && BattleMath.CanRevenge(l, rules, now));
            var revenge = revengeEntry is null ? null : candidates.FirstOrDefault(c => c.Target.TargetId == revengeEntry.OpponentId);

            var pool = candidates.Where(c => !OnCooldown(c.Target.TargetId)).ToList();
            var band = pool.Where(c => Math.Abs(c.Rating - rating) <= 100).ToList();
            if (band.Count == 0)
            {
                band = pool.Where(c => Math.Abs(c.Rating - rating) <= 400).ToList();
            }

            var ordered = new List<AttackCandidate>();
            if (revenge is not null)
            {
                ordered.Add(revenge);
            }

            ordered.AddRange(band
                .Where(c => revenge is null || c.Target.TargetId != revenge.Target.TargetId)
                .OrderBy(c => Math.Abs(c.Rating - rating))
                .ThenBy(c => c.Target.TargetId, StringComparer.Ordinal)
                .Take(3 - ordered.Count));
            if (CoreModeResolver.IsLine(state, input.Active) && ordered.Count == 0)
            {
                var day = BattleMath.DayOf(now);
                var daily = DailyRivals(state, rules, day, input.Random);
                ordered.AddRange(PracticeCandidates(input.Active, rules, daily, state.Progression.Level, rating)
                    .Where(c => !OnCooldown(c.Target.TargetId))
                    .Take(3));
            }

            return new AttackRivalsResponse(
                ordered.Select(c => new AttackRivalView(
                    c.Target.Kind, c.Target.TargetId, c.Target.DisplayName, c.Target.Level, c.Rating, c.Shields,
                    revengeEntry is not null && c.Target.TargetId == revengeEntry.OpponentId,
                    revengeEntry is not null && c.Target.TargetId == revengeEntry.OpponentId ? revengeEntry.SessionId : null)
                {
                    Zones = c.TowerZoneDetails ?? [],
                }).ToList(),
                rating,
                state.Battle.Charges.Count,
                state.Battle.Shields,
                state.Battle.Charges.Count > 0 ? state.Battle.Charges[0].Multiplier : 0);
        }, cancellationToken);
    }

    public async Task<GameResult<AttackSubmitResponse>> SubmitAsync(string playerId, string idempotencyKey, long expectedRevision, string sessionId, long? tapMs, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidEntityId(sessionId))
        {
            return GameErrors.Validation("sessionId has an invalid format.");
        }

        if (!RequestValidation.IsValidIdempotencyKey(idempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        string fingerprint = MetaFingerprint.Of(SubmitOperation, expectedRevision, sessionId, tapMs?.ToString(CultureInfo.InvariantCulture) ?? "none");
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        // A retry gets the stored answer; a stale revision is refused before anything touches the defender.
        if (MetaMutation.Replay<AttackSubmitResponse>(document, idempotencyKey, SubmitOperation, fingerprint) is { } stored)
        {
            return stored;
        }

        if (document.State.Revision != expectedRevision)
        {
            return GameErrors.RevisionConflict(document.State.Revision);
        }

        if (context.Configs.Active.Battle is not { } rules)
        {
            return FeatureOff();
        }

        if (document.State.Battle.ActiveSession is not { Status: AttackSessionStatus.Open } session || session.SessionId != sessionId)
        {
            return SessionClosed();
        }

        // The tap is judged once, before the defender is touched: an impossible tap is refused and changes nothing.
        var judged = session.TimingMode == AttackTimingModes.Stoke && context.Configs.Active.Stoke is { } stoke
            ? BattleMath.JudgeStoke(session, tapMs, context.Clock.UtcNow, rules, stoke)
            : BattleMath.Judge(session, tapMs, context.Clock.UtcNow, rules);
        if (!judged.IsSuccess)
        {
            return judged.Error;
        }

        IncomingAttack? impact = null;
        if (session.Target.Kind == AttackTargetKinds.Player)
        {
            var defended = await CommitRetry.RunAsync(() => DefendAsync(playerId, session, judged.Value, document.State.Battle.Rating, cancellationToken));
            if (!defended.IsSuccess)
            {
                return defended.Error;
            }

            impact = defended.Value;
        }

        return await MetaMutation.ExecuteAsync(
            context, playerId, idempotencyKey, expectedRevision, SubmitOperation, fingerprint,
            input => Submit(input, sessionId, judged.Value, impact),
            cancellationToken);
    }

    public Task<GameResult<AttackLogResponse>> LogAsync(string playerId, CancellationToken cancellationToken) =>
        MetaRead.ExecuteAsync(context, playerId, input =>
        {
            var view = BattleViews.Build(input.State, input.Active, input.Now);
            var battle = input.State.Battle;
            return new AttackLogResponse(view?.Log ?? [], battle.Shields, view?.MaxShields ?? 0, battle.AttacksMade, battle.AttacksReceived);
        }, cancellationToken);

    /// <summary>Starts a session: the oldest charge is locked, the target and its shields are frozen, the seed is fixed.</summary>
    public static GameResult<MetaChange<AttackStartResponse>> Start(MetaInput input, IReadOnlyList<AttackCandidate> candidates, string? revengeOf, string? zoneId, string? targetId = null)
    {
        if (input.Active.Battle is not { } rules)
        {
            return FeatureOff();
        }

        var state = input.State;
        var battle = state.Battle;
        bool lineMode = CoreModeResolver.IsLine(state, input.Active);
        if (battle.ActiveSession is { Status: AttackSessionStatus.Open } open)
        {
            return new GameError(GameErrorCode.NotReady, "Finish the attack in progress first.", new Dictionary<string, object?> { ["sessionId"] = open.SessionId });
        }

        if (battle.Charges.Count == 0)
        {
            return new GameError(GameErrorCode.NoAttackCharge, lineMode
                ? "Reveal an ATTACK tile on the line to arm an attack."
                : "TOPPLE a sequence with ATTACK stones to earn an attack.");
        }

        var now = input.Now;
        string sessionId = input.Ids.NewId("atk");
        int level = state.Progression.Level;
        int rating = battle.Rating;
        var cooldowns = battle.Cooldowns.Where(c => c.Until > now).ToList();
        bool OnCooldown(string targetId) => cooldowns.Any(c => c.TargetId == targetId);
        string day = BattleMath.DayOf(now);
        var rivals = DailyRivals(state, rules, day, input.Random);
        var log = battle.Log;

        AttackCandidate? chosen;
        if (revengeOf is not null)
        {
            var entry = battle.Log.FirstOrDefault(l => l.SessionId == revengeOf);
            if (entry is null || !BattleMath.CanRevenge(entry, rules, now))
            {
                return new GameError(GameErrorCode.NotReady, "Revenge on this attack is not available.");
            }

            // Revenge ignores the cooldown and the rating band: the attacker chose this player first.
            chosen = candidates.FirstOrDefault(c => c.Target.TargetId == entry.OpponentId);
            if (chosen is null)
            {
                return new GameError(GameErrorCode.NoRivals, "That player can no longer be attacked.");
            }

            log = log.Select(l => l.SessionId == revengeOf ? l with { RevengeTaken = true } : l).ToList();
        }
        else
        {
            var pool = candidates
                .Where(c => Math.Abs(c.Target.Level - level) <= rules.Targeting.LevelRange && !OnCooldown(c.Target.TargetId))
                .ToList();
            if (lineMode)
            {
                // A similar rating first, widened when the band is empty; solo play falls back to a practice rival.
                var band = pool.Where(c => Math.Abs(c.Rating - rating) <= 100).ToList();
                if (band.Count == 0)
                {
                    band = pool.Where(c => Math.Abs(c.Rating - rating) <= 400).ToList();
                }

                pool = band;
                if (pool.Count == 0)
                {
                    pool = PracticeCandidates(input.Active, rules, rivals, level, rating)
                        .Where(c => !OnCooldown(c.Target.TargetId))
                        .ToList();
                }
            }
            else if (pool.Count == 0)
            {
                // Practice rivals fill in when no real player is eligible (always in the single-player mode).
                pool = PracticeCandidates(input.Active, rules, rivals, level, rating)
                    .Where(c => !OnCooldown(c.Target.TargetId))
                    .ToList();
            }

            if (targetId is not null)
            {
                chosen = pool.FirstOrDefault(c => string.Equals(c.Target.TargetId, targetId, StringComparison.Ordinal));
                if (chosen is null)
                {
                    return new GameError(lineMode ? GameErrorCode.NotReady : GameErrorCode.NoEligibleTarget,
                        "That rival can no longer be attacked; pick another one.");
                }
            }
            else if (pool.Count == 0)
            {
                return new GameError(lineMode ? GameErrorCode.NoRivals : GameErrorCode.NoEligibleTarget,
                    "No rival is available right now; the attack stays armed.");
            }
            else
            {
                chosen = pool[(int)input.Random.Create(TargetPurpose, sessionId).NextInt64(pool.Count)];
            }
        }

        string? pickedZone = null;
        if (lineMode)
        {
            if (input.Active.Tower is not { } towerRules)
            {
                return new GameError(GameErrorCode.FeatureUnavailable, "The active configuration has no tower.");
            }

            var visible = towerRules.Zones.Where(z => z.AttackerVisible).ToList();
            var zone = zoneId is null ? visible[0] : visible.FirstOrDefault(z => string.Equals(z.Id, zoneId, StringComparison.Ordinal));
            if (zone is null || chosen.TowerZones is null || !chosen.TowerZones.Contains(zone.Id, StringComparer.Ordinal))
            {
                return GameErrors.Validation("That tower zone cannot be attacked.");
            }

            pickedZone = zone.Id;
        }

        long seed = input.Random.Create(BattleMath.SeedPurpose, sessionId).NextInt64(long.MaxValue);
        bool stokeTiming = lineMode && input.Active.Stoke is not null;
        int stokeSeed = 0;
        if (stokeTiming)
        {
            // Keep the target inside the middle of the bar so the golden ring is fully visible and every zone is reachable.
            var stokeRules = input.Active.Stoke!;
            int bar = Math.Max(1, stokeRules.BarMilliseconds);
            int goodHalf = bar * (stokeRules.PerfectPercent + stokeRules.GreatPercent + stokeRules.GoodPercent) / 200;
            int margin = Math.Clamp(goodHalf, 0, bar / 3);
            int low = Math.Max(margin, Math.Min(bar / 2, rules.Timing.MinReactionMs + bar * stokeRules.PerfectPercent / 200));
            int high = Math.Max(low, bar - margin);
            int span = Math.Max(1, high - low + 1);
            stokeSeed = low + (int)input.Random.Create("attack-stoke", sessionId).NextInt64(span);
        }
        int expiresMs = Math.Max(rules.Timing.DurationMs, stokeTiming ? input.Active.Stoke!.BarMilliseconds : 0) + rules.Timing.GraceMs;
        var charge = battle.Charges[0];
        var session = new AttackSession(
            sessionId,
            charge,
            chosen.Target,
            Math.Max(0, chosen.Shields),
            seed,
            BattleMath.PatternOf(seed, rules.Timing),
            now,
            now.AddMilliseconds(expiresMs),
            AttackSessionStatus.Open)
        {
            RevengeOf = revengeOf,
            BaseReward = BattleMath.BaseReward(level, rules.Attack),
            ZoneId = pickedZone,
            TargetRating = chosen.Rating,
            TimingMode = stokeTiming ? AttackTimingModes.Stoke : AttackTimingModes.Marker,
            StokeSeed = stokeTiming ? stokeSeed : null,
            ArmedBonusBasisPoints = state.Line is { ArmedBonus: true } && input.Active.Line is { } lineRules
                ? lineRules.Patterns.ArmedDamageBp
                : BattleMath.NoBonusBasisPoints,
        };

        var line = state.Line is not null && lineMode
            ? state.Line with { ArmedAttack = false, ArmedBonus = false }
            : state.Line;
        var next = state with
        {
            Line = line,
            Battle = battle with
            {
                Charges = battle.Charges.Skip(1).ToList(),
                ActiveSession = session,
                Serial = battle.Serial + 1,
                Cooldowns = cooldowns,
                Rivals = rivals,
                Log = log,
            },
        };
        var view = BattleViews.Build(next, input.Active, now)!.ActiveSession!;
        return GameResult<MetaChange<AttackStartResponse>>.Ok(new(next, new AttackStartResponse(input.NextRevision, view, next.Battle.Charges.Count)));
    }

    /// <summary>
    /// Resolves the session for the attacker: the reward judged from the tap, the defender's committed impact (or the
    /// practice rival's), the log, the cooldown and the timing statistics, in one commit.
    /// </summary>
    public static GameResult<MetaChange<AttackSubmitResponse>> Submit(MetaInput input, string sessionId, AttackJudgement judged, IncomingAttack? impact)
    {
        if (input.Active.Battle is not { } rules)
        {
            return FeatureOff();
        }

        var state = input.State;
        var battle = state.Battle;
        if (battle.ActiveSession is not { Status: AttackSessionStatus.Open } session || session.SessionId != sessionId)
        {
            return SessionClosed();
        }

        var now = input.Now;
        var target = session.Target;
        int consumed;
        long loss = 0;
        int practiceDamage = 0;
        long practiceLoot = 0;
        int practiceRatingDelta = 0;
        var rivals = battle.Rivals;
        if (target.Kind == AttackTargetKinds.Player)
        {
            if (impact is null)
            {
                return new GameError(GameErrorCode.NotReady, "The attack could not reach its target; try again.");
            }

            consumed = impact.ShieldsConsumed;
            loss = impact.Loss;
        }
        else
        {
            var rival = rivals.FirstOrDefault(r => r.RivalId == target.TargetId);
            consumed = rival is null ? 0 : Math.Min(rules.Shield.ConsumedPerAttack, rival.Shields);
            if (rival is not null && input.Active.Tower is { } practiceTower && session.ZoneId is not null)
            {
                var visible = practiceTower.Zones.Where(z => z.AttackerVisible).ToList();
                var zones = PracticeZones(practiceTower, visible, rival);
                var zone = zones.FirstOrDefault(z => string.Equals(z.Id, session.ZoneId, StringComparison.Ordinal)) ?? zones.FirstOrDefault();
                if (zone is not null)
                {
                    practiceDamage = AttackDamage(session, judged);
                    practiceLoot = Math.Min(Math.Min(zone.Tribute, practiceTower.DailyCap), zone.Tribute * practiceTower.LootShareBp / LineMath.BasisPoints);
                    practiceRatingDelta = RatingMath.Delta(battle.Rating, session.TargetRating, RatingMath.Score(practiceDamage, Math.Max(1, session.BaseReward * 4)), rules.Rating.K);
                }

                rivals = rivals.Select(r => r.RivalId == target.TargetId
                    ? r with { Shields = r.Shields - consumed, Coins = Math.Max(0, r.Coins - practiceLoot) }
                    : r).ToList();
            }
            else
            {
                loss = rival is null ? 0 : BattleMath.DefenderLoss(session.BaseReward, rival.Coins, 0, rules.Defender);
                rivals = rivals.Select(r => r.RivalId == target.TargetId ? r with { Shields = r.Shields - consumed, Coins = r.Coins - loss } : r).ToList();
            }
        }

        var result = new AttackResult(
            session.SessionId, judged.TimingZone, judged.TimingBonusBasisPoints, judged.TapMs, judged.MarkerBasisPoints,
            session.Charge.Multiplier, session.TargetShieldSnapshot, judged.ShieldFactorBasisPoints, judged.EffectiveMultiplierBasisPoints,
            session.BaseReward, judged.AttackerReward, loss, consumed, judged.TimedOut, now)
        {
            TowerDamage = impact?.TowerDamage ?? practiceDamage,
            TowerLoot = impact?.TowerLoot ?? practiceLoot,
            RatingDelta = impact is null ? practiceRatingDelta : -impact.RatingDelta,
        };
        if (result.TowerLoot > 0)
        {
            result = result with { AttackerReward = result.AttackerReward + result.TowerLoot };
        }

        var changes = new List<CurrencyChange> { new(Currencies.Coins, judged.AttackerReward, LedgerReasons.AttackReward, session.SessionId) };
        if (result.TowerLoot > 0)
        {
            changes.Add(new CurrencyChange(Currencies.Coins, result.TowerLoot, LedgerReasons.Tower, session.SessionId));
        }

        var paid = Economy.Apply(
            state,
            changes,
            input.IdempotencyKey, now, input.Active.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
        if (!paid.IsSuccess)
        {
            return paid.Error;
        }

        int attempts = battle.TimingAttempts + (judged.TapMs is null ? 0 : 1);
        int perfects = battle.TimingPerfects + (judged.TimingZone == TimingZones.Perfect ? 1 : 0);
        bool flagged = battle.TimingFlagged
            || (attempts >= rules.Timing.SuspiciousMinAttempts && (long)perfects * BattleMath.OneX > (long)attempts * rules.Timing.SuspiciousPerfectRateBasisPoints);
        var entry = new AttackLogEntry(session.SessionId, AttackRoles.Attacker, target.Kind, target.TargetId, target.DisplayName, now, result.TimingZone, result.AttackerReward, consumed);
        var next = paid.Value with
        {
            Battle = battle with
            {
                ActiveSession = null,
                LastResult = result,
                Log = Trim([.. battle.Log, entry], rules.LogSize),
                Cooldowns = [.. battle.Cooldowns.Where(c => c.Until > now && c.TargetId != target.TargetId), new TargetCooldown(target.TargetId, now.AddSeconds(rules.Targeting.CooldownSeconds))],
                Rivals = rivals,
                AttacksMade = battle.AttacksMade + 1,
                Rating = Math.Max(0, battle.Rating + result.RatingDelta),
                TimingAttempts = attempts,
                TimingPerfects = perfects,
                TimingFlagged = flagged,
            },
        };
        next = MetaEvents.AfterAttack(next, result, AttackRoles.Attacker, input.Active, input.Season, now);
        var response = new AttackSubmitResponse(input.NextRevision, result, target, next.Wallet, next.Battle.Charges.Count);
        return GameResult<MetaChange<AttackSubmitResponse>>.Ok(new(next, response));
    }

    /// <summary>
    /// The defender's side, under the defender's lock alone: shields consumed (at most those left) and the capped loss,
    /// once per session. Applying it again returns the stored impact and changes nothing.
    /// </summary>
    private async Task<GameResult<IncomingAttack>> DefendAsync(string attackerId, AttackSession session, AttackJudgement judged, int attackerRating, CancellationToken cancellationToken)
    {
        string defenderId = session.Target.TargetId;
        await using var defenderLock = await context.Repository.LockPlayerAsync(defenderId, cancellationToken);
        var document = await context.Repository.LoadAsync(defenderId, cancellationToken);
        var now = context.Clock.UtcNow;
        if (document is null)
        {
            // A player that no longer exists loses nothing; the attacker still resolves the session.
            return GameResult<IncomingAttack>.Ok(new IncomingAttack(session.SessionId, attackerId, 0, 0, now));
        }

        if (document.State.Battle.Incoming.FirstOrDefault(i => i.SessionId == session.SessionId) is { } applied)
        {
            return GameResult<IncomingAttack>.Ok(applied);
        }

        var active = context.Configs.Active;
        var rules = active.Battle!;
        var state = MetaMutation.Ticked(context, document.State, now);
        var battle = state.Battle;
        int consumed = Math.Min(rules.Shield.ConsumedPerAttack, battle.Shields);
        string day = BattleMath.DayOf(now);
        long lossToday = battle.LossDay == day ? battle.LossToday : 0;
        long loss = 0;
        long loot = 0;
        int towerDamage = 0;
        int ratingDelta = 0;
        TowerState? nextTower = state.Tower;

        // Domino Rush 2.0: an attack with a picked zone loots tribute, never the defender's main wallet.
        if (session.ZoneId is not null && active.Tower is { } towerRules && state.Tower is { } tower && tower.AttackableZone(session.ZoneId, towerRules) is { } zone)
        {
            towerDamage = AttackDamage(session, judged);
            loot = Math.Min(Math.Min(zone.Tribute, towerRules.DailyCap), zone.Tribute * towerRules.LootShareBp / LineMath.BasisPoints);
            ratingDelta = RatingMath.Delta(attackerRating, battle.Rating, RatingMath.Score(towerDamage, Math.Max(1, session.BaseReward * 4)), rules.Rating.K);
            nextTower = tower.WithZone(zone with { Tribute = Math.Max(0, zone.Tribute - loot) }) with { UpdatedAt = now };
        }
        else
        {
            loss = BattleMath.DefenderLoss(session.BaseReward, state.Balance(Currencies.Coins), lossToday, rules.Defender);
        }

        string key = "defend_" + session.SessionId;
        IReadOnlyList<CurrencyChange> changes = loss > 0 ? [new CurrencyChange(Currencies.Coins, -loss, LedgerReasons.AttackLoss, session.SessionId)] : [];
        var charged = Economy.Apply(state, changes, key, now, active.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
        if (!charged.IsSuccess)
        {
            return charged.Error;
        }

        var impact = new IncomingAttack(session.SessionId, attackerId, consumed, loss, now)
        {
            TowerLoot = loot,
            TowerDamage = towerDamage,
            RatingDelta = -ratingDelta,
        };
        string attackerName = BattleMath.PlayerName(attackerId);
        var entry = new AttackLogEntry(session.SessionId, AttackRoles.Defender, AttackTargetKinds.Player, attackerId, attackerName, now, judged.TimingZone, loss, consumed);
        var next = charged.Value with
        {
            Revision = document.State.Revision + 1,
            Tower = nextTower,
            Battle = battle with
            {
                Shields = battle.Shields - consumed,
                Incoming = Trim([.. battle.Incoming, impact], IncomingKept),
                Log = Trim([.. battle.Log, entry], rules.LogSize),
                LossDay = day,
                LossToday = lossToday + loss,
                AttacksReceived = battle.AttacksReceived + 1,
                Rating = Math.Max(0, battle.Rating - ratingDelta),
            },
        };
        string body = loot > 0
            ? $"{attackerName} looted {loot} tribute from your tower."
            : loss > 0
                ? $"{attackerName} took {loss} Coins."
                : $"{attackerName} attacked, but your Coins were protected.";
        next = NotificationQueue.Push(next, active, NotificationTypes.Attacked, "You were attacked!", body, now);
        if (consumed > 0)
        {
            next = NotificationQueue.Push(next, active, NotificationTypes.ShieldConsumed, "A shield absorbed an attack", $"{next.Battle.Shields} shields left.", now);
        }

        var record = new IdempotencyRecord(key, DefendOperation, MetaFingerprint.Of(DefendOperation, document.State.Revision, session.SessionId), next.Revision, now, null, null)
        {
            ResponseJson = JsonSerializer.Serialize(impact, MetaMutation.StoredJson),
        };
        InvariantGuard.Ensure(next);
        await context.Repository.SaveAsync(
            document with { State = next, Idempotency = IdempotencyLog.Append(document.Idempotency, record, context.Options.IdempotencyRetention) },
            document.State.Revision,
            cancellationToken);
        return GameResult<IncomingAttack>.Ok(impact);
    }

    /// <summary>Damage = base reward x effective multiplier x timing zone x armed bonus, in whole points.</summary>
    private static IReadOnlyList<RivalState> DailyRivals(PlayerState state, BattleRules rules, string day, IRandomStreamFactory random) =>
        state.Battle.Rivals.Count == rules.Rivals.Names.Count && state.Battle.Rivals.All(r => r.Day == day)
            ? state.Battle.Rivals
            : BattleMath.RivalsFor(state.PlayerId, day, rules.Rivals, random);

    private static IReadOnlyList<AttackCandidate> PracticeCandidates(GameConfig active, BattleRules rules, IReadOnlyList<RivalState> rivals, int level, int rating)
    {
        var tower = active.Tower;
        var visible = tower?.Zones.Where(z => z.AttackerVisible).ToList() ?? [];
        var candidates = new List<AttackCandidate>(rivals.Count);
        for (int i = 0; i < rivals.Count; i++)
        {
            var rival = rivals[i];
            var candidate = new AttackCandidate(new AttackTarget(AttackTargetKinds.Rival, rival.RivalId, rules.Rivals.Names[i], level), rival.Shields)
            {
                Rating = rating,
            };
            if (tower is not null && visible.Count > 0)
            {
                candidate = candidate with
                {
                    TowerZones = visible.Select(z => z.Id).ToList(),
                    TowerZoneDetails = PracticeZones(tower, visible, rival),
                };
            }

            candidates.Add(candidate);
        }

        return candidates;
    }

    private static IReadOnlyList<AttackRivalZoneView> PracticeZones(TowerRules tower, IReadOnlyList<TowerZoneDefinition> visible, RivalState rival)
    {
        int weights = visible.Count * (visible.Count + 1) / 2;
        long assigned = 0;
        var zones = new List<AttackRivalZoneView>(visible.Count);
        for (int i = 0; i < visible.Count; i++)
        {
            long share = i == visible.Count - 1
                ? Math.Max(0, rival.Coins - assigned)
                : rival.Coins * (i + 1) / Math.Max(1, weights);
            assigned += share;
            int zoneLevel = Math.Clamp(1 + (i * 2), 1, Math.Max(1, tower.Levels));
            long cap = tower.TributeCapAt(zoneLevel);
            zones.Add(new AttackRivalZoneView(visible[i].Id, visible[i].DisplayName, Math.Min(Math.Max(0, share), cap), cap, zoneLevel));
        }

        return zones;
    }

    private static int AttackDamage(AttackSession session, AttackJudgement judged)
    {
        long value = session.BaseReward;
        value = value * judged.EffectiveMultiplierBasisPoints / BattleMath.OneX;
        value = value * judged.TimingBonusBasisPoints / BattleMath.OneX;
        value = value * session.ArmedBonusBasisPoints / BattleMath.OneX;
        return (int)Math.Clamp(value, 0, int.MaxValue);
    }

    /// <summary>Other players as targets: read without locks (each file is replaced atomically), self excluded.</summary>
    private async Task<IReadOnlyList<AttackCandidate>> CandidatesAsync(string playerId, CancellationToken cancellationToken)
    {
        var candidates = new List<AttackCandidate>();
        var active = context.Configs.Active;
        bool lineMode = active.Core is { IsLine: true };
        var visibleZones = active.Tower?.Zones.Where(z => z.AttackerVisible).Select(z => z.Id).ToList();
        foreach (string id in (await context.Repository.ListPlayerIdsAsync(cancellationToken)).Where(id => id != playerId).Take(MaxPlayersScanned))
        {
            PlayerDocument? document;
            try
            {
                document = await context.Repository.LoadAsync(id, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
            {
                continue;
            }

            if (document is not null)
            {
                var s = document.State;
                if (lineMode && s.Tower is null)
                {
                    continue;
                }

                candidates.Add(new AttackCandidate(new AttackTarget(AttackTargetKinds.Player, id, BattleMath.PlayerName(id), s.Progression.Level), s.Battle.Shields)
                {
                    Rating = s.Battle.Rating,
                    TowerZones = s.Tower is null ? null : visibleZones,
                    TowerZoneDetails = s.Tower is null || active.Tower is null
                        ? null
                        : (visibleZones ?? [])
                            .Select(zoneId => s.Tower.Zone(zoneId))
                            .Where(zone => zone is not null)
                            .Select(zone => new AttackRivalZoneView(
                                zone!.ZoneId,
                                active.Tower.Zones.FirstOrDefault(d => string.Equals(d.Id, zone.ZoneId, StringComparison.Ordinal))?.DisplayName ?? zone.ZoneId,
                                Math.Max(0, zone.Tribute),
                                active.Tower.TributeCapAt(zone.Level),
                                zone.Level))
                            .ToList(),
                });
            }
        }

        return candidates;
    }

    private static IReadOnlyList<T> Trim<T>(IReadOnlyList<T> items, int keep) =>
        items.Count <= keep ? items : items.Skip(items.Count - keep).ToList();

    private static GameError FeatureOff() => new(GameErrorCode.FeatureUnavailable, "Attacks are not part of the active configuration.");

    private static GameError SessionClosed() => new(GameErrorCode.SessionClosed, "This attack is already resolved or does not exist.");
}
