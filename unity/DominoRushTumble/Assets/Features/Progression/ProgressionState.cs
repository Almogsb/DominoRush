using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DominoRush.Core.Config;
using DominoRush.Features.Tumble;

namespace DominoRush.Features.Progression
{
    public sealed class QuestClaim
    {
        public bool ok;
        public string error;
        public int coins;
        public int cards;
        public int shields;
        public int pushes;
        public int gems;
        public bool doubled;
    }

    public sealed class QuestSlot
    {
        public int slot;
        public string id;
        public string metric;
        public int target;
        public int progress;
        public int coins;
        public int cards;
        public int shields;
        public int pushes;
        public int gems;
        public bool claimed;
        public bool ready => progress >= target && !claimed;
    }

    public sealed class QuestBoard
    {
        private readonly TumbleConfig config;
        private readonly string[] metricNames = { "pushes", "upgrades", "raidsOrWrecks", "chargedPushes", "bigMoments", "buildWins" };
        private readonly int[] counters = new int[6];
        private readonly List<QuestDef> slots = new List<QuestDef>();
        private readonly bool[] claimed = new bool[8];
        private string dayKey = string.Empty;
        private string weekKey = string.Empty;
        private int weeklyProgress;
        private bool weeklyClaimed;
        private bool doubleNextDailyQuest;

        // Finished but not collected when their day or week ended. The session pays them.
        public readonly List<QuestSlot> Unpaid = new List<QuestSlot>();

        public string DayKey => dayKey;
        public string WeekKey => weekKey;
        public bool DoubleNextDailyQuest => doubleNextDailyQuest;

        public QuestBoard(TumbleConfig config, DateTime nowUtc)
        {
            this.config = config;
            EnsurePeriod(nowUtc);
        }

        public void EnsurePeriod(DateTime nowUtc)
        {
            var utc = nowUtc.ToUniversalTime();
            var newDay = utc.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            var newWeek = IsoWeekKey(utc);
            if (newDay != dayKey)
            {
                foreach (var slot in DailySlots()) if (slot.ready) Unpaid.Add(slot);
                dayKey = newDay;
                Array.Clear(counters, 0, counters.Length);
                Array.Clear(claimed, 0, claimed.Length);
                doubleNextDailyQuest = false;
                RollDailySlots(utc);
            }

            if (newWeek != weekKey)
            {
                var weekly = WeeklySlot();
                if (weekly != null && weekly.ready) Unpaid.Add(weekly);
                weekKey = newWeek;
                weeklyProgress = 0;
                weeklyClaimed = false;
            }
        }

        private void RollDailySlots(DateTime utc)
        {
            slots.Clear();
            var pool = config.quests.dailyPool ?? new QuestDef[0];
            if (pool.Length == 0) return;
            var offset = (int)((long)utc.Year * 372L + utc.DayOfYear) % pool.Length;
            for (var i = 0; i < config.quests.dailySlots && i < pool.Length; i++)
            {
                slots.Add(pool[(offset + i) % pool.Length]);
            }
        }

        public void Record(string metric, int amount = 1)
        {
            var index = Array.IndexOf(metricNames, metric);
            if (index < 0 || amount <= 0) return;
            counters[index] += amount;
            if (metric == "pushes") weeklyProgress += amount;
        }

        public List<QuestSlot> DailySlots()
        {
            var list = new List<QuestSlot>();
            for (var i = 0; i < slots.Count; i++)
            {
                var def = slots[i];
                var index = Array.IndexOf(metricNames, def.metric);
                var progress = index >= 0 ? Math.Min(def.target, counters[index]) : 0;
                list.Add(new QuestSlot
                {
                    slot = i,
                    id = def.id,
                    metric = def.metric,
                    target = def.target,
                    progress = progress,
                    coins = def.coins,
                    cards = def.card,
                    shields = def.shield,
                    pushes = def.push,
                    gems = def.gem,
                    claimed = i < claimed.Length && claimed[i],
                });
            }

            return list;
        }

