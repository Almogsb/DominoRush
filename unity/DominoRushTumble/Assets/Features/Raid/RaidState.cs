using System.Collections.Generic;
using DominoRush.Core.Config;
using DominoRush.Features.Tumble;

namespace DominoRush.Features.Raid
{
    public sealed class RivalState
    {
        public string id;
        public string name;
        public int vault;
        public int shield;
        public int damagedLandmarks;
        public bool sparring = true;
    }

    public sealed class RaidTargetView
    {
        public string id;
        public string name;
        public int vault;
        public int shield;
        public int damagedLandmarks;
        public bool sparring;
        public bool recommended;
        public bool revenge;
        public int previewSteal;
    }

    public sealed class RaidLaunchResult
    {
        public bool ok;
        public string error;
        public string targetId;
        public int stolen;
        public int cap;
        public int vaultBefore;
        public int vaultAfter;
        public bool capped;
        public bool sparring;
        public int bonusCoins;
        public bool revenge;
        public int baseStolen;
    }

    public sealed class WreckResult
    {
        public bool ok;
        public string error;
        public string targetId;
        public bool shieldBroken;
        public bool landmarkDamaged;
        public bool sparring;
    }

    public sealed class RaidState
    {
        public readonly List<RivalState> Rivals = new List<RivalState>();

        public RaidState(TumbleConfig config)
        {
            var count = config.rivals.rivalCount;
            for (var i = 0; i < count; i++)
            {
                Rivals.Add(new RivalState
                {
                    id = "sparring-" + (i + 1),
                    name = config.rivals.label + " " + (i + 1),
                    vault = config.rivals.startingVaultCoins,
                    shield = 0,
                    damagedLandmarks = 0,
                    sparring = true,
                });
            }
        }

        public void AccrueDaily(TumbleConfig config, SeededRng rng)
        {
            foreach (var rival in Rivals)
            {
                rival.vault = System.Math.Min(config.rivals.vaultCapCoins, rival.vault + config.rivals.vaultIncomePerDayCoins);
                if (rival.shield < 1 && rng.Range(0, 9999) < config.rivals.rivalShieldChanceBp) rival.shield++;
            }
        }

        public int RichestIndex()
        {
            if (Rivals.Count == 0) return -1;
            var best = 0;
            for (var i = 1; i < Rivals.Count; i++)
            {
                if (Rivals[i].vault > Rivals[best].vault) best = i;
            }

            return best;
        }

        public int ShieldedOrRichestIndex()
        {
            for (var i = 0; i < Rivals.Count; i++)
            {
                if (Rivals[i].shield > 0) return i;
            }

            return RichestIndex();
        }

        public int FindIndex(string targetId)
        {
            for (var i = 0; i < Rivals.Count; i++)
            {
                if (Rivals[i].id == targetId) return i;
            }

            return -1;
        }

        public int RecommendedIndex(string kind)
        {
            return kind == "wreck" ? ShieldedOrRichestIndex() : RichestIndex();
        }

        public List<RaidTargetView> Targets(TumbleConfig config, string kind, int maxCount, string revengeTargetId)
        {
            var views = new List<RaidTargetView>();
            var recommended = RecommendedIndex(kind);
            var count = System.Math.Min(maxCount <= 0 ? Rivals.Count : maxCount, Rivals.Count);
            for (var i = 0; i < count; i++)
            {
                var rival = Rivals[i];
                views.Add(new RaidTargetView
                {
                    id = rival.id,
                    name = rival.name,
                    vault = rival.vault,
                    shield = rival.shield,
                    damagedLandmarks = rival.damagedLandmarks,
                    sparring = rival.sparring,
                    recommended = i == recommended,
                    revenge = revengeTargetId != null && rival.id == revengeTargetId,
                    previewSteal = kind == "wreck" ? 0 : PreviewSteal(config, rival),
                });
            }

            return views;
        }

        public static int PreviewSteal(TumbleConfig config, RivalState target)
        {
            var share = (int)((long)target.vault * config.rivals.stealShareBp / 10000L);
            var steal = System.Math.Min(target.vault, System.Math.Min(config.rivals.stealCapCoins, share));
            if (steal < config.rivals.minVaultForRaid)
            {
                steal = System.Math.Min(config.rivals.stealCapCoins, config.rewards.coinsMedium.min);
            }

            return steal;
        }

        public RaidLaunchResult RaidRichest(TumbleConfig config, SeededRng rng)
        {
            if (Rivals.Count == 0) return new RaidLaunchResult { ok = false, error = "NoRival" };
            return ResolveRaid(config, Rivals[RichestIndex()].id, rng, 0, false);
        }

        public RaidLaunchResult ResolveRaid(TumbleConfig config, string targetId, SeededRng rng, int bonusBp, bool revenge)
        {
            var index = FindIndex(targetId);
            if (index < 0) return new RaidLaunchResult { ok = false, error = "UnknownRival" };
            var target = Rivals[index];
            var vaultBefore = target.vault;
            var share = (int)((long)vaultBefore * config.rivals.stealShareBp / 10000L);
            var baseSteal = System.Math.Min(vaultBefore, System.Math.Min(config.rivals.stealCapCoins, share));
            var capped = baseSteal >= config.rivals.stealCapCoins || share > config.rivals.stealCapCoins;
            if (baseSteal < config.rivals.minVaultForRaid)
            {
                var range = config.rewards.coinsMedium;
                baseSteal = System.Math.Min(config.rivals.stealCapCoins, rng.Range(range.min, range.max));
                capped = false;
            }
            else
            {
                target.vault -= baseSteal;
            }

            var bonus = 0;
            if (bonusBp > 0 && baseSteal > 0)
            {
                bonus = (int)((long)baseSteal * bonusBp / 10000L);
                var room = config.rivals.stealCapCoins - baseSteal;
                if (bonus > room) bonus = System.Math.Max(0, room);
            }

            return new RaidLaunchResult
            {
                ok = true,
                targetId = target.id,
                baseStolen = baseSteal,
                stolen = baseSteal + bonus,
                bonusCoins = bonus,
                revenge = revenge,
                cap = config.rivals.stealCapCoins,
                vaultBefore = vaultBefore,
                vaultAfter = target.vault,
                capped = capped,
                sparring = target.sparring,
            };
        }

        public WreckResult WreckBest(TumbleConfig config)
        {
            if (Rivals.Count == 0) return new WreckResult { ok = false, error = "NoRival" };
            return ResolveWreck(config, Rivals[ShieldedOrRichestIndex()].id);
        }

        public WreckResult ResolveWreck(TumbleConfig config, string targetId)
        {
            var index = FindIndex(targetId);
            if (index < 0) return new WreckResult { ok = false, error = "UnknownRival" };
            var target = Rivals[index];
            if (target.shield > 0)
            {
                target.shield--;
                return new WreckResult
                {
                    ok = true,
                    targetId = target.id,
                    shieldBroken = true,
                    landmarkDamaged = false,
                    sparring = target.sparring,
                };
            }

            target.damagedLandmarks++;
            return new WreckResult
            {
                ok = true,
                targetId = target.id,
                shieldBroken = false,
                landmarkDamaged = true,
                sparring = target.sparring,
            };
        }
    }
}
