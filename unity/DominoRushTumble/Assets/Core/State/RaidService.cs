using System;
using System.Collections.Generic;
using DominoRush.Core.Config;
using DominoRush.Features.Raid;
using DominoRush.Features.Tumble;

namespace DominoRush.Core.State
{
    public sealed class RaidService
    {
        private readonly TumbleConfig config;

        public readonly RaidState Raids;
        public string PendingTokenKind { get; private set; }
        public string PendingTokenId { get; private set; }
        public string RevengeTargetId { get; private set; }
        public DateTime RevengeExpiresUtc { get; private set; }
        public int IncomingQueueCount { get; private set; }
        public string LastIncomingAttackerId { get; private set; }

        public RaidService(TumbleConfig config)
        {
            this.config = config;
            Raids = new RaidState(config);
        }

        public bool HasPendingToken => !string.IsNullOrEmpty(PendingTokenKind);
        public int TokenSequence { get; private set; }

        public void GrantToken(string kind)
        {
            TokenSequence++;
            PendingTokenKind = kind;
            PendingTokenId = kind + "-" + TokenSequence.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public void SetTokenSequence(int sequence)
        {
            TokenSequence = sequence;
        }

        public void SetPendingToken(string kind, string id)
        {
            PendingTokenKind = kind;
            PendingTokenId = id;
        }

        public void ClearPendingToken()
        {
            PendingTokenKind = null;
            PendingTokenId = null;
        }

        public string ActiveRevengeTarget(DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(RevengeTargetId)) return null;
            return nowUtc < RevengeExpiresUtc ? RevengeTargetId : null;
        }

        public void SetRevenge(string targetId, DateTime expiresUtc)
        {
            RevengeTargetId = targetId;
            RevengeExpiresUtc = expiresUtc;
        }

        public void ClearRevenge()
        {
            RevengeTargetId = null;
            RevengeExpiresUtc = default(DateTime);
        }

        public List<RaidTargetView> Targets(string kind, DateTime nowUtc)
        {
            return Raids.Targets(config, kind, config.raid.targetChoiceCount, ActiveRevengeTarget(nowUtc));
        }

        public string RecommendedTargetId(string kind)
        {
            var index = Raids.RecommendedIndex(kind);
            return index >= 0 && index < Raids.Rivals.Count ? Raids.Rivals[index].id : null;
        }

        public RaidLaunchResult ResolveRaid(string targetId, SeededRng rng, DateTime nowUtc, int extraBonusBp = 0)
        {
            if (PendingTokenKind != "raid") return new RaidLaunchResult { ok = false, error = "NoRaidToken" };
            var id = string.IsNullOrEmpty(targetId) ? RecommendedTargetId("raid") : targetId;
            var revengeTarget = ActiveRevengeTarget(nowUtc);
            var isRevenge = revengeTarget != null && revengeTarget == id;
            var bonusBp = Math.Max(isRevenge ? config.raid.revengeBonusBp : 0, extraBonusBp);
            var result = Raids.ResolveRaid(config, id, rng, bonusBp, isRevenge);
            if (result.ok)
            {
                ClearPendingToken();
                if (isRevenge) ClearRevenge();
            }

            return result;
        }

        public WreckResult ResolveWreck(string targetId)
        {
            if (PendingTokenKind != "wreck") return new WreckResult { ok = false, error = "NoWreckToken" };
            var id = string.IsNullOrEmpty(targetId) ? RecommendedTargetId("wreck") : targetId;
            var result = Raids.ResolveWreck(config, id);
            if (result.ok) ClearPendingToken();
            return result;
        }

        public void SetIncomingState(int count, string lastAttackerId)
        {
            IncomingQueueCount = count;
            LastIncomingAttackerId = lastAttackerId;
        }

        public void RegisterIncoming(DateTime nowUtc, string attackerId)
        {
            IncomingQueueCount++;
            LastIncomingAttackerId = attackerId;
            if (!string.IsNullOrEmpty(attackerId))
            {
                RevengeTargetId = attackerId;
                RevengeExpiresUtc = nowUtc.AddHours(config.raid.revengeHours);
            }
        }
    }
}
