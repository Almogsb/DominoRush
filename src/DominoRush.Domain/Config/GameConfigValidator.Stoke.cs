namespace DominoRush.Domain;

public static partial class GameConfigValidator
{
    static partial void ValidateStoke(GameConfig config, Action<string, string> add)
    {
        var stoke = config.Stoke;
        var blueprints = config.Blueprints;
        if (stoke is null && blueprints is null)
        {
            return;
        }

        if (stoke is null || blueprints is null)
        {
            add("stoke", "Stoke and Blueprints must be configured together or both omitted.");
            return;
        }

        if (stoke.BarMilliseconds is < 500 or > 10_000)
        {
            add("stoke.barMilliseconds", "must be between 500 and 10000.");
        }

        if (stoke.PerfectPercent < 1 || stoke.GreatPercent < 0 || stoke.GoodPercent < 0
            || stoke.PerfectPercent + stoke.GreatPercent + stoke.GoodPercent > 100)
        {
            add("stoke.perfectPercent", "zone widths must be non-negative and sum to at most 100.");
        }

        if (stoke.SparkCost < 0)
        {
            add("stoke.sparkCost", "must not be negative.");
        }

        if (stoke.StartingSparks is < 0 or > 10 || stoke.MaxSparks is < 0 or > 50 || stoke.StartingSparks > stoke.MaxSparks)
        {
            add("stoke.startingSparks", "must be 0-10 and not above maxSparks (0-50).");
        }

        if (stoke.SessionTimeoutMilliseconds is < 1_000 or > 15_000)
        {
            add("stoke.sessionTimeoutMilliseconds", "must be between 1000 and 15000.");
        }

        if (stoke.MaxHeat is < 0 or > 10)
        {
            add("stoke.maxHeat", "must be between 0 and 10.");
        }

        if (stoke.HeatPayoutBasisPoints.Count != stoke.MaxHeat + 1)
        {
            add("stoke.heatPayoutBasisPoints", "must hold one payout per heat level, from 0 to maxHeat.");
        }

        for (int i = 0; i < stoke.HeatPayoutBasisPoints.Count; i++)
        {
            int value = stoke.HeatPayoutBasisPoints[i];
            if (value is < 0 or > 100_000)
            {
                add($"stoke.heatPayoutBasisPoints[{i}]", "must be between 0 and 100000 basis points.");
            }

            if (i > 0 && value < stoke.HeatPayoutBasisPoints[i - 1])
            {
                add($"stoke.heatPayoutBasisPoints[{i}]", "must not decrease as heat rises.");
            }
        }

        var grants = stoke.Grants;
        if (grants.PerfectStones is < 0 or > 4 || grants.GreatStones is < 0 or > 4 || grants.GoodStones is < 0 or > 4)
        {
            add("stoke.grants", "stone grants must be between 0 and 4.");
        }

        if (grants.PerfectHeat is < 0 or > 1 || grants.GreatHeat is < 0 or > 1)
        {
            add("stoke.grants", "heat grants must be 0 or 1.");
        }

        if (grants.PerfectSparkRefund is < 0 || grants.PerfectSparkRefund > stoke.SparkCost)
        {
            add("stoke.grants.perfectSparkRefund", "must be between 0 and sparkCost.");
        }

        if (stoke.UnlockQualifyingTopples is < 0 or > 1_000)
        {
            add("stoke.unlockQualifyingTopples", "must be between 0 and 1000.");
        }

        if (stoke.SparkEarnEveryQualifyingTopples < 1 || stoke.SparkEarnEveryQualifyingTopples > 100)
        {
            add("stoke.sparkEarnEveryQualifyingTopples", "must be between 1 and 100.");
        }

        if (blueprints.Cards.Count == 0)
        {
            add("blueprints.cards", "must not be empty.");
            return;
        }

        if (blueprints.OfferCount < 1 || blueprints.OfferCount > blueprints.Cards.Count)
        {
            add("blueprints.offerCount", "must be between 1 and the number of cards.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var weaknesses = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < blueprints.Cards.Count; i++)
        {
            var card = blueprints.Cards[i];
            string path = $"blueprints.cards[{i}]";
            if (!IsId(card.Id))
            {
                add(path + ".id", "must be an identifier such as 'gold-rush'.");
            }
            else if (!ids.Add(card.Id))
            {
                add(path + ".id", "must be unique.");
            }

            if (string.IsNullOrWhiteSpace(card.Title))
            {
                add(path + ".title", "must not be empty.");
            }

            if (string.IsNullOrWhiteSpace(card.Trigger))
            {
                add(path + ".trigger", "must not be empty.");
            }

            if (card.Threshold < 1 || card.Threshold > 100)
            {
                add(path + ".threshold", "must be between 1 and 100.");
            }

            if (string.IsNullOrWhiteSpace(card.Weakness) || !weaknesses.Add(card.Weakness))
            {
                add(path + ".weakness", "must be non-empty and unique across cards.");
            }

            if (card.CoinsBonusBasisPoints is < 0 or > 100_000)
            {
                add(path + ".coinsBonusBasisPoints", "must be between 0 and 100000.");
            }

            if (card.Gems is < 0 or > 100)
            {
                add(path + ".gems", "must be between 0 and 100.");
            }

            if (card.Heat is < 0 || card.Heat > stoke.MaxHeat)
            {
                add(path + ".heat", "must be between 0 and maxHeat.");
            }

            if (card.Sparks is < 0 or > 10)
            {
                add(path + ".sparks", "must be between 0 and 10.");
            }

            if (card.TowerDamage is < 0 or > 1_000)
            {
                add(path + ".towerDamage", "must be between 0 and 1000.");
            }
        }

        if (blueprints.OfferCount > weaknesses.Count)
        {
            add("blueprints.offerCount", "cannot exceed the number of distinct weaknesses.");
        }
    }
}
