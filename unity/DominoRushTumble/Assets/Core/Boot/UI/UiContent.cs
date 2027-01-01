using System;

namespace DominoRush.Core.UI
{
    public static class UiContent
    {
        public static string TourLine(DominoRush.Core.State.PrototypeSession session, DominoRush.Core.Config.TumbleConfig config)
        {
            return "All " + config.worlds.Length + " worlds rebuilt! Tour " + (session.Kingdom.Tour + 1) + " begins, with bigger prizes.";
        }

        public static readonly string[] CardNames =
        {
            "Sunflower Badge", "Millstone", "Windmill Sail", "Golden Wheat", "Farm Bell",
            "Orchard Apple", "Cottage Key", "Town Crest", "Rocco's Compass",
            "Lighthouse Lens", "Saltwater Taffy", "Pier Lantern", "Carousel Pony", "Balloon Reel",
            "Harbor Bell", "Candy Cane", "Sugar Sail", "Rocco's Map",
            "Miner's Lamp", "Pickaxe", "Amethyst", "Prism", "Geode", "Mine Cart", "Glow Mushroom", "Cave Bat", "Rocco's Helmet",
            "Watering Can", "Bluebird Feather", "Rainbow", "Cloud Charm", "Sky Tulip", "Butterfly", "Marble Column", "Paper Kite", "Rocco's Spyglass",
            "Brass Gear", "Toy Block", "Wind-up Key", "Spinning Top", "Tin Robot", "Rubber Duck", "Train Engine", "Tin Drum", "Rocco's Hammer",
            "Paper Lantern", "Golden Moon", "Torii Charm", "Folding Fan", "Moon Cake", "Firework", "Koi", "Lucky Cat", "Star Rocket",
        };

        public static readonly string[] SetNames =
        {
            "Sunny Valley Relics",
            "Candy Harbor Relics",
            "Crystal Cavern Relics",
            "Sky Garden Relics",
            "Toy Factory Relics",
            "Moon Festival Relics",
        };

        private static readonly string[] WorldLoreLines =
        {
            "Sunny Valley - a sleepy farming valley where the dominoes still remember how to dance. Rebuild the farm, windmill and town gate to wake the valley, then follow the golden road to the harbor.",
            "Candy Harbor - a pastel port town of candy shops, carousels and lighthouse bells. Salt air, sugar clouds and bigger landmarks await.",
            "Crystal Cavern - a deep violet grotto of glowing spires, prisms and reflective pools. Rocco swaps to his miner helmet and lamp.",
            "Sky Garden - floating planters, white marble columns, waterfalls and sunflower canopies above the clouds. Explorer outfit, flower kit included.",
            "Toy Factory - steel gears, conveyor belts, toy blocks and brass pipes. Rocco rolls up in his builder hard hat and orange vest.",
            "Moon Festival - lantern-lit pagodas, red torii gates, star terraces and a golden moon. Rocco suits up in his astronaut gear.",
        };

        private static readonly string[] RoccoTips =
        {
            "Fortune is for coins, Relics for cards, Guard for shields.",
            "Every push hides new elements. Catch the same one in a row for more coins!",
            "Fill all five pips and your next push is a charged one!",
            "A big win is never more than 8 pushes away.",
            "Build the cheapest landmark first. Every upgrade levels you up.",
            "Duplicate cards become dust, and dust makes missing cards.",
            "Rivals may attack while you are away. A shield stops one and pays you.",
            "Every new puzzle star pays coins and gems.",
            "A hard strike on a rich rival can triple the coins.",
            "All four elements on Relics give an extra card, on Guard an extra shield.",
            "Every new world opens another set of relics.",
            "When you find a raid, you choose which rival to visit.",
            "Got hit? Raid them back within 12 hours for 20% more.",
            "New quests arrive every day at midnight UTC.",
            "In a hurry? Tap Skip. The result is already decided.",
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

        private static readonly string[] LeagueNames =
        {
            "Maple", "Biscuit", "Juniper", "Pepper", "Waffles", "Clover", "Captain Pip", "Marzipan", "Otis", "Tilly",
            "Baron Brick", "Noodle", "Hazel", "Figaro", "Poppy", "Bramble", "Granny Acorn", "Sprocket", "Willow", "Domino Dan",
            "Pickle", "Olive", "Rusty", "Cinnamon", "Teddy", "Ginger", "Mochi", "Fern", "Ziggy", "Truffle",
        };

        public static string LeagueName(int index)
        {
            return LeagueNames[index % LeagueNames.Length];
        }

        public static string StormName(int element)
        {
            return DominoRush.Features.Tumble.ElementCombo.Signs[element].ToUpperInvariant() + " STORM";
        }

        public static string RoccoLineForState(bool firstPush, bool charged, bool landmarkAffordable, bool questReady, bool hasToken)
        {
            if (firstPush) return "Tap PUSH, then tap again on every sign the light crosses!";
            if (hasToken) return "Raid ready! Tap here, or push and I'll raid for you.";
            if (charged) return "Fully charged! This push is a big one.";
            if (landmarkAffordable) return "You can build! Tap the gold price tag.";
            if (questReady) return "A reward is waiting! Tap Quests to collect.";
            return string.Empty;
        }
    }
}