        public QuestSlot WeeklySlot()
        {
            var weekly = config.quests.weekly != null && config.quests.weekly.Length > 0 ? config.quests.weekly[0] : null;
            if (weekly == null) return null;
            return new QuestSlot
            {
                id = weekly.id,
                metric = weekly.metric,
                target = weekly.target,
                progress = Math.Min(weekly.target, weeklyProgress),
                coins = weekly.coins,
                cards = weekly.card,
                shields = weekly.shield,
                pushes = weekly.push,
                gems = weekly.gem,
                claimed = weeklyClaimed,
            };
        }

        public QuestClaim ClaimDaily(int slot, DateTime nowUtc)
        {
            EnsurePeriod(nowUtc);
            if (slot < 0 || slot >= slots.Count) return new QuestClaim { ok = false, error = "UnknownQuest" };
            if (claimed[slot]) return new QuestClaim { ok = false, error = "AlreadyClaimed" };
            var def = slots[slot];
            var defSlot = DailySlots()[slot];
            if (defSlot.progress < def.target) return new QuestClaim { ok = false, error = "NotReady" };
            claimed[slot] = true;
            var doubled = doubleNextDailyQuest;
            doubleNextDailyQuest = false;
            return new QuestClaim
            {
                ok = true,
                coins = def.coins * (doubled ? 2 : 1),
                cards = def.card,
                shields = def.shield,
                pushes = def.push,
                gems = def.gem,
                doubled = doubled,
            };
        }

        public QuestClaim ClaimWeekly(DateTime nowUtc)
        {
            EnsurePeriod(nowUtc);
            var weekly = config.quests.weekly[0];
            if (weeklyClaimed) return new QuestClaim { ok = false, error = "AlreadyClaimed" };
            if (weeklyProgress < weekly.target) return new QuestClaim { ok = false, error = "NotReady" };
            weeklyClaimed = true;
            return new QuestClaim { ok = true, coins = weekly.coins, cards = weekly.card, shields = weekly.shield, pushes = weekly.push, gems = weekly.gem };
        }

        public void EnableQuestDouble()
        {
            doubleNextDailyQuest = true;
        }

        public string Encode()
        {
            var ids = new List<string>();
            foreach (var def in slots) ids.Add(def == null ? string.Empty : def.id);
            var mask = 0;
            for (var i = 0; i < claimed.Length; i++) if (claimed[i]) mask |= 1 << i;
            return dayKey + ";" + weekKey + ";" + string.Join(",", ids.ToArray()) + ";" + mask + ";" +
                   string.Join(",", Array.ConvertAll(counters, c => c.ToString(CultureInfo.InvariantCulture))) + ";" +
                   weeklyProgress.ToString(CultureInfo.InvariantCulture) + ";" + (weeklyClaimed ? "1" : "0") + ";" +
                   (doubleNextDailyQuest ? "1" : "0");
        }

        public void Restore(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return;
            var parts = encoded.Split(';');
            if (parts.Length < 8) return;
            dayKey = parts[0];
            weekKey = parts[1];
            slots.Clear();
            var pool = config.quests.dailyPool ?? new QuestDef[0];
            foreach (var id in parts[2].Split(','))
            {
                foreach (var def in pool)
                {
                    if (def != null && def.id == id) slots.Add(def);
                }
            }

            int mask;
            if (int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out mask))
            {
                for (var i = 0; i < claimed.Length; i++) claimed[i] = (mask & (1 << i)) != 0;
            }

            var values = parts[4].Split(',');
            for (var i = 0; i < counters.Length && i < values.Length; i++)
            {
                int value;
                if (int.TryParse(values[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) counters[i] = value;
            }

            int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out weeklyProgress);
            weeklyClaimed = parts[6] == "1";
            doubleNextDailyQuest = parts[7] == "1";
            if (slots.Count < Math.Min(config.quests.dailySlots, pool.Length)) dayKey = string.Empty; // saved by a version with other quests: roll again
        }

