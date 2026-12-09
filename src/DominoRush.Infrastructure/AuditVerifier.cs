using System.Text;
using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

public static class AuditSeverity
{
    /// <summary>Integrity or economy violation: the audit can no longer be trusted as written.</summary>
    public const string Error = "Error";

    /// <summary>An explained irregularity such as an interrupted append or a restored backup.</summary>
    public const string Warning = "Warning";
}

public sealed record AuditIssue(string Severity, string Code, int? Line, long? Seq, string Message);

/// <param name="FromRevision">Last revision the audit covers on this side; 0 means before the player existed.</param>
/// <param name="ToRevision">Next revision the audit knows about.</param>
/// <param name="Where">NoRecords, BeforeFirstRecord, BetweenRecords or AfterLastRecord.</param>
public sealed record AuditGap(long FromRevision, long ToRevision, string Where);

/// <param name="IsIntact">No error: every record is unchanged, chained and consistent with its runs and the state.</param>
/// <param name="IsComplete">Intact, without gaps or warnings: every committed revision has its record.</param>
/// <param name="HeadHash">Hash of the newest complete record; noting it elsewhere anchors the chain.</param>
public sealed record AuditReport(
    string PlayerId,
    string File,
    int Lines,
    int Records,
    bool IsIntact,
    bool IsComplete,
    long? StateRevision,
    long? LastAuditedRevision,
    string HeadHash,
    IReadOnlyList<AuditIssue> Issues,
    IReadOnlyList<AuditGap> Gaps);

/// <summary>
/// Checks a player's audit ledger: hash of every record, chain and sequence continuity, revision continuity
/// (gaps are reported, not hidden), the economy rules of each kind (PLACE never changes the wallet or progression;
/// TOPPLE changes the wallet by exactly the ledger of its run, read through the repository, Charge by exactly its
/// award and progression as its progress record says, and spends no turns; an Upgrade converts exactly its price in
/// Charge into capacity; a Loadout change moves no balance) and that the newest record describes the committed
/// state. Torn or unreadable lines never stop the check.
/// </summary>
public sealed class AuditVerifier(FileGameRepository repository, AuditLog audit)
{
    public async Task<AuditReport> VerifyAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var playerLock = await repository.LockPlayerAsync(playerId, cancellationToken);
        var issues = new List<AuditIssue>();
        var gaps = new List<AuditGap>();
        PlayerState? state = null;
        try
        {
            state = (await repository.LoadAsync(playerId, cancellationToken))?.State;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            issues.Add(new AuditIssue(AuditSeverity.Error, "StateUnreadable", null, null, $"The player state could not be read ({ex.GetType().Name})."));
        }

        string path = audit.PathFor(playerId);
        bool endsWithNewline = true;
        List<string> lines = [];
        try
        {
            if (File.Exists(path))
            {
                lines = ReadLines(await File.ReadAllBytesAsync(path, cancellationToken), out endsWithNewline);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            issues.Add(new AuditIssue(AuditSeverity.Error, "AuditUnreadable", null, null, $"The audit file could not be read ({ex.GetType().Name})."));
        }

        AuditRecord? previous = null;
        string previousHash = AuditLog.GenesisHash;
        long previousSeq = 0;
        int previousLine = 0;
        int records = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            int line = i + 1;
            if (!AuditLog.TryReadSeal(lines[i], out string stated, out string computed, out string body) || AuditLog.Parse(body) is not { } record)
            {
                issues.Add(new AuditIssue(
                    AuditSeverity.Warning,
                    "IncompleteRecord",
                    line,
                    null,
                    i == lines.Count - 1 && !endsWithNewline
                        ? "The last line is incomplete: an append was interrupted. It is ignored."
                        : "The line is not a complete record (an interrupted append or damage) and is ignored; the chain shows whether a record is missing."));
                continue;
            }

            records++;
            if (!string.Equals(stated, computed, StringComparison.Ordinal))
            {
                issues.Add(Error("HashMismatch", line, record.Seq, "The record does not match its hash: it was changed after it was written."));
            }

            if (!string.Equals(record.PrevHash, previousHash, StringComparison.Ordinal))
            {
                issues.Add(Error("ChainBroken", line, record.Seq, "The record does not chain to the previous complete record: records were removed, reordered or rewritten."));
            }

            if (record.Seq != previousSeq + 1)
            {
                issues.Add(Error("SequenceBroken", line, record.Seq, $"Expected sequence number {previousSeq + 1}."));
            }

            if (!string.Equals(record.PlayerId, playerId, StringComparison.Ordinal))
            {
                issues.Add(Error("WrongPlayer", line, record.Seq, "The record belongs to another player."));
            }

            if (record.Format > AuditLog.CurrentFormat)
            {
                issues.Add(new AuditIssue(AuditSeverity.Warning, "UnsupportedFormat", line, record.Seq, $"Format {record.Format} was written by a newer build; only its seal and chain were checked."));
            }
            else if (!IsWellFormed(record))
            {
                issues.Add(Error("MalformedRecord", line, record.Seq, "The record lacks its snapshots."));
            }
            else
            {
                CheckRevisions(record, previous, line, issues, gaps);
                await CheckKindAsync(record, line, issues, cancellationToken);
                previous = record;
            }

            previousHash = stated;
            previousSeq = record.Seq;
            previousLine = line;
        }

