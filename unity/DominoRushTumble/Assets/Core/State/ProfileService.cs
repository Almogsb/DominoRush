using System;

namespace DominoRush.Core.State
{
    public static class ProfileService
    {
        public static void ApplyRegen(int capacity, int regenMinutes, ref int pushes, ref DateTime lastRefillUtc, DateTime nowUtc)
        {
            if (capacity <= 0 || regenMinutes <= 0) return;
            if (pushes >= capacity)
            {
                lastRefillUtc = nowUtc; // rewards may hold more than the capacity; the timer never takes them away
                return;
            }

            if (lastRefillUtc == default(DateTime) || lastRefillUtc > nowUtc)
            {
                lastRefillUtc = nowUtc;
                return;
            }

            var elapsedMinutes = (nowUtc - lastRefillUtc).TotalMinutes;
            var gained = (int)Math.Floor(elapsedMinutes / regenMinutes);
            if (gained <= 0) return;
            var room = capacity - pushes;
            var applied = Math.Min(gained, room);
            pushes += applied;
            lastRefillUtc = lastRefillUtc.AddMinutes((double)applied * regenMinutes);
            if (pushes >= capacity)
            {
                pushes = capacity;
                lastRefillUtc = nowUtc;
            }
        }

        public static int SecondsToNextPush(int pushes, int capacity, int regenMinutes, DateTime lastRefillUtc, DateTime nowUtc)
        {
            if (pushes >= capacity) return 0;
            if (lastRefillUtc == default(DateTime) || lastRefillUtc > nowUtc) return regenMinutes * 60;
            var elapsed = (nowUtc - lastRefillUtc).TotalSeconds;
            var period = regenMinutes * 60.0;
            var remaining = period - (elapsed % period);
            if (remaining < 0) remaining = 0;
            return (int)Math.Ceiling(remaining);
        }

        public static bool TryDailyGift(int giftPushes, int minHours, ref int pushes, int capacity, ref DateTime lastGiftUtc, DateTime nowUtc)
        {
            if (giftPushes <= 0 || minHours <= 0 || pushes >= capacity) return false;
            if (lastGiftUtc != default(DateTime) && nowUtc - lastGiftUtc < TimeSpan.FromHours(minHours)) return false;
            pushes = Math.Min(capacity, pushes + giftPushes);
            lastGiftUtc = nowUtc;
            return true;
        }

        public static string FormatTimer(int seconds)
        {
            if (seconds < 0) seconds = 0;
            var minutes = seconds / 60;
            var rest = seconds % 60;
            return minutes.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + ":" + rest.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