        public static string IsoWeekKey(DateTime utc)
        {
            var day = utc.Date;
            var dayOfWeek = (int)day.DayOfWeek;
            if (dayOfWeek == 0) dayOfWeek = 7;
            var thursday = day.AddDays(4 - dayOfWeek);
            var year = thursday.Year;
            var firstThursday = new DateTime(year, 1, 1);
            while ((int)firstThursday.DayOfWeek != 4) firstThursday = firstThursday.AddDays(1);
            var week = 1 + (int)Math.Floor((thursday - firstThursday).TotalDays / 7.0);
            return year.ToString("0000", CultureInfo.InvariantCulture) + "-W" + week.ToString("00", CultureInfo.InvariantCulture);
        }
    }

    public sealed class StreakClaim
    {
        public bool ok;
        public string error;
        public int day;
        public int coins;
        public int push;
        public int card;
        public int shield;
        public int gems;
    }

    public sealed class StreakBoard
    {
        private readonly TumbleConfig config;
        private int nextDay = 1;
        private DateTime lastClaimUtc = default(DateTime);

        public int NextDay => nextDay;
        public DateTime LastClaimUtc => lastClaimUtc;

        public StreakBoard(TumbleConfig config)
        {
            this.config = config;
        }

        public bool CanClaim(DateTime nowUtc)
        {
            if (lastClaimUtc == default(DateTime)) return true;
            var utc = nowUtc.ToUniversalTime();
            if (utc.Date == lastClaimUtc.Date) return false;
            return utc - lastClaimUtc >= TimeSpan.FromHours(config.streaks.minHoursBetween);
        }

        // A claim dated in the future would lock the chest until that day comes.
        public void ClockSetBack(DateTime nowUtc)
        {
            var utc = nowUtc.ToUniversalTime();
            if (lastClaimUtc > utc) lastClaimUtc = utc;
        }

        public StreakClaim TryClaim(DateTime nowUtc)
        {
            if (!CanClaim(nowUtc)) return new StreakClaim { ok = false, error = "NotReady" };
            var utc = nowUtc.ToUniversalTime();
            if (lastClaimUtc != default(DateTime))
            {
                var missed = (utc.Date - lastClaimUtc.Date).Days - 1;
                if (missed > 0)
                {
                    nextDay = Math.Max(1, nextDay - missed * config.streaks.missFallbackDays);
                }
            }

            var dayIndex = Math.Max(1, Math.Min(config.streaks.days.Length, nextDay)) - 1;
            var def = config.streaks.days[dayIndex];
            lastClaimUtc = utc;
            nextDay = nextDay >= config.streaks.days.Length ? 1 : nextDay + 1;
            return new StreakClaim { ok = true, day = def.day, coins = def.coins, push = def.push, card = def.card, shield = def.shield, gems = def.gem };
        }

        public string Encode()
        {
            return nextDay.ToString(CultureInfo.InvariantCulture) + ";" + (lastClaimUtc == default(DateTime) ? "0" : lastClaimUtc.Ticks.ToString(CultureInfo.InvariantCulture));
        }

