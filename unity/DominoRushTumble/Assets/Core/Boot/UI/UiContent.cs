using System;

namespace DominoRush.Core.UI
{
    public static class UiContent
    {
        public static readonly string[] CardNames =
        {
            "Sunflower Badge", "Millstone", "Windmill Sail", "Golden Wheat", "Farm Bell",
            "Orchard Apple", "Cottage Key", "Town Crest", "Rocco's Compass",
            "Lighthouse Lens", "Saltwater Taffy", "Pier Lantern", "Carousel Pony", "Balloon Reel",
            "Harbor Bell", "Candy Cane", "Sugar Sail", "Rocco's Map",
        };

        public static readonly string[] SetNames =
        {
            "Sunny Valley Relics",
            "Candy Harbor Relics",
        };

        private static readonly string[] WorldLoreLines =
        {
            "Sunny Valley - a sleepy farming valley where the dominoes still remember how to dance. Rebuild the farm, windmill and town gate to wake the valley, then follow the golden road to the harbor.",
            "Candy Harbor - a pastel port town of candy shops, carousels and lighthouse bells. Salt air, sugar clouds and bigger landmarks (about 1.35x Sunny Valley costs) await once Sunny Valley is complete.",
            "Crystal Cavern - a deep violet grotto of glowing spires, prisms and reflective pools. Rocco swaps to his miner helmet and lamp.",
            "Sky Garden - floating planters, white marble columns, waterfalls and sunflower canopies above the clouds. Explorer outfit, flower kit included.",
            "Toy Factory - steel gears, conveyor belts, toy blocks and brass pipes. Rocco rolls up in his builder hard hat and orange vest.",
            "Moon Festival - lantern-lit pagodas, red torii gates, star terraces and a golden moon. Rocco suits up in his astronaut gear.",
        };

        private static readonly string[] RoccoTips =
        {
            "Pick the lane that matches what you need: Fortune for coins, Relics for cards, Guard for shields.",
            "Every Push adds a segment to the Charge meter. At 5/5 your next Push is a Charged Push.",
            "A big moment is never more than 8 pushes away - the next-goal bar always shows the countdown.",
            "Spend coins on the cheapest glowing landmark first - each upgrade also levels you up.",
            "Relic cards fill album sets. Duplicates turn into Dust that crafts missing cards automatically.",
            "Shields block one incoming wrecks or raid. You can hold two - Guard helps top up.",
            "Raid and Wreck tokens let you choose one of three labeled Sparring rivals.",
            "If you get hit, a Revenge bonus adds 20% to your next raid on that rival for 12 hours.",
            "Daily quests refresh at midnight UTC and the weekly quest pays 25 pushes for big rewards.",
            "If you are in a hurry, tap SKIP after the chain starts - the result is already locked in.",
        };

        public static string CardName(int globalIndex)
        {
            if (globalIndex < 0 || globalIndex >= CardNames.Length) return "Relic Card";
            return CardNames[globalIndex];
        }

        public static string SetName(int setIndex)
        {
            if (setIndex < 0 || setIndex >= SetNames.Length) return "Relic Set " + (setIndex + 1);
            return SetNames[setIndex];
        }

        public static string WorldLore(int worldIndex)
        {
            if (worldIndex < 0 || worldIndex >= WorldLoreLines.Length) return string.Empty;
            return WorldLoreLines[worldIndex];
        }

        public static string RoccoTip(int index)
        {
            var i = ((index % RoccoTips.Length) + RoccoTips.Length) % RoccoTips.Length;
            return RoccoTips[i];
        }

        public static int TipCount => RoccoTips.Length;

        public static string ShopBadge(string skuId)
        {
            switch (skuId)
            {
                case "starter-pack": return "ONE TIME - BEST START";
                case "coins-4000": return "MOST COINS";
                case "pass-premium": return "30 TIERS + CARDS";
                case "rocco-skin": return "COSMETIC";
                case "kingdom-frame": return "COSMETIC";
                case "push-refill": return "PLAY MORE TODAY";
                default: return string.Empty;
            }
        }

        public static string RoccoLineForState(bool charged, bool noPushes, bool landmarkAffordable, bool questReady, bool hasToken)
        {
            if (hasToken) return "Raid token ready! Pick a Sparring rival - or push and I'll pick the highlighted one.";
            if (charged) return "The chain is glowing gold - push now for a Charged Push!";
            if (noPushes) return "Out of pushes. They recharge every 20 minutes, or check Quests for a boost.";
            if (questReady) return "A quest is ready to claim - tap QUESTS on the rail for your reward!";
            if (landmarkAffordable) return "You have enough coins for a landmark - tap a glowing building to upgrade it!";
            return string.Empty;
        }
    }
}
