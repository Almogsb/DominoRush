using System;
using System.Collections.Generic;
using System.Text;
using DominoRush.Core.Config;

namespace DominoRush.Features.Progression
{
    public sealed class AchievementView
    {
        public string id;
        public string name;
        public string description;
        public string metric;
        public int target;
        public int progress;
        public int coins;
        public int cards;
        public int shields;
        public int pushes;
        public bool claimed;
        public bool ready => progress >= target && !claimed;
    }

    public sealed class AchievementClaim
    {
        public bool ok;
        public string error;
        public string id;
        public string name;
        public int coins;
        public int cards;
        public int shields;
        public int pushes;
    }

    public sealed class AchievementBoard
    {
        private readonly HashSet<string> claimed = new HashSet<string>();

        public int ClaimedCount => claimed.Count;

        public bool IsClaimed(string id)
        {
            return !string.IsNullOrEmpty(id) && claimed.Contains(id);
        }

        public void MarkClaimed(string id)
        {
            if (!string.IsNullOrEmpty(id)) claimed.Add(id);
        }

        public int ReadyCount(TumbleConfig config, Func<AchievementDef, int> progressOf)
        {
            var ready = 0;
            if (config.achievements == null) return 0;
            foreach (var def in config.achievements)
            {
                if (def == null || IsClaimed(def.id)) continue;
                if (progressOf(def) >= def.target) ready++;
            }

            return ready;
        }

        public string Encode()
        {
            var ids = new List<string>(claimed);
            ids.Sort(StringComparer.Ordinal);
            return string.Join(",", ids.ToArray());
        }

        public void Restore(string encoded)
        {
            claimed.Clear();
            if (string.IsNullOrEmpty(encoded)) return;
            foreach (var id in encoded.Split(','))
            {
                if (!string.IsNullOrEmpty(id)) claimed.Add(id);
            }
        }
    }
}