        public void Restore(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return;
            var parts = encoded.Split(';');
            int value;
            if (parts.Length > 0 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) nextDay = Math.Max(1, Math.Min(7, value));
            long ticks;
            if (parts.Length > 1 && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks) && ticks > 0)
            {
                lastClaimUtc = new DateTime(ticks, DateTimeKind.Utc);
            }
        }
    }

    public sealed class EventClaim
    {
        public bool ok;
        public string error;
        public int coins;
        public int cards;
        public int shields;
    }

    public sealed class EventSlot
    {
        public int index;
        public string id;
        public string name;
        public bool active;
        public bool enabled;
        public DateTime startsUtc;
        public DateTime endsUtc;
        public int points;
        public int[] milestones;
        public bool[] claimed;
        public int SecondsRemaining(DateTime nowUtc)
        {
            if (!active) return Math.Max(0, (int)(startsUtc - nowUtc.ToUniversalTime()).TotalSeconds);
            return Math.Max(0, (int)(endsUtc - nowUtc.ToUniversalTime()).TotalSeconds);
        }
    }

    public sealed class EventBoard
    {
        private readonly TumbleConfig config;
        private readonly int[] points;
        private readonly int[] claimedMask;
        private readonly long[] windowStartTicks;

        // Milestones reached but not collected when the event ended. The session pays them.
        public readonly List<EventClaim> Unpaid = new List<EventClaim>();

        public EventBoard(TumbleConfig config, DateTime nowUtc)
        {
            this.config = config;
            var count = config.events == null ? 0 : config.events.Length;
            points = new int[count];
            claimedMask = new int[count];
            windowStartTicks = new long[count];
            Refresh(nowUtc);
        }

        public void Refresh(DateTime nowUtc)
        {
            if (config.events == null) return;
            var utc = nowUtc.ToUniversalTime();
            for (var i = 0; i < config.events.Length; i++)
            {
                var def = config.events[i];
                if (def == null) continue;
                DateTime starts;
                DateTime ends;
                Window(def, utc, out starts, out ends);
                var ticks = Math.Max(0, starts.Ticks);
                if (windowStartTicks[i] != ticks)
                {
                    for (var m = 0; def.milestones != null && m < def.milestones.Length; m++) if (points[i] >= def.milestones[m] && (claimedMask[i] & (1 << m)) == 0) Unpaid.Add(Reward(def, m));
                    windowStartTicks[i] = ticks;
                    points[i] = 0;
                    claimedMask[i] = 0;
                }
            }
        }

        private static void Window(EventDef def, DateTime utc, out DateTime starts, out DateTime ends)
        {
            starts = default(DateTime);
            ends = default(DateTime);
            if (!def.enabled) return;
            if (def.kind == "weekend")
            {
                var any = false;
                if (def.weekendDays != null)
                {
                    foreach (var d in def.weekendDays) if (d == (int)utc.DayOfWeek) any = true;
                }

                if (!any) return;
                var dayStart = utc.Date;
                starts = utc.DayOfWeek == DayOfWeek.Saturday ? dayStart : dayStart.AddDays(-1);
                ends = starts.AddHours(def.durationHours);
                return;
            }

            var epoch = ParseEpoch(def.epochUtc);
            var duration = TimeSpan.FromHours(def.durationHours);
            var cycle = TimeSpan.FromHours(def.durationHours + Math.Max(0, def.cooldownHours));
            if (cycle <= TimeSpan.Zero) return;
            if (utc < epoch) return;
            var index = (long)Math.Floor((utc - epoch).TotalSeconds / cycle.TotalSeconds);
            var cycleStart = epoch.AddSeconds(index * cycle.TotalSeconds);
            var windowEnd = cycleStart + duration;
            if (utc >= windowEnd) return;
            starts = cycleStart;
            ends = windowEnd;
        }

        internal static DateTime ParseEpoch(string text)
        {
            DateTime parsed;
            if (!string.IsNullOrEmpty(text) && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
            {
                return parsed.ToUniversalTime();
            }

            return new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);
        }

        public EventSlot ActiveSlot(DateTime nowUtc)
        {
            Refresh(nowUtc);
            var slots = Slots(nowUtc);
            foreach (var slot in slots) if (slot.active) return slot;
            return null;
        }

        public List<EventSlot> Slots(DateTime nowUtc)
        {
            Refresh(nowUtc);
            var list = new List<EventSlot>();
            if (config.events == null) return list;
            var utc = nowUtc.ToUniversalTime();
            for (var i = 0; i < config.events.Length; i++)
            {
                var def = config.events[i];
                DateTime starts;
                DateTime ends;
                Window(def, utc, out starts, out ends);
                var active = def.enabled && starts != default(DateTime) && utc >= starts && utc < ends;
                var slot = new EventSlot
                {
                    index = i,
                    id = def.id,
                    name = def.name,
                    enabled = def.enabled,
                    active = active,
                    startsUtc = starts,
                    endsUtc = ends,
                    points = points[i],
                    milestones = def.milestones,
                    claimed = new bool[def.milestones == null ? 0 : def.milestones.Length],
                };
                if (slot.claimed != null)
                {
                    for (var m = 0; m < slot.claimed.Length; m++) slot.claimed[m] = (claimedMask[i] & (1 << m)) != 0;
                }

                list.Add(slot);
            }

            return list;
        }

        public void RecordPush(TumbleResult result, DateTime nowUtc)
        {
            if (result == null || config.events == null) return;
            Refresh(nowUtc);
            for (var i = 0; i < config.events.Length; i++)
            {
                var def = config.events[i];
                var slot = Slots(nowUtc)[i];
                if (!slot.active) continue;
                var gain = def.pointsPerPush;
                if (result.bigMoment) gain += def.pointsPerBigMoment;
                if (result.outcome == TumbleOutcomes.Raid || result.outcome == TumbleOutcomes.Wreck) gain += def.pointsPerRaidOrWreck;
                if (result.charged) gain += def.pointsPerChargedPush;
                points[i] += gain;
            }
        }

        public EventClaim Claim(int eventIndex, int milestoneIndex, DateTime nowUtc)
        {
            var slots = Slots(nowUtc);
            if (eventIndex < 0 || eventIndex >= slots.Count) return new EventClaim { ok = false, error = "UnknownEvent" };
            var slot = slots[eventIndex];
            var def = config.events[eventIndex];
            if (!slot.enabled) return new EventClaim { ok = false, error = "EventDisabled" };
            if (!slot.active) return new EventClaim { ok = false, error = "EventInactive" };
            if (milestoneIndex < 0 || milestoneIndex >= slot.milestones.Length) return new EventClaim { ok = false, error = "UnknownMilestone" };
            if ((claimedMask[eventIndex] & (1 << milestoneIndex)) != 0) return new EventClaim { ok = false, error = "AlreadyClaimed" };
            if (points[eventIndex] < slot.milestones[milestoneIndex]) return new EventClaim { ok = false, error = "NotReady" };
            claimedMask[eventIndex] |= 1 << milestoneIndex;
            return Reward(def, milestoneIndex);
        }

        private static EventClaim Reward(EventDef def, int milestone)
        {
            return new EventClaim { ok = true, coins = def.milestoneCoins[milestone], cards = def.milestoneCards[milestone], shields = def.milestoneShields[milestone] };
        }

        public bool VaultRaidDoubles(DateTime nowUtc, int raidsToday)
        {
            // Any running weekend event counts: Tumble Rush can be active at the same time.
            foreach (var slot in Slots(nowUtc))
            {
                var def = config.events[slot.index];
                if (slot.active && def.kind == "weekend" && raidsToday < def.doubleStealFirstRaids) return true;
            }

            return false;
        }

        public string Encode()
        {
            var parts = new List<string>();
            for (var i = 0; i < points.Length; i++)
            {
                parts.Add(points[i].ToString(CultureInfo.InvariantCulture) + "," + claimedMask[i].ToString(CultureInfo.InvariantCulture) + "," + windowStartTicks[i].ToString(CultureInfo.InvariantCulture));
            }

            return string.Join("|", parts.ToArray());
        }

        public void Restore(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return;
            var parts = encoded.Split('|');
            for (var i = 0; i < parts.Length && i < points.Length; i++)
            {
                var fields = parts[i].Split(',');
                int pointValue, maskValue;
                long ticks;
                if (fields.Length >= 3 &&
                    int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out pointValue) &&
                    int.TryParse(fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out maskValue) &&
                    long.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks))
                {
                    points[i] = pointValue;
                    claimedMask[i] = maskValue;
                    windowStartTicks[i] = ticks;
                }
            }
        }
    }

    public sealed class PassClaim
    {
        public bool ok;
        public string error;
        public int tier;
        public int coins;
        public int cards;
        public int gems;
        public bool premium;
    }

    public sealed class PassBoard
    {
        private readonly TumbleConfig config;
        private int xp;
        private int freeMask;
        private int premiumMask;
        private bool premiumUnlocked;
        private int season = -1; // -1: a save from before seasons existed

        public int Season => season;
        public int Xp => xp;
        public bool PremiumUnlocked => premiumUnlocked;
        public int Tier => Math.Max(0, Math.Min(config.pass.tiers, xp / config.pass.xpPerTier));

        public PassBoard(TumbleConfig config)
        {
            this.config = config;
        }

        private int SeasonAt(DateTime nowUtc)
        {
            var days = (nowUtc.ToUniversalTime() - EventBoard.ParseEpoch(config.pass.epochUtc)).TotalDays;
            return Math.Max(0, (int)Math.Floor(days / config.pass.seasonDays));
        }

        public DateTime SeasonEndsUtc(DateTime nowUtc)
        {
            return EventBoard.ParseEpoch(config.pass.epochUtc).AddDays((SeasonAt(nowUtc) + 1) * config.pass.seasonDays);
        }

        // True when a newer season has begun; an older save joins the running season with its progress.
        public bool SeasonEnded(DateTime nowUtc)
        {
            var current = SeasonAt(nowUtc);
            if (season < 0 || season > current) season = current; // or the device clock was set back
            return current > season;
        }

        public void StartSeason(DateTime nowUtc)
        {
            season = SeasonAt(nowUtc);
            xp = 0;
            freeMask = 0;
            premiumMask = 0;
        }

        public int FreeGems(int tier)
        {
            return tier % config.pass.freeEveryTiers == 0 ? config.pass.freeMilestoneGems : 0;
        }

        public void AddXp(int amount)
        {
            if (amount <= 0) return;
            xp += amount;
            var max = config.pass.tiers * config.pass.xpPerTier;
            if (xp > max) xp = max;
        }

        public void UnlockPremium()
        {
            premiumUnlocked = true;
        }

        public int FreeCoins(int tier)
        {
            return config.pass.freeTierCoins + Math.Max(0, tier - 1) * config.pass.freeTierCoinsStep;
        }

        public int PremiumCoins(int tier)
        {
            return config.pass.premiumTierCoins + Math.Max(0, tier - 1) * config.pass.premiumTierCoinsStep;
        }

        public bool IsFreeClaimed(int tier)
        {
            return tier >= 1 && (freeMask & (1 << (tier - 1))) != 0;
        }

        public bool IsPremiumClaimed(int tier)
        {
            return tier >= 1 && (premiumMask & (1 << (tier - 1))) != 0;
        }

        public int DailyReadyCount()
        {
            var ready = 0;
            for (var t = 1; t <= Tier; t++)
            {
                if (!IsFreeClaimed(t)) ready++;
                if (premiumUnlocked && !IsPremiumClaimed(t)) ready++;
            }

            return ready;
        }

        public PassClaim Claim(int tier, bool premium)
        {
            if (tier < 1 || tier > config.pass.tiers) return new PassClaim { ok = false, error = "UnknownTier" };
            if (tier > Tier) return new PassClaim { ok = false, error = "NotReady" };
            if (premium)
            {
                if (!premiumUnlocked) return new PassClaim { ok = false, error = "PremiumLocked" };
                if (IsPremiumClaimed(tier)) return new PassClaim { ok = false, error = "AlreadyClaimed" };
                premiumMask |= 1 << (tier - 1);
                var cards = tier % config.pass.premiumEveryTiers == 0 ? config.pass.premiumMilestoneCards : 0;
                return new PassClaim { ok = true, tier = tier, premium = true, coins = PremiumCoins(tier), cards = cards };
            }

            if (IsFreeClaimed(tier)) return new PassClaim { ok = false, error = "AlreadyClaimed" };
            freeMask |= 1 << (tier - 1);
            return new PassClaim { ok = true, tier = tier, coins = FreeCoins(tier), gems = FreeGems(tier) };
        }

        public string Encode()
        {
            return xp.ToString(CultureInfo.InvariantCulture) + ";" + freeMask.ToString(CultureInfo.InvariantCulture) + ";" +
                   premiumMask.ToString(CultureInfo.InvariantCulture) + ";" + (premiumUnlocked ? "1" : "0") + ";" + season.ToString(CultureInfo.InvariantCulture);
        }

        public void Restore(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return;
            var parts = encoded.Split(';');
            int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out xp);
            if (parts.Length > 1) int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out freeMask);
            if (parts.Length > 2) int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out premiumMask);
            premiumUnlocked = parts.Length > 3 && parts[3] == "1";
            if (parts.Length <= 4 || !int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out season)) season = -1;
        }
    }

    public sealed class LeagueClaim
    {
        public bool ok;
        public string error;
        public int rank;
        public int tier;
        public int coins;
    }

    public sealed class LeagueBoard
    {
        private readonly TumbleConfig config;
        private string weekKey = string.Empty;
        private int crowns;
        public int Unpaid; // coins of a prize that was still waiting when the next week ended
        private int pendingRank; // final rank of the last finished week; 0 = nothing to claim
        private double weekShare; // how much of the week has passed: the other players earn crowns over time too

        public int Crowns => crowns;
        public string WeekKey => weekKey;
        public int PendingRank => pendingRank;
        public bool RewardReady => pendingRank > 0;

        public LeagueBoard(TumbleConfig config, DateTime nowUtc)
        {
            this.config = config;
            EnsureWeek(nowUtc);
        }

        public void EnsureWeek(DateTime nowUtc)
        {
            var utc = nowUtc.ToUniversalTime();
            var key = QuestBoard.IsoWeekKey(utc);
            if (key != weekKey)
            {
                // The reward belongs to the finished week, and only to a player who took part in it.
                if (crowns > 0)
                {
                    if (pendingRank > 0) Unpaid += config.league.tierCoins[TierIndex(pendingRank)];
                    weekShare = 1;
                    pendingRank = Rank;
                }

                weekKey = key;
                crowns = 0;
            }

            weekShare = ((((int)utc.DayOfWeek + 6) % 7) + utc.TimeOfDay.TotalDays) / 7.0;
        }

        public DateTime WeekEndsUtc(DateTime nowUtc)
        {
            var utc = nowUtc.ToUniversalTime();
            return utc.Date.AddDays(7 - (((int)utc.DayOfWeek + 6) % 7));
        }

        public void AddCrowns(int amount, DateTime nowUtc)
        {
            if (amount <= 0) return;
            EnsureWeek(nowUtc);
            crowns += amount;
        }

        public int Rank
        {
            get
            {
                var ahead = 0;
                foreach (var other in Others()) if (other.crowns > crowns) ahead++;
                return ahead + 1;
            }
        }

        // The computer players of this week with the crowns they have so far, best first.
        public List<(int index, int crowns)> Others()
        {
            var others = new List<(int index, int crowns)>();
            for (var i = 0; i < config.league.size - 1; i++) others.Add((i, (int)(BotCrowns(weekKey, i) * weekShare)));
            others.Sort((a, b) => a.crowns != b.crowns ? b.crowns.CompareTo(a.crowns) : a.index.CompareTo(b.index));
            return others;
        }

        private static int BotCrowns(string week, int index)
        {
            var text = TumbleRunService.Fnv1aHex(week + ":" + index.ToString(CultureInfo.InvariantCulture));
            ulong value;
            if (!ulong.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)) return 0;
            return (int)(value % 900UL);
        }

        public int TierIndex(int rank)
        {
            for (var i = 0; i < config.league.tierMaxRanks.Length; i++)
            {
                if (rank <= config.league.tierMaxRanks[i]) return i;
            }

            return config.league.tierMaxRanks.Length - 1;
        }

        public LeagueClaim Claim(DateTime nowUtc)
        {
            EnsureWeek(nowUtc);
            if (!RewardReady) return new LeagueClaim { ok = false, error = "NotReady" };
            var rank = pendingRank;
            pendingRank = 0;
            var tier = TierIndex(rank);
            return new LeagueClaim { ok = true, rank = rank, tier = tier, coins = config.league.tierCoins[tier] };
        }

        public string Encode()
        {
            return weekKey + ";" + crowns.ToString(CultureInfo.InvariantCulture) + ";;" + pendingRank.ToString(CultureInfo.InvariantCulture);
        }

        public void Restore(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return;
            var parts = encoded.Split(';');
            if (parts.Length > 0) weekKey = parts[0];
            if (parts.Length > 1) int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out crowns);
            pendingRank = 0; // field 2 was the claimed week in older saves, when a reward could be taken before the week was over
            if (parts.Length > 3) int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out pendingRank);
        }
    }
}