        CheckAgainstState(state, previous, previousLine, issues, gaps);
        bool intact = issues.All(i => i.Severity != AuditSeverity.Error);
        return new AuditReport(
            playerId,
            $"players/{playerId}/{AuditLog.FileName}",
            lines.Count,
            records,
            intact,
            intact && gaps.Count == 0 && issues.Count == 0,
            state?.Revision,
            previous?.After.Revision,
            previousHash,
            issues,
            gaps);
    }

    private static List<string> ReadLines(byte[] content, out bool endsWithNewline)
    {
        endsWithNewline = content.Length == 0 || content[^1] == (byte)'\n';
        var lines = Encoding.UTF8.GetString(content).Split('\n').ToList();
        if (endsWithNewline)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private static bool IsWellFormed(AuditRecord record) =>
        record.After is { Balances: not null, Sequence: not null }
        && (record.Before is null || record.Before is { Balances: not null, Sequence: not null })
        && !string.IsNullOrEmpty(record.Kind);

    private static void CheckRevisions(AuditRecord record, AuditRecord? previous, int line, List<AuditIssue> issues, List<AuditGap> gaps)
    {
        if (previous is null)
        {
            if (record.Before is not null)
            {
                gaps.Add(new AuditGap(0, record.Before.Revision, "BeforeFirstRecord"));
            }
        }
        else if (record.Before is null)
        {
            issues.Add(new AuditIssue(AuditSeverity.Warning, "UnexpectedCreate", line, record.Seq, "A creation record follows other records: the player file was created again."));
        }
        else if (record.Before.Revision > previous.After.Revision)
        {
            gaps.Add(new AuditGap(previous.After.Revision, record.Before.Revision, "BetweenRecords"));
        }
        else if (record.Before.Revision < previous.After.Revision)
        {
            issues.Add(new AuditIssue(
                AuditSeverity.Warning,
                "RevisionRewound",
                line,
                record.Seq,
                $"The state went back from revision {previous.After.Revision} to {record.Before.Revision}: a backup was restored or the newest commit was lost."));
        }

        if (record.After.Revision <= (record.Before?.Revision ?? 0))
        {
            issues.Add(Error("RevisionNotIncreasing", line, record.Seq, "A commit must increase the revision."));
        }
    }

    private async Task CheckKindAsync(AuditRecord record, int line, List<AuditIssue> issues, CancellationToken cancellationToken)
    {
        CheckLedger(record, line, issues);
        if (record.Kind == AuditKinds.Place)
        {
            foreach (string type in Union(record.Before, record.After, AuditBalances.Wallet))
            {
                if (AuditBalances.Amount(record.Before, AuditBalances.Wallet, type) != AuditBalances.Amount(record.After, AuditBalances.Wallet, type))
                {
                    issues.Add(Error("WalletChangedByPlace", line, record.Seq, $"PLACE changed the {type} balance; only TOPPLE may grant rewards."));
                }
            }

            // Phase 4: PLACE spends a turn and nothing else; Charge, items, the bank and capacity change only elsewhere.
            foreach (string balance in ProgressionBalances)
            {
                if (Changed(record, balance) is { } key)
                {
                    issues.Add(Error("ProgressionChangedByPlace", line, record.Seq, $"PLACE changed {balance}.{key}; only TOPPLE and upgrades change progression."));
                }
            }

            if (Delta(record, AuditBalances.Turns, AuditBalances.TurnsCapacity) != 0)
            {
                issues.Add(Error("ProgressionChangedByPlace", line, record.Seq, "PLACE changed the turn capacity."));
            }

            if (Changed(record, AuditBalances.Battle) is { } battleKey)
            {
                issues.Add(Error("BattleChangedByPlace", line, record.Seq, $"PLACE changed battle.{battleKey}; only TOPPLE and attacks change charges and shields."));
            }
        }
        else if (record.Kind == AuditKinds.Topple)
        {
            await CheckToppleAsync(record, line, issues, cancellationToken);
        }
        else if (record.Kind == AuditKinds.Upgrade)
        {
            CheckUpgrade(record, line, issues);
        }
        else if (record.Kind == AuditKinds.Loadout)
        {
            CheckLoadout(record, line, issues);
        }
    }

    private static readonly string[] ProgressionBalances = [AuditBalances.Charge, AuditBalances.Progression, AuditBalances.Legacy, AuditBalances.LegacyCopies, AuditBalances.Frozen];

    /// <summary>
    /// Continuation spec 5: every intent moves each wallet balance by exactly the net of the currency transactions it
    /// committed. Checked for records of builds that keep the ledger (both snapshots carry it); creation and dev tools
    /// (no request) are not intents.
    /// </summary>
    private static void CheckLedger(AuditRecord record, int line, List<AuditIssue> issues)
    {
        if (record.Request is null || !HasLedger(record.Before) || !HasLedger(record.After))
        {
            return;
        }

        var currencies = Union(record.Before, record.After, AuditBalances.Wallet)
            .Union(Union(record.Before, record.After, AuditBalances.Ledger).Where(k => k != AuditBalances.LedgerCount), StringComparer.Ordinal);
        foreach (string currency in currencies)
        {
            long wallet = Delta(record, AuditBalances.Wallet, currency);
            long ledger = Delta(record, AuditBalances.Ledger, currency);
            if (wallet != ledger)
            {
                issues.Add(Error("LedgerMismatch", line, record.Seq, $"{currency} changed by {wallet} but the currency ledger records {ledger}."));
            }
        }

        if (Delta(record, AuditBalances.Ledger, AuditBalances.LedgerCount) < 0)
        {
            issues.Add(Error("LedgerMismatch", line, record.Seq, "The currency ledger lost transactions."));
        }
    }

    private static bool HasLedger(AuditSnapshot? snapshot) =>
        snapshot is not null && snapshot.Balances.ContainsKey(AuditBalances.Ledger);

    /// <summary>
    /// A capacity upgrade only converts Charge into capacity: the Charge balance falls by exactly what the spent counter
    /// rises (the price), capacity rises by exactly the capacity bought, one upgrade at a time, and regeneration only
    /// settles turns at the old capacity (the new room is never filled). Nothing else changes.
    /// </summary>
    private static void CheckUpgrade(AuditRecord record, int line, List<AuditIssue> issues)
    {
        if (record.Before is null)
        {
            issues.Add(Error("MalformedRecord", line, record.Seq, "An Upgrade record needs the state before."));
            return;
        }

        long cost = Delta(record, AuditBalances.Charge, AuditBalances.ChargeSpent);
        long step = Delta(record, AuditBalances.Progression, AuditBalances.CapacityGained);
        long capacityBefore = AuditBalances.Amount(record.Before, AuditBalances.Turns, AuditBalances.TurnsCapacity);
        long currentBefore = AuditBalances.Amount(record.Before, AuditBalances.Turns, AuditBalances.TurnsCurrent);
        long currentAfter = AuditBalances.Amount(record.After, AuditBalances.Turns, AuditBalances.TurnsCurrent);
        bool ok = cost > 0
            && Delta(record, AuditBalances.Charge, AuditBalances.ChargeBalance) == -cost
            && Delta(record, AuditBalances.Charge, AuditBalances.ChargeLifetime) == 0
            && Delta(record, AuditBalances.Progression, AuditBalances.CapacityUpgrades) == 1
            && step > 0
            && Delta(record, AuditBalances.Turns, AuditBalances.TurnsCapacity) == step
            && currentAfter >= currentBefore
            && currentAfter <= Math.Max(currentBefore, capacityBefore)
            && Delta(record, AuditBalances.Progression, AuditBalances.MultiplierBonus) == 0
            && Delta(record, AuditBalances.Progression, AuditBalances.PerfectClaims) == 0
            && Changed(record, AuditBalances.Wallet) is null
            && Changed(record, AuditBalances.Legacy) is null
            && Changed(record, AuditBalances.LegacyCopies) is null
            && Changed(record, AuditBalances.Frozen) is null
            && record.Before.Sequence == record.After.Sequence;
        if (!ok)
        {
            issues.Add(Error("UpgradeMismatch", line, record.Seq, $"A capacity upgrade must spend exactly its price in Charge ({cost}) for exactly the capacity it bought ({step}), fill no new room and change nothing else."));
        }
    }

    /// <summary>A loadout change happens only on an empty sequence and changes no balance at all.</summary>
    private static void CheckLoadout(AuditRecord record, int line, List<AuditIssue> issues)
    {
        string[] balances = [AuditBalances.Wallet, AuditBalances.Turns, .. ProgressionBalances];
        bool ok = record.Before is not null
            && record.Before.Sequence == record.After.Sequence
            && record.After.Sequence.Length == 0
            && balances.All(balance => Changed(record, balance) is null);
        if (!ok)
        {
            issues.Add(Error("LoadoutChangedBalances", line, record.Seq, "A Legacy loadout change must happen on an empty sequence and change no balance."));
        }
    }

    private static long Delta(AuditRecord record, string balance, string key) =>
        AuditBalances.Amount(record.After, balance, key) - AuditBalances.Amount(record.Before, balance, key);

    /// <returns>The first key of <paramref name="balance"/> that differs between before and after, or null.</returns>
    private static string? Changed(AuditRecord record, string balance) =>
        IsLateGroupMissing(record, balance)
            ? null
            : Union(record.Before, record.After, balance).FirstOrDefault(key => Delta(record, balance, key) != 0);

    /// <summary>A group added after the audit started is compared only when both snapshots of the record carry it.</summary>
    private static bool IsLateGroupMissing(AuditRecord record, string balance) =>
        AuditBalances.LateGroups.Contains(balance) && (!HasGroup(record.Before, balance) || !HasGroup(record.After, balance));

    private async Task CheckToppleAsync(AuditRecord record, int line, List<AuditIssue> issues, CancellationToken cancellationToken)
    {
        if (record.Before is null || record.After.LastRun is not { } runRef)
        {
            issues.Add(Error("MalformedRecord", line, record.Seq, "A Topple record needs the state before and the committed run."));
            return;
        }

        ToppleRun? run;
        try
        {
            run = await repository.LoadRunAsync(record.PlayerId, runRef.RunId, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or ArgumentException)
        {
            issues.Add(Error("RunUnreadable", line, record.Seq, $"Run {runRef.RunId} could not be read ({ex.GetType().Name})."));
            return;
        }

        if (run is null)
        {
            issues.Add(Error("RunMissing", line, record.Seq, $"Run {runRef.RunId} is missing."));
            return;
        }

        if (!string.Equals(OutcomeHasher.Compute(run), run.OutcomeHash, StringComparison.Ordinal))
        {
            issues.Add(Error("RunTampered", line, record.Seq, $"Run {run.RunId} fails its outcome hash: it was changed after the commit."));
        }

        if (!string.Equals(run.OutcomeHash, runRef.OutcomeHash, StringComparison.Ordinal)
            || run.StateRevisionBefore != record.Before.Revision
            || run.StateRevisionAfter != record.After.Revision
            || !string.Equals(run.SequenceId, record.Before.Sequence.Id, StringComparison.Ordinal)
            || run.Stones.Count != record.Before.Sequence.Length)
        {
            issues.Add(Error("RunMismatch", line, record.Seq, $"Run {run.RunId} does not match the audited commit (outcome hash, revisions or consumed sequence)."));
        }

        var granted = run.RewardLedger
            .GroupBy(e => e.RewardType, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Sum(e => e.Amount), StringComparer.Ordinal);
        foreach (string type in Union(record.Before, record.After, AuditBalances.Wallet).Union(granted.Keys, StringComparer.Ordinal))
        {
            long delta = AuditBalances.Amount(record.After, AuditBalances.Wallet, type) - AuditBalances.Amount(record.Before, AuditBalances.Wallet, type);
            long ledger = granted.GetValueOrDefault(type);
            if (delta != ledger)
            {
                issues.Add(Error("LedgerMismatch", line, record.Seq, $"{type} changed by {delta} but the ledger of run {run.RunId} grants {ledger}."));
            }
        }

        foreach (string key in Union(record.Before, record.After, AuditBalances.Turns))
        {
            if (AuditBalances.Amount(record.Before, AuditBalances.Turns, key) != AuditBalances.Amount(record.After, AuditBalances.Turns, key))
            {
                issues.Add(Error("TurnsChangedByTopple", line, record.Seq, $"TOPPLE is free, but turns.{key} changed."));
            }
        }

        CheckToppleProgress(record, run, line, issues);
        CheckToppleBattle(record, run, line, issues);
    }

    /// <summary>
    /// Continuation spec 2: a TOPPLE adds exactly the charge its run granted and moves the shields exactly as the run
    /// recorded; a run without a battle record changes neither. Checked when both snapshots carry the battle group.
    /// </summary>
    private static void CheckToppleBattle(AuditRecord record, ToppleRun run, int line, List<AuditIssue> issues)
    {
        if (!HasGroup(record.Before, AuditBalances.Battle) || !HasGroup(record.After, AuditBalances.Battle))
        {
            return;
        }

        var b = run.Battle;
        long charges = Delta(record, AuditBalances.Battle, AuditBalances.BattleCharges);
        long shields = Delta(record, AuditBalances.Battle, AuditBalances.BattleShields);
        long expectedShields = b is null ? 0 : b.ShieldsAfter - b.ShieldsBefore;
        if (charges != (b?.ChargeId is null ? 0 : 1) || shields != expectedShields)
        {
            issues.Add(Error("BattleMismatch", line, record.Seq, $"TOPPLE changed charges by {charges} and shields by {shields}, but run {run.RunId} grants {(b?.ChargeId is null ? 0 : 1)} and {expectedShields}."));
        }
    }

    private static bool HasGroup(AuditSnapshot? snapshot, string group) =>
        snapshot is not null && snapshot.Balances.ContainsKey(group);

    /// <summary>
    /// Phase 4: the run's progress record decides every progression change of its TOPPLE: Charge rises by exactly the
    /// award (balance and lifetime), the multiplier and the Perfect claims move as recorded, Legacy ranks become the
    /// dropped ranks and the Freeze bank becomes the bank the run left. Runs without a progress record change none of it.
    /// </summary>
    private static void CheckToppleProgress(AuditRecord record, ToppleRun run, int line, List<AuditIssue> issues)
    {
        var p = run.Progress;
        long charge = p?.Charge.Total ?? 0;
        if (Delta(record, AuditBalances.Charge, AuditBalances.ChargeBalance) != charge
            || Delta(record, AuditBalances.Charge, AuditBalances.ChargeLifetime) != charge
            || Delta(record, AuditBalances.Charge, AuditBalances.ChargeSpent) != 0)
        {
            issues.Add(Error("ChargeMismatch", line, record.Seq, $"Charge changed by {Delta(record, AuditBalances.Charge, AuditBalances.ChargeBalance)} but run {run.RunId} awards {charge}."));
        }

        long multiplierAfter = p?.MultiplierAfterBasisPoints ?? AuditBalances.Amount(record.Before, AuditBalances.Progression, AuditBalances.MultiplierBonus);
        bool progressionOk = Delta(record, AuditBalances.Progression, AuditBalances.CapacityUpgrades) == 0
            && Delta(record, AuditBalances.Progression, AuditBalances.CapacityGained) == 0
            && Delta(record, AuditBalances.Progression, AuditBalances.PerfectClaims) == (p?.Perfect is { Claimed: true } ? 1 : 0)
            && AuditBalances.Amount(record.After, AuditBalances.Progression, AuditBalances.MultiplierBonus) == Math.Max(multiplierAfter, AuditBalances.Amount(record.Before, AuditBalances.Progression, AuditBalances.MultiplierBonus));

        var ranks = AuditBalances.Keys(record.Before, AuditBalances.Legacy).ToDictionary(k => k, k => AuditBalances.Amount(record.Before, AuditBalances.Legacy, k), StringComparer.Ordinal);
        foreach (var drop in p?.LegacyDrops ?? [])
        {
            ranks[drop.ItemId] = Math.Max(ranks.GetValueOrDefault(drop.ItemId), drop.RankAfter);
        }

        bool legacyOk = ranks.Keys.Union(AuditBalances.Keys(record.After, AuditBalances.Legacy), StringComparer.Ordinal)
            .All(k => ranks.GetValueOrDefault(k) == AuditBalances.Amount(record.After, AuditBalances.Legacy, k));
        if (!IsLateGroupMissing(record, AuditBalances.LegacyCopies))
        {
            // Drops apply in order, so a card collected twice in one run ends at its last drop's copies.
            var copies = AuditBalances.Keys(record.Before, AuditBalances.LegacyCopies).ToDictionary(k => k, k => AuditBalances.Amount(record.Before, AuditBalances.LegacyCopies, k), StringComparer.Ordinal);
            foreach (var drop in p?.LegacyDrops ?? [])
            {
                copies[drop.ItemId] = drop.CopiesAfter;
            }

            legacyOk &= copies.Keys.Union(AuditBalances.Keys(record.After, AuditBalances.LegacyCopies), StringComparer.Ordinal)
                .All(k => copies.GetValueOrDefault(k) == AuditBalances.Amount(record.After, AuditBalances.LegacyCopies, k));
        }
        var bankAfter = p is null
            ? AuditBalances.Keys(record.Before, AuditBalances.Frozen).ToDictionary(k => k, k => AuditBalances.Amount(record.Before, AuditBalances.Frozen, k), StringComparer.Ordinal)
            : p.Frozen.BankAfter.ToDictionary(b => b.RewardType, b => b.Amount, StringComparer.Ordinal);
        bool frozenOk = bankAfter.Keys.Union(AuditBalances.Keys(record.After, AuditBalances.Frozen), StringComparer.Ordinal)
            .All(k => bankAfter.GetValueOrDefault(k) == AuditBalances.Amount(record.After, AuditBalances.Frozen, k));
        if (!progressionOk || !legacyOk || !frozenOk)
        {
            issues.Add(Error("ProgressMismatch", line, record.Seq, $"Progression changed differently from what run {run.RunId} records (multiplier, Perfect claims, Legacy ranks or card copies, or Freeze bank)."));
        }
    }

    private static void CheckAgainstState(PlayerState? state, AuditRecord? newest, int line, List<AuditIssue> issues, List<AuditGap> gaps)
    {
        if (state is null)
        {
            return;
        }

        if (newest is null)
        {
            gaps.Add(new AuditGap(0, state.Revision, "NoRecords"));
        }
        else if (state.Revision > newest.After.Revision)
        {
            gaps.Add(new AuditGap(newest.After.Revision, state.Revision, "AfterLastRecord"));
        }
        else if (state.Revision < newest.After.Revision)
        {
            issues.Add(new AuditIssue(
                AuditSeverity.Warning,
                "StateBehindAudit",
                line,
                newest.Seq,
                $"The committed state is at revision {state.Revision} but the audit reaches {newest.After.Revision}: a backup was restored or the newest commit was lost."));
        }
        else if (!Same(newest.After, AuditBalances.Capture(state)))
        {
            issues.Add(Error("HeadMismatch", line, newest.Seq, "The newest record does not describe the committed state."));
        }
    }

    /// <summary>
    /// The newest record must describe the committed state. A balance a record does not list counts as zero, so a record
    /// written before a balance existed (for example Phase 3 records next to Phase 4 progression) still matches.
    /// </summary>
    private static bool Same(AuditSnapshot recorded, AuditSnapshot actual) =>
        recorded.Revision == actual.Revision
        && recorded.Sequence == actual.Sequence
        && recorded.LastRun == actual.LastRun
        && recorded.Balances.Keys.Union(actual.Balances.Keys, StringComparer.Ordinal)
            .Where(balance => recorded.Balances.ContainsKey(balance) || !AuditBalances.LateGroups.Contains(balance))
            .All(balance =>
            AuditBalances.Keys(recorded, balance).Union(AuditBalances.Keys(actual, balance), StringComparer.Ordinal)
                .All(key => AuditBalances.Amount(recorded, balance, key) == AuditBalances.Amount(actual, balance, key)));

    private static IEnumerable<string> Union(AuditSnapshot? before, AuditSnapshot? after, string balance) =>
        AuditBalances.Keys(before, balance).Union(AuditBalances.Keys(after, balance), StringComparer.Ordinal);

    private static AuditIssue Error(string code, int line, long seq, string message) => new(AuditSeverity.Error, code, line, seq, message);
}
