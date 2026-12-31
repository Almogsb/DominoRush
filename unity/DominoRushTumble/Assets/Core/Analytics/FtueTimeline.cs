using System.Collections.Generic;

namespace DominoRush.Core.Analytics
{
    public sealed class FtueTimeline
    {
        private readonly Dictionary<string, float> firstTimes = new Dictionary<string, float>();
        public readonly List<string> CompletedOrder = new List<string>();

        public bool Has(string step)
        {
            return firstTimes.ContainsKey(step);
        }

        public bool Mark(string step, float timeSeconds)
        {
            if (firstTimes.ContainsKey(step)) return false;
            firstTimes[step] = timeSeconds;
            CompletedOrder.Add(step);
            return true;
        }

        public bool TryGet(string step, out float timeSeconds)
        {
            return firstTimes.TryGetValue(step, out timeSeconds);
        }

        public bool IsCoreLoopComplete => Has("first_push") && Has("first_upgrade") && Has("first_raid") && Has("first_relic");

        public void Reset()
        {
            firstTimes.Clear();
            CompletedOrder.Clear();
        }

        public string Summary()
        {
            var parts = new List<string>();
            foreach (var step in new[] { "first_push", "first_upgrade", "first_raid", "first_relic" })
            {
                float t;
                parts.Add(firstTimes.TryGetValue(step, out t) ? step + "=" + t.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s" : step + "=pending");
            }

            return string.Join(" ", parts);
        }
    }
}
