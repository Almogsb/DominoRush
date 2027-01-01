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
        public RivalProfile profile;
        public int coinPercent = 100; // later worlds pay more for the same raid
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
        public int strikeWindowBp;
        public int strikeBonusBp;
        public int strikeMissBp;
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
        public bool shieldBroken;
    }

    public sealed class WreckResult
    {
        public bool ok;
        public string error;
        public string targetId;
        public bool shieldBroken;
        public bool landmarkDamaged;
        public bool sparring;
        public int coins;
    }

    public sealed class RaidState
    {
        public readonly List<RivalState> Rivals = new List<RivalState>();

        public RaidState(TumbleConfig config)
        {
            foreach (var profile in config.rivals.profiles)
            {
                Rivals.Add(new RivalState { id = profile.id, name = profile.name, vault = profile.startingVaultCoins, profile = profile });
            }
        }

        // One real day passes for every rival: the vault grows, and some of them buy a shield.
        public void AccrueDaily(SeededRng rng)
        {
            foreach (var rival in Rivals)
            {
                rival.vault = System.Math.Min(rival.profile.vaultCapCoins, rival.vault + rival.profile.vaultIncomePerDayCoins);
                if (rival.shield < 1 && rng.Range(0, 9999) < rival.profile.shieldChanceBp) rival.shield++;
            }
        }

        public void SetCoinPercent(int percent)
        {
            foreach (var rival in Rivals) rival.coinPercent = percent;
        }

        // Half of the strike bonus, times the chance the window gives: what a fair player can expect there.
        private static long Expected(TumbleConfig config, RivalState rival)
        {
            return PreviewSteal(config, rival) * (20000L + ((long)rival.profile.strikeBonusBp * rival.profile.strikeWindowBp / 10000L));
        }

        // The best raid is the one that pays most, which a shield can change.
        public int BestRaidIndex(TumbleConfig config)
        {
            if (Rivals.Count == 0) return -1;
            var best = 0;
            for (var i = 1; i < Rivals.Count; i++)
            {
                if (Expected(config, Rivals[i]) > Expected(config, Rivals[best])) best = i;
            }

            return best;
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

        public int BestWreckIndex(TumbleConfig config)
        {
            var best = Rivals.Count - 1;
            for (var i = best - 1; i >= 0; i--)
            {
                if (WreckCoins(config, Rivals[i]) >= WreckCoins(config, Rivals[best])) best = i;
            }

            return best;
        }

        public int FindIndex(string targetId)
        {
            for (var i = 0; i < Rivals.Count; i++)
            {
                if (Rivals[i].id == targetId) return i;
            }

            return -1;
        }

        public int RecommendedIndex(TumbleConfig config, string kind)
        {
            return kind == "wreck" ? BestWreckIndex(config) : BestRaidIndex(config);
        }

        public List<RaidTargetView> Targets(TumbleConfig config, string kind, int maxCount, string revengeTargetId)
        {
            var views = new List<RaidTargetView>();
            var recommended = RecommendedIndex(config, kind);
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
                    previewSteal = kind == "wreck" ? WreckCoins(config, rival) : PreviewSteal(config, rival),
                    strikeWindowBp = rival.profile.strikeWindowBp,
                    strikeBonusBp = rival.profile.strikeBonusBp,
                    strikeMissBp = rival.profile.strikeMissBp,
                });
            }

            return views;
        }

        // What a raid takes before any bonus; the target list shows this number and ResolveRaid pays it.
        public static int PreviewSteal(TumbleConfig config, RivalState target)
        {
            return Scaled(FromVault(config, target), target);
        }

        private static int Scaled(int coins, RivalState target)
        {
            return (int)((long)coins * target.coinPercent / 100L);
        }

        private static int FromVault(TumbleConfig config, RivalState target)
        {
            var steal = (int)System.Math.Min(config.rivals.stealCapCoins, (long)target.vault * config.rivals.stealShareBp / 10000L);
            if (target.shield > 0) steal = (int)((long)steal * config.rivals.shieldedStealBp / 10000L);
            return System.Math.Max(config.rivals.minVaultForRaid, steal);
        }

        public static int WreckCoins(TumbleConfig config, RivalState target)
        {
            return Scaled(target.shield > 0 ? config.rewards.wreckShieldCoins : config.rewards.wreckDamageCoins, target);
        }

        public RaidLaunchResult RaidRichest(TumbleConfig config)
        {
            if (Rivals.Count == 0) return new RaidLaunchResult { ok = false, error = "NoRival" };
            return ResolveRaid(config, Rivals[BestRaidIndex(config)].id, 0, false);
        }

        public RaidLaunchResult ResolveRaid(TumbleConfig config, string targetId, int bonusBp, bool revenge, bool missed = false)
        {
            var index = FindIndex(targetId);
            if (index < 0) return new RaidLaunchResult { ok = false, error = "UnknownRival" };
            var target = Rivals[index];
            var vaultBefore = target.vault;
            var taken = FromVault(config, target);
            var capped = taken >= config.rivals.stealCapCoins;
            if (missed) taken = (int)((long)taken * target.profile.strikeMissBp / 10000L);
            var baseSteal = Scaled(taken, target);
            var shieldBroken = target.shield > 0;
            if (shieldBroken) target.shield--;
            target.vault -= System.Math.Min(target.vault, taken);

            var bonus = (int)((long)baseSteal * System.Math.Max(0, bonusBp) / 10000L); // the cap limits the vault's share, never the strike

            return new RaidLaunchResult
            {
                ok = true,
                targetId = target.id,
                baseStolen = baseSteal,
                stolen = baseSteal + bonus,
                bonusCoins = bonus,
                shieldBroken = shieldBroken,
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
            return ResolveWreck(config, Rivals[BestWreckIndex(config)].id);
        }

        public WreckResult ResolveWreck(TumbleConfig config, string targetId)
        {
            var index = FindIndex(targetId);
            if (index < 0) return new WreckResult { ok = false, error = "UnknownRival" };
            var target = Rivals[index];
            var coins = WreckCoins(config, target);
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
                    coins = coins,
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
                coins = coins,
            };
        }
    }
}
