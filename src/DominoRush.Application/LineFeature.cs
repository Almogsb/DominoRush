using System.Text.Json.Serialization;
using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>The one STRIKE intent: a revision, a bet level and an idempotency key; the server draws and reveals.</summary>
public sealed record LineKnockCommand(string IdempotencyKey, long ExpectedRevision, int Bet = 1);

/// <summary>What a knock told the client: the committed knock, the line after it and the wallet.</summary>
public sealed record LineKnockResponse(
    long Revision,
    TurnWalletView TurnWallet,
    IReadOnlyList<LineKnockView> Knocks,
    LineView Line,
    IReadOnlyList<RewardAmount> Wallet,
    bool AttackPending)
{
    /// <summary>The committed knock, for callers that only need its single answer.</summary>
    [JsonIgnore]
    public LineKnockView Knock => Knocks[^1];
}

/// <summary>The line's authoritative state as the client may see it. Never the stream seed or a future tile.</summary>
public sealed record LineView(
    long Position,
    int? OpenPip,
    int Streak,
    int MultiplierBp,
    bool KeyArmed,
    bool ArmedAttack,
    bool ArmedBonus,
    int Tokens,
    int Shields,
    int MaxShields,
    int RevealsThisKnock,
    int StrikeCost,
    int AutoKnockMs,
    bool AttackPending,
    IReadOnlyList<int> Bets,
    bool SkipArmed);

public sealed record LineRevealView(
    string TypeId,
    int LeftPip,
    int RightPip,
    bool Matched,
    bool IsReplay,
    bool Wild,
    string? AbilityId,
    IReadOnlyList<RewardAmount> Rewards,
    int MultiplierBp);

public sealed record LineKnockView(
    string KnockId,
    long FirstPosition,
    IReadOnlyList<LineRevealView> Reveals,
    IReadOnlyList<RewardAmount> Totals,
    IReadOnlyList<string> Patterns,
    bool Broke,
    int StreakAfter,
    int MultiplierBpAfter,
    bool SafetyLimitReached,
    string? TokenChargeId,
    int ShieldsGranted,
    bool AttackPending,
    string OutcomeHash,
    LineTimelineView Timeline);

/// <summary>The presentation beats (ms) of a knock; the client animates them without changing the outcome.</summary>
public sealed record LineTimelineView(int ShockwaveMs, int HitMs, int TipMs, int RevealMs, int LandMs, int ClaspMs, int NextTileMs)
{
    public static readonly LineTimelineView Default = new(60, 200, 320, 480, 600, 660, 900);
}

public static class LineViews
{
    public const int HistoryLimit = 50;

    public static LineView Build(PlayerState state, GameConfig active)
    {
        var line = state.Line;
        var rules = active.Line;
        int baseBp = rules?.Multiplier.BaseBp ?? LineMath.BasisPoints;
        int streak = line?.Streak ?? 0;
        IReadOnlyList<int> configuredBets = LineBets.Configured(rules?.Bets);
        int strikeCost = Math.Max(1, active.Core?.KnockCostTurns ?? 1);
        long affordableTurns = Math.Max(1L, state.TurnWallet.Current);
        IReadOnlyList<int> bets = LineBets.Ladder(configuredBets, strikeCost, affordableTurns, rules?.BetGrowth ?? false);
        return new LineView(
            line?.Position ?? 0,
            line?.OpenPip,
            streak,
            line?.MultiplierBp ?? LineMath.MultiplierBp(streak, rules?.Multiplier ?? new LineMultiplierRules(baseBp, 0, baseBp)),
            line?.KeyArmed ?? false,
            line?.ArmedAttack ?? false,
            line?.ArmedBonus ?? false,
            state.Battle.Charges.Count,
            state.Battle.Shields,
            ShieldCapacity(state, active),
            line?.RevealsThisKnock ?? 0,
            strikeCost,
            active.Core?.AutoKnockMs ?? 900,
            line is { ArmedAttack: true, Streak: 0, OpenPip: null, TotalKnocks: > 0 },
            bets,
            line?.SkipArmed ?? false);
    }

    public static int ShieldCapacity(PlayerState state, GameConfig active) =>
        state.Tower is { } tower && active.Tower is not null ? Math.Max(0, tower.MaxShields) : active.Battle?.Shield.Cap ?? 6;

    public static LineKnockView Build(LineKnock knock) =>
        new(
            knock.KnockId,
            knock.FirstPosition,
            knock.Reveals
                .Select(r => new LineRevealView(r.TypeId, r.LeftPip, r.RightPip, r.Matched, r.IsReplay, r.IsWild, r.AbilityId, r.Rewards, r.MultiplierBp))
                .ToList(),
            knock.Totals,
            knock.Patterns,
            knock.Broke,
            knock.StreakAfter,
            knock.MultiplierBpAfter,
            knock.SafetyLimitReached,
            knock.TokenChargeId,
            knock.ShieldsGranted,
            knock.AttackPending,
            knock.OutcomeHash,
            LineTimelineView.Default);

    public static IReadOnlyList<LineKnock> AppendHistory(IReadOnlyList<LineKnock> history, LineKnock knock)
    {
        var list = new List<LineKnock>(history) { knock };
        return list.Count <= HistoryLimit ? list : list.Skip(list.Count - HistoryLimit).ToList();
    }
}

/// <summary>
/// The line core's use cases (Domino Rush 2.0): one STRIKE per turn, idempotent and revision checked, with lazy line and
/// tower initialization for a player who has never played the new core.
/// </summary>
public sealed class LineFeature(GameContext context)
{
    public const string KnockOperation = "line-knock";

