using System.Collections.Generic;
using System.Text;
using DominoRush.Core.Config;
using DominoRush.Features.Tumble;

namespace DominoRush.Features.Album
{
    public sealed class CardGrant
    {
        public bool ok;
        public string error;
        public int setId;
        public int cardIndex;
        public bool duplicate;
        public bool crafted;
        public bool setCompleted;
        public int completedSetId = -1;
        public int dustAfter;
        public int uniqueCards;
        public int coins;
    }

    public sealed class AlbumState
    {
        private readonly bool[] cards;
        private readonly int sets;
        private readonly int cardsPerSet;
        private int liveSets;
        private readonly int lastSet;

        public int Dust { get; private set; }
        public int UniqueCards { get; private set; }
        public int Duplicates { get; private set; }
        public int Crafted { get; private set; }
        public int TotalCards { get; private set; }
        public int LiveCards => liveSets * cardsPerSet;
        public int LiveSets => liveSets;
        public int CardsPerSet => cardsPerSet;
        public int Sets => sets;
        public int CompletedSetMask { get; private set; }
        public int CompletedSets
        {
            get
            {
                var count = 0;
                for (var i = 0; i < sets; i++)
                {
                    if ((CompletedSetMask & (1 << i)) != 0) count++;
                }

                return count;
            }
        }

        public AlbumState(TumbleConfig config)
        {
            sets = config.album.sets;
            cardsPerSet = config.album.cardsPerSet;
            liveSets = config.album.liveSets > 0 ? config.album.liveSets : sets;
            if (liveSets > sets) liveSets = sets;
            lastSet = liveSets;
            liveSets = System.Math.Min(2, lastSet); // one more opens with each world
            TotalCards = sets * cardsPerSet;
            cards = new bool[TotalCards];
        }

        // The first two sets are open from the start, and every new world opens its own.
        public void OpenFor(int world)
        {
            liveSets = System.Math.Min(lastSet, System.Math.Max(2, world + 1));
            UniqueCards = 0;
            for (var i = 0; i < LiveCards; i++) if (cards[i]) UniqueCards++;
        }

        public bool HasCard(int setId, int cardId)
        {
            if (setId < 0 || setId >= sets || cardId < 0 || cardId >= cardsPerSet) return false;
            return cards[setId * cardsPerSet + cardId];
        }

        public bool IsSetComplete(int setId)
        {
            if (setId < 0 || setId >= sets) return false;
            for (var c = 0; c < cardsPerSet; c++)
            {
                if (!cards[setId * cardsPerSet + c]) return false;
            }

            return true;
        }

        public CardGrant GrantCard(TumbleConfig config, SeededRng rng, int keepDust = 0)
        {
            var setIndex = liveSets - 1;
            for (var i = 0; i < liveSets; i++)
            {
                if (!IsSetComplete(i))
                {
                    setIndex = i;
                    break;
                }
            }

            var missing = new List<int>();
            for (var c = 0; c < cardsPerSet; c++)
            {
                var index = setIndex * cardsPerSet + c;
                if (!cards[index]) missing.Add(index);
            }

            var pick = -1;
            var granted = false;
            var coins = 0;
            if (missing.Count == 0)
            {
                // Every live card is owned, so the card pays coins; its dust goes into landmarks.
                pick = setIndex * cardsPerSet + rng.Range(0, cardsPerSet - 1);
                Duplicates++;
                coins = config.album.completeCardCoins;
                Dust += config.album.duplicateDust;
            }
            else
            {
                pick = missing[rng.Range(0, missing.Count - 1)];
                if (missing.Count == 1 || rng.NextDouble() < 0.65)
                {
                    cards[pick] = true;
                    UniqueCards++;
                    granted = true;
                }
                else
                {
                    var owned = new List<int>();
                    for (var c = 0; c < cardsPerSet; c++)
                    {
                        var index = setIndex * cardsPerSet + c;
                        if (cards[index]) owned.Add(index);
                    }

                    if (owned.Count > 0)
                    {
                        Duplicates++;
                        Dust += config.album.duplicateDust;
                    }
                    else
                    {
                        cards[pick] = true;
                        UniqueCards++;
                        granted = true;
                    }
                }
            }

            var crafted = false;
            while (Dust >= config.album.craftCostDust + keepDust)
            {
                var craftedIndex = FindFirstMissing();
                if (craftedIndex < 0) break;
                cards[craftedIndex] = true;
                UniqueCards++;
                Dust -= config.album.craftCostDust;
                Crafted++;
                crafted = true;
            }

            var setCompletedId = -1;
            var pickedSet = pick / cardsPerSet;
            if (IsSetComplete(pickedSet) && (CompletedSetMask & (1 << pickedSet)) == 0)
            {
                CompletedSetMask |= 1 << pickedSet;
                setCompletedId = pickedSet;
            }

            if (crafted)
            {
                for (var s = 0; s < liveSets; s++)
                {
                    if (IsSetComplete(s) && (CompletedSetMask & (1 << s)) == 0)
                    {
                        CompletedSetMask |= 1 << s;
                        setCompletedId = s;
                    }
                }
            }

            return new CardGrant
            {
                ok = true,
                setId = pick / cardsPerSet,
                cardIndex = pick % cardsPerSet,
                duplicate = !granted,
                crafted = crafted,
                setCompleted = setCompletedId >= 0,
                completedSetId = setCompletedId,
                dustAfter = Dust,
                uniqueCards = UniqueCards,
                coins = coins,
            };
        }

        public void SpendDust(int amount)
        {
            Dust -= amount;
        }

        public string ExportCardMask()
        {
            var builder = new StringBuilder(cards.Length);
            for (var i = 0; i < cards.Length; i++) builder.Append(cards[i] ? '1' : '0');
            return builder.ToString();
        }

        public void RestoreState(string mask, int dust, int duplicates, int crafted, int completedSetMask)
        {
            if (!string.IsNullOrEmpty(mask))
            {
                var unique = 0;
                for (var i = 0; i < cards.Length && i < mask.Length; i++)
                {
                    cards[i] = mask[i] == '1';
                    if (cards[i] && i < LiveCards) unique++; // older versions could craft cards of hidden sets
                }

                UniqueCards = unique;
            }

            Dust = dust;
            Duplicates = duplicates;
            Crafted = crafted;
            CompletedSetMask = completedSetMask;
        }

        private int FindFirstMissing()
        {
            for (var i = 0; i < LiveCards; i++)
            {
                if (!cards[i]) return i;
            }

            return -1;
        }
    }
}
