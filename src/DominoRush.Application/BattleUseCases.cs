using System.Globalization;
using System.Text.Json;
using DominoRush.Domain;

namespace DominoRush.Application;

public sealed record AttackStartResponse(long Revision, AttackSessionView Session, int ChargesLeft);

public sealed record AttackSubmitResponse(long Revision, AttackResult Result, AttackTarget Target, IReadOnlyList<RewardAmount> Wallet, int ChargesLeft);

public sealed record AttackLogResponse(IReadOnlyList<AttackLogView> Log, int Shields, int MaxShields, long AttacksMade, long AttacksReceived);

/// <summary>A possible target and the shields it held when it was read (the snapshot of a session against it).</summary>
public sealed record AttackCandidate(AttackTarget Target, int Shields);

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

    public async Task<GameResult<AttackStartResponse>> StartAsync(string playerId, string idempotencyKey, long expectedRevision, string? revengeOf, CancellationToken cancellationToken)
    {
        if (revengeOf is not null && !RequestValidation.IsValidEntityId(revengeOf))
        {
            return GameErrors.Validation("revengeOf has an invalid format.");
        }

        var candidates = context.Configs.Active.Battle is null ? [] : await CandidatesAsync(playerId, cancellationToken);
        return await MetaMutation.ExecuteAsync(
            context, playerId, idempotencyKey, expectedRevision, StartOperation,
            MetaFingerprint.Of(StartOperation, expectedRevision, revengeOf ?? string.Empty),
            input => Start(input, candidates, revengeOf),
            cancellationToken);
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
        var judged = BattleMath.Judge(session, tapMs, context.Clock.UtcNow, rules);
        if (!judged.IsSuccess)
        {
            return judged.Error;
        }

        IncomingAttack? impact = null;
        if (session.Target.Kind == AttackTargetKinds.Player)
        {
            var defended = await CommitRetry.RunAsync(() => DefendAsync(playerId, session, judged.Value, cancellationToken));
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
    public static GameResult<MetaChange<AttackStartResponse>> Start(MetaInput input, IReadOnlyList<AttackCandidate> candidates, string? revengeOf)
    {
        if (input.Active.Battle is not { } rules)
        {
            return FeatureOff();
        }

        var state = input.State;
        var battle = state.Battle;
        if (battle.ActiveSession is { Status: AttackSessionStatus.Open } open)
        {
            return new GameError(GameErrorCode.NotReady, "Finish the attack in progress first.", new Dictionary<string, object?> { ["sessionId"] = open.SessionId });
        }

        if (battle.Charges.Count == 0)
        {
            return new GameError(GameErrorCode.NoAttackCharge, "TOPPLE a sequence with ATTACK stones to earn an attack.");
        }

        var now = input.Now;
        string sessionId = input.Ids.NewId("atk");
        int level = state.Progression.Level;
        var cooldowns = battle.Cooldowns.Where(c => c.Until > now).ToList();
        bool OnCooldown(string targetId) => cooldowns.Any(c => c.TargetId == targetId);
        string day = BattleMath.DayOf(now);
        var rivals = battle.Rivals.Count == rules.Rivals.Names.Count && battle.Rivals.All(r => r.Day == day)
            ? battle.Rivals
            : BattleMath.RivalsFor(state.PlayerId, day, rules.Rivals, input.Random);
        var log = battle.Log;

        AttackCandidate? chosen;
        if (revengeOf is not null)
        {
            var entry = battle.Log.FirstOrDefault(l => l.SessionId == revengeOf);
            if (entry is null || !BattleMath.CanRevenge(entry, rules, now))
            {
                return new GameError(GameErrorCode.NotReady, "Revenge on this attack is not available.");
            }

            // Revenge ignores the cooldown and the level range: the attacker chose this player first.
            chosen = candidates.FirstOrDefault(c => c.Target.Kind == entry.OpponentKind && c.Target.TargetId == entry.OpponentId);
            if (chosen is null)
            {
                return new GameError(GameErrorCode.NoEligibleTarget, "That player can no longer be attacked.");
            }

            log = log.Select(l => l.SessionId == revengeOf ? l with { RevengeTaken = true } : l).ToList();
        }
        else
        {
            var pool = candidates
                .Where(c => Math.Abs(c.Target.Level - level) <= rules.Targeting.LevelRange && !OnCooldown(c.Target.TargetId))
                .ToList();
            if (pool.Count == 0)
            {
                // Practice rivals fill in when no real player is eligible (always in the single-player mode).
                pool = rivals
                    .Select((r, i) => new AttackCandidate(new AttackTarget(AttackTargetKinds.Rival, r.RivalId, rules.Rivals.Names[i], level), r.Shields))
                    .Where(c => !OnCooldown(c.Target.TargetId))
                    .ToList();
            }

            if (pool.Count == 0)
            {
                return new GameError(GameErrorCode.NoEligibleTarget, "No target is available right now; try again later.");
            }

            chosen = pool[(int)input.Random.Create(TargetPurpose, sessionId).NextInt64(pool.Count)];
        }

        long seed = input.Random.Create(BattleMath.SeedPurpose, sessionId).NextInt64(long.MaxValue);
        var charge = battle.Charges[0];
        var session = new AttackSession(
            sessionId,
            charge,
            chosen.Target,
            Math.Max(0, chosen.Shields),
            seed,
            BattleMath.PatternOf(seed, rules.Timing),
            now,
            now.AddMilliseconds(rules.Timing.DurationMs + rules.Timing.GraceMs),
            AttackSessionStatus.Open)
        {
            RevengeOf = revengeOf,
            BaseReward = BattleMath.BaseReward(level, rules.Attack),
        };

        var next = state with
        {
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
        long loss;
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
            loss = rival is null ? 0 : BattleMath.DefenderLoss(session.BaseReward, rival.Coins, 0, rules.Defender);
            rivals = rivals.Select(r => r.RivalId == target.TargetId ? r with { Shields = r.Shields - consumed, Coins = r.Coins - loss } : r).ToList();
        }

        var result = new AttackResult(
            session.SessionId, judged.TimingZone, judged.TimingBonusBasisPoints, judged.TapMs, judged.MarkerBasisPoints,
            session.Charge.Multiplier, session.TargetShieldSnapshot, judged.ShieldFactorBasisPoints, judged.EffectiveMultiplierBasisPoints,
            session.BaseReward, judged.AttackerReward, loss, consumed, judged.TimedOut, now);

        var paid = Economy.Apply(
            state,
            [new CurrencyChange(Currencies.Coins, result.AttackerReward, LedgerReasons.AttackReward, session.SessionId)],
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
    private async Task<GameResult<IncomingAttack>> DefendAsync(string attackerId, AttackSession session, AttackJudgement judged, CancellationToken cancellationToken)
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
        long loss = BattleMath.DefenderLoss(session.BaseReward, state.Balance(Currencies.Coins), lossToday, rules.Defender);
        string key = "defend_" + session.SessionId;
        IReadOnlyList<CurrencyChange> changes = loss > 0 ? [new CurrencyChange(Currencies.Coins, -loss, LedgerReasons.AttackLoss, session.SessionId)] : [];
        var charged = Economy.Apply(state, changes, key, now, active.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
        if (!charged.IsSuccess)
        {
            return charged.Error;
        }

        var impact = new IncomingAttack(session.SessionId, attackerId, consumed, loss, now);
        string attackerName = BattleMath.PlayerName(attackerId);
        var entry = new AttackLogEntry(session.SessionId, AttackRoles.Defender, AttackTargetKinds.Player, attackerId, attackerName, now, judged.TimingZone, loss, consumed);
        var next = charged.Value with
        {
            Revision = document.State.Revision + 1,
            Battle = battle with
            {
                Shields = battle.Shields - consumed,
                Incoming = Trim([.. battle.Incoming, impact], IncomingKept),
                Log = Trim([.. battle.Log, entry], rules.LogSize),
                LossDay = day,
                LossToday = lossToday + loss,
                AttacksReceived = battle.AttacksReceived + 1,
            },
        };
        string body = loss > 0 ? $"{attackerName} took {loss} Coins." : $"{attackerName} attacked, but your Coins were protected.";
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

    /// <summary>Other players as targets: read without locks (each file is replaced atomically), self excluded.</summary>
    private async Task<IReadOnlyList<AttackCandidate>> CandidatesAsync(string playerId, CancellationToken cancellationToken)
    {
        var candidates = new List<AttackCandidate>();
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
                candidates.Add(new AttackCandidate(new AttackTarget(AttackTargetKinds.Player, id, BattleMath.PlayerName(id), s.Progression.Level), s.Battle.Shields));
            }
        }

        return candidates;
    }

    private static IReadOnlyList<T> Trim<T>(IReadOnlyList<T> items, int keep) =>
        items.Count <= keep ? items : items.Skip(items.Count - keep).ToList();

    private static GameError FeatureOff() => new(GameErrorCode.FeatureUnavailable, "Attacks are not part of the active configuration.");

    private static GameError SessionClosed() => new(GameErrorCode.SessionClosed, "This attack is already resolved or does not exist.");
}