    /// <summary>Stream purpose of the line's server seed; the context is the new line id.</summary>
    public const string SeedPurpose = "line-seed";

    public async Task<GameResult<LineKnockResponse>> KnockAsync(string playerId, LineKnockCommand command, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(command.IdempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        if (command.ExpectedRevision < PlayerFactory.InitialRevision)
        {
            return GameErrors.Validation("expectedRevision must be at least 1.");
        }

        string fingerprint = MetaFingerprint.Of(KnockOperation, command.ExpectedRevision, command.Bet.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return await MetaMutation.ExecuteAsync(
            context,
            playerId,
            command.IdempotencyKey,
            command.ExpectedRevision,
            KnockOperation,
            fingerprint,
            input => Knock(input, command.Bet),
            cancellationToken);
    }

    /// <summary>
    /// The pure knock: the meta tick already ran and the revision is about to become <see cref="MetaInput.NextRevision"/>.
    /// One stone is always revealed per STRIKE (before stone reactions). A bet of N costs N turns and multiplies
    /// that stone's rewards by N; tokens, shields and line state are not multiplied.
    /// </summary>
    public static GameResult<MetaChange<LineKnockResponse>> Knock(MetaInput input, int bet = 1)
    {
        var active = input.Active;
        var state = input.State;
        if (!CoreModeResolver.IsLine(state, active))
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "This player is on the sequence core.");
        }

        if (active.Line is not { } rules || active.Tower is not { } towerRules)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "The active configuration has no line rules.");
        }

        IReadOnlyList<int> bets = LineBets.Configured(rules.Bets);
        if (bet < 1 || !LineBets.IsLevel(bet, bets, rules.BetGrowth))
        {
            string shape = rules.BetGrowth ? " times a power of ten" : string.Empty;
            return GameErrors.Validation($"bet must be one of: {string.Join(", ", bets)}{shape}.");
        }

        var wallet = TurnMath.Regenerate(state.TurnWallet, input.Now);
        int cost = active.Core?.KnockCostTurns ?? 1;
        int required = cost * bet;
        if (wallet.Current < required)
        {
            return new GameError(GameErrorCode.NoTurnsAvailable, $"x{bet} needs {required} turns for this STRIKE.");
        }

        var line = state.Line ?? LineState.Initial(input.Ids.NewId("line"), NewSeed(input), input.Now);
        var tower = state.Tower ?? TowerState.Initial(towerRules, input.Now);
        var working = state with
        {
            TurnWallet = wallet,
            Line = line,
            Tower = tower,
        };

        var currentLine = working.Line!;
        string positionText = currentLine.Position.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string knockId = $"knock_{currentLine.LineId}_{positionText}";
        string chargeId = $"charge_{currentLine.LineId}_{positionText}";
        LineKnockOutcome outcome;
        try
        {
            outcome = LineResolver.Resolve(working, active, knockId, chargeId, input.IdempotencyKey, input.Now, bet);
        }
        catch (InvalidOperationException ex)
        {
            return GameErrors.Validation(ex.Message);
        }

        var knock = outcome.Knock;
        working = outcome.State;
        IReadOnlyList<LineKnock> history = LineViews.AppendHistory(state.LineHistory ?? [], knock);

        var claimed = working with
        {
            Revision = input.NextRevision,
            TurnWallet = wallet with { Current = wallet.Current - required },
            Line = working.Line! with { StreamSeed = line.StreamSeed },
            LineHistory = history,
        };
        var response = new LineKnockResponse(
            input.NextRevision,
            ViewMapper.ToView(claimed.TurnWallet),
            [LineViews.Build(knock)],
            LineViews.Build(claimed, active),
            claimed.Wallet,
            knock.AttackPending);
        return GameResult<MetaChange<LineKnockResponse>>.Ok(new MetaChange<LineKnockResponse>(claimed, response));
    }

    /// <summary>Read-only line state; it never creates or persists a line.</summary>
    public Task<GameResult<LineView>> StateAsync(string playerId, CancellationToken cancellationToken) =>
        MetaRead.ExecuteAsync(context, playerId, input =>
        {
            var mode = CoreModeResolver.Resolve(input.State, input.Active);
            return string.Equals(mode, CoreRules.Line, StringComparison.Ordinal)
                ? LineViews.Build(input.State, input.Active)
                : new LineView(0, null, 0, LineMath.BaseMultiplierBp, false, false, false, input.State.Battle.Charges.Count, input.State.Battle.Shields, input.State.Battle.Shields, 0, 0, 0, false, [1], false);
        }, cancellationToken);

    /// <summary>Serves a committed knock from the player's own history; an unknown knock is 404.</summary>
    public async Task<GameResult<LineKnockView>> ReplayAsync(string playerId, string knockId, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidEntityId(knockId))
        {
            return GameErrors.Validation("knockId has an invalid format.");
        }

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        var knock = (document.State.LineHistory ?? []).FirstOrDefault(k => string.Equals(k.KnockId, knockId, StringComparison.Ordinal));
        if (knock is null)
        {
            return GameErrors.RunNotFound();
        }

        if (!string.Equals(LineOutcomeHasher.Compute(knock), knock.OutcomeHash, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Line knock {knockId} failed its integrity check.");
        }

        return GameResult<LineKnockView>.Ok(LineViews.Build(knock));
    }

    private static string NewSeed(MetaInput input) =>
        input.Random.Create(SeedPurpose, input.Ids.NewId("seed")).NextUInt64().ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
}
