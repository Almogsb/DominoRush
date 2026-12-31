using System;
using System.Collections.Generic;
using System.Globalization;
using DominoRush.Core.Config;
using DominoRush.Features.Tumble;

namespace DominoRush.Features.Guild
{
    public sealed class GuildAction
    {
        public bool ok;
        public string error;
        public int coins;
        public int cards;
        public int guildXp;
        public int chestLevel;
    }

    public sealed class GuildPreview
    {
        public const string PreviewLabel = "Guild Preview";

        private readonly TumbleConfig config;
        private string dayKey = string.Empty;
        private int requestsToday;
        private int giftsToday;
        private int guildXp;

        public string Label => PreviewLabel;
        public int GuildXp => guildXp;
        public int ChestLevel => config.guild.chestXpPerLevel > 0 ? guildXp / config.guild.chestXpPerLevel : 0;
        public bool CanRequest => requestsToday < 1;
        public bool CanGift => giftsToday < 1;

        public GuildPreview(TumbleConfig config, DateTime nowUtc)
        {
            this.config = config;
            EnsureDay(nowUtc);
        }

        public void EnsureDay(DateTime nowUtc)
        {
            var key = nowUtc.ToUniversalTime().ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            if (key == dayKey) return;
            dayKey = key;
            requestsToday = 0;
            giftsToday = 0;
        }

        public List<string> Roster()
        {
            var names = new List<string>();
            for (var i = 0; i < config.guild.size; i++) names.Add("Guild Pal " + (i + 1) + " [Preview]");
            return names;
        }

        public GuildAction RequestCard(DateTime nowUtc)
        {
            EnsureDay(nowUtc);
            if (requestsToday >= 1) return new GuildAction { ok = false, error = "AlreadyRequested" };
            requestsToday = 1;
            guildXp += config.guild.chestXpPerAction;
            return new GuildAction { ok = true, cards = config.guild.cardsPerRequest, guildXp = guildXp, chestLevel = ChestLevel };
        }

        public GuildAction GiftCoins(DateTime nowUtc)
        {
            EnsureDay(nowUtc);
            if (giftsToday >= 1) return new GuildAction { ok = false, error = "AlreadyGifted" };
            giftsToday = 1;
            guildXp += config.guild.chestXpPerAction;
            return new GuildAction { ok = true, coins = config.guild.requestCoins, guildXp = guildXp, chestLevel = ChestLevel };
        }

        public string QuickChat(int index)
        {
            var phrases = config.guild.quickChat;
            if (phrases == null || phrases.Length == 0) return string.Empty;
            return phrases[((index % phrases.Length) + phrases.Length) % phrases.Length];
        }

        public string Encode()
        {
            return dayKey + ";" + requestsToday.ToString(CultureInfo.InvariantCulture) + ";" + giftsToday.ToString(CultureInfo.InvariantCulture) + ";" + guildXp.ToString(CultureInfo.InvariantCulture);
        }

        public void Restore(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return;
            var parts = encoded.Split(';');
            if (parts.Length > 0) dayKey = parts[0];
            if (parts.Length > 1) int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestsToday);
            if (parts.Length > 2) int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out giftsToday);
            if (parts.Length > 3) int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out guildXp);
        }
    }
}
