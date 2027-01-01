using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DominoRush.Core.Config;

namespace DominoRush.Features.Shop
{
    public sealed class ShopPurchase
    {
        public bool ok;
        public string error;
        public string skuId;
        public int coins;
        public int cards;
        public int shields;
        public int pushes;
        public int gemsCost;
        public string cosmetic;
        public bool unlocksPass;
    }

    public sealed class ShopState
    {
        private readonly TumbleConfig config;
        private readonly HashSet<string> owned = new HashSet<string>();
        private int spendTodayGems;
        private string spendDayKey = string.Empty;

        public int SpendTodayGems => spendTodayGems;

        public ShopState(TumbleConfig config)
        {
            this.config = config;
        }

        public void EnsureDay(DateTime nowUtc)
        {
            var key = nowUtc.ToUniversalTime().ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            if (key == spendDayKey) return;
            spendDayKey = key;
            spendTodayGems = 0;
        }

        public ShopSku Find(string id)
        {
            if (config.shop == null || config.shop.skus == null) return null;
            foreach (var sku in config.shop.skus)
            {
                if (sku != null && sku.id == id) return sku;
            }

            return null;
        }

        public bool IsOwned(string id)
        {
            return owned.Contains(id);
        }

        public bool IsAvailable(ShopSku sku, bool firstSocialWin)
        {
            if (sku == null) return false;
            if (sku.requiresFirstSocialWin && !firstSocialWin) return false;
            if (sku.oneTime && owned.Contains(sku.id)) return false;
            return true;
        }

        public ShopPurchase Purchase(string id, bool firstSocialWin, int currentGems, DateTime nowUtc, bool pushesFull, int shieldRoom)
        {
            EnsureDay(nowUtc);
            var sku = Find(id);
            if (sku == null) return new ShopPurchase { ok = false, error = "UnknownSku" };
            if (sku.oneTime && owned.Contains(sku.id)) return new ShopPurchase { ok = false, error = "AlreadyOwned" };
            if (sku.requiresFirstSocialWin && !firstSocialWin) return new ShopPurchase { ok = false, error = "LockedUntilFirstSocialWin" };
            if (sku.gems > 0)
            {
                if (currentGems < sku.gems) return new ShopPurchase { ok = false, error = "NotEnoughGems" };
                if (spendTodayGems + sku.gems > config.shop.dailySpendCapGems) return new ShopPurchase { ok = false, error = "SpendCapReached" };
            }

            var onlyPushes = sku.pushes > 0 && sku.coins <= 0 && sku.cards <= 0 && sku.shields <= 0 && !sku.unlocksPass && string.IsNullOrEmpty(sku.cosmetic);
            if (pushesFull && onlyPushes) return new ShopPurchase { ok = false, error = "PushesFull" };
            if (sku.shields > shieldRoom) return new ShopPurchase { ok = false, error = "ShieldsFull" };
            if (sku.gems > 0) spendTodayGems += sku.gems;
            if (sku.oneTime) owned.Add(sku.id);
            return new ShopPurchase
            {
                ok = true,
                skuId = sku.id,
                coins = sku.coins,
                cards = sku.cards,
                shields = sku.shields,
                pushes = sku.pushes,
                gemsCost = sku.gems,
                cosmetic = sku.cosmetic,
                unlocksPass = sku.unlocksPass,
            };
        }

        public string Encode()
        {
            var ids = new List<string>(owned);
            ids.Sort(StringComparer.Ordinal);
            return string.Join(",", ids.ToArray()) + ";" + spendTodayGems.ToString(CultureInfo.InvariantCulture) + ";" + spendDayKey;
        }

        public void Restore(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return;
            var parts = encoded.Split(';');
            owned.Clear();
            if (parts.Length > 0 && !string.IsNullOrEmpty(parts[0]))
            {
                foreach (var id in parts[0].Split(',')) owned.Add(id);
            }

            if (parts.Length > 1) int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out spendTodayGems);
            if (parts.Length > 2) spendDayKey = parts[2];
        }
    }

    public sealed class AdClaim
    {
        public bool ok;
        public string error;
        public string placementId;
        public string rewardType;
        public int amount;
        public bool doubledQuestReady;
    }

    public sealed class AdState
    {
        private readonly TumbleConfig config;
        private string dayKey = string.Empty;
        private readonly int[] counts;
        private bool questDoublePending;

        public bool QuestDoublePending => questDoublePending;
        public string Label => config.ads != null ? config.ads.label : "Simulated ad";

        public AdState(TumbleConfig config, DateTime nowUtc)
        {
            this.config = config;
            var length = config.ads != null && config.ads.placements != null ? config.ads.placements.Length : 0;
            counts = new int[length];
            EnsureDay(nowUtc);
        }

        public void EnsureDay(DateTime nowUtc)
        {
            var key = nowUtc.ToUniversalTime().ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            if (key == dayKey) return;
            dayKey = key;
            Array.Clear(counts, 0, counts.Length);
            questDoublePending = false;
        }

        public int Count(string placementId)
        {
            var index = PlacementIndex(placementId);
            return index >= 0 ? counts[index] : 0;
        }

        public int Remaining(string placementId)
        {
            var index = PlacementIndex(placementId);
            if (index < 0) return 0;
            return Math.Max(0, config.ads.placements[index].dailyCap - counts[index]);
        }

        private int PlacementIndex(string placementId)
        {
            if (config.ads == null || config.ads.placements == null) return -1;
            for (var i = 0; i < config.ads.placements.Length; i++)
            {
                if (config.ads.placements[i] != null && config.ads.placements[i].id == placementId) return i;
            }

            return -1;
        }

        public AdClaim Watch(string placementId, DateTime nowUtc, bool pushesFull)
        {
            EnsureDay(nowUtc);
            var index = PlacementIndex(placementId);
            if (index < 0) return new AdClaim { ok = false, error = "UnknownPlacement" };
            var placement = config.ads.placements[index];
            if (counts[index] >= placement.dailyCap) return new AdClaim { ok = false, error = "DailyCapReached" };
            if (pushesFull && placement.rewardType == "push") return new AdClaim { ok = false, error = "PushesFull" };
            counts[index]++;
            if (placement.rewardType == "questDouble") questDoublePending = true;
            return new AdClaim
            {
                ok = true,
                placementId = placement.id,
                rewardType = placement.rewardType,
                amount = placement.amount,
                doubledQuestReady = questDoublePending,
            };
        }

        public string Encode()
        {
            var builder = new StringBuilder();
            builder.Append(dayKey).Append(';').Append(questDoublePending ? "1" : "0");
            for (var i = 0; i < counts.Length; i++) builder.Append(';').Append(counts[i].ToString(CultureInfo.InvariantCulture));
            return builder.ToString();
        }

        public void Restore(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return;
            var parts = encoded.Split(';');
            if (parts.Length > 0) dayKey = parts[0];
            if (parts.Length > 1) questDoublePending = parts[1] == "1";
            for (var i = 0; i < counts.Length && i + 2 < parts.Length; i++)
            {
                int.TryParse(parts[i + 2], NumberStyles.Integer, CultureInfo.InvariantCulture, out counts[i]);
            }
        }
    }
}
