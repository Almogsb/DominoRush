namespace DominoRush.Domain;

/// <summary>One star chest: a total-star threshold and the cosmetic crowns it pays once.</summary>
public sealed record BuildChest(string Id, int Stars, int Crowns);

/// <summary>One board theme in the crown shop: a cost and three presentation colours.</summary>
public sealed record BuildShopItem(
    string Id,
    string Name,
    int Cost,
    string SkyTop,
    string SkyBottom,
    string Track);

/// <summary>Opt-in rewarded ads: cosmetic crowns only, with a hard daily cap.</summary>
public sealed record BuildAdsConfig(int DailyCap, int Crowns);

/// <summary>One weekly goal: earn progress this week to claim cosmetic crowns once.</summary>
public sealed record BuildWeeklyGoal(string Id, string Title, string Kind, int Target, int Crowns);

/// <summary>One tier of the free launch season pass; stars are earned that season, rewards are cosmetic.</summary>
public sealed record BuildPassTier(int Tier, int Stars, int Crowns, string? ItemId = null);

/// <summary>The free launch season pass: cosmetic rewards only, never levels, stars or power.</summary>
public sealed record BuildSeasonPass(string Id, string Name, IReadOnlyList<BuildPassTier> Tiers);

/// <summary>
/// The star-chest track, daily ladder, cosmetic shop, opt-in ad rules, weekly goals and free season pass
/// (<c>config/build/rewards.json</c>). It is small, versioned content beside the levels: thresholds are paid once
/// per player, and every reward is cosmetic crowns or a cosmetic board theme, never power.
/// </summary>
public sealed record BuildRewardTrack(
    int SchemaVersion,
    IReadOnlyList<BuildChest> Chests,
    IReadOnlyList<int>? DailyCrowns = null,
    IReadOnlyList<BuildShopItem>? Shop = null,
    BuildAdsConfig? Ads = null,
    IReadOnlyList<BuildWeeklyGoal>? WeeklyGoals = null,
    BuildSeasonPass? SeasonPass = null)
{
    public const int Version = 1;

    public static readonly BuildRewardTrack Empty = new(Version, []);

    /// <summary>The seven-day crown ladder; missing content disables the daily chest.</summary>
    public IReadOnlyList<int> Daily => DailyCrowns ?? [];

    public IReadOnlyList<BuildShopItem> ShopItems => Shop ?? [];

    public IReadOnlyList<BuildWeeklyGoal> Weekly => WeeklyGoals ?? [];

    public static BuildValidation Validate(BuildRewardTrack track)
    {
        var errors = new List<BuildError>();
        if (track.SchemaVersion != Version)
        {
            errors.Add(new BuildError("rewards-schema", $"rewards schemaVersion {track.SchemaVersion} is not supported; this build reads {Version}."));
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        int previousStars = 0;
        foreach (var chest in track.Chests.OrderBy(c => c.Stars))
        {
            if (string.IsNullOrWhiteSpace(chest.Id) || !ids.Add(chest.Id))
            {
                errors.Add(new BuildError("chest-id", "Every chest needs a unique id."));
            }

            if (chest.Stars <= previousStars)
            {
                errors.Add(new BuildError("chest-stars", $"Chest '{chest.Id}' must raise the star threshold above {previousStars}."));
            }

            if (chest.Crowns < 1)
            {
                errors.Add(new BuildError("chest-crowns", $"Chest '{chest.Id}' must pay at least one crown."));
            }

            previousStars = chest.Stars;
        }

        if (track.Daily.Count > 7)
        {
            errors.Add(new BuildError("daily-length", "The daily crown ladder has at most seven days."));
        }

        foreach (int crowns in track.Daily)
        {
            if (crowns < 1)
            {
                errors.Add(new BuildError("daily-crowns", "Every daily crown reward must be positive."));
            }
        }

        if (track.ShopItems.Count > 20)
        {
            errors.Add(new BuildError("shop-length", "The shop has at most twenty items."));
        }

        var shopIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in track.ShopItems)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !shopIds.Add(item.Id))
            {
                errors.Add(new BuildError("shop-id", "Every shop item needs a unique id."));
            }

            if (string.IsNullOrWhiteSpace(item.Name))
            {
                errors.Add(new BuildError("shop-name", $"Shop item '{item.Id}' needs a name."));
            }

            if (item.Cost < 1)
            {
                errors.Add(new BuildError("shop-cost", $"Shop item '{item.Id}' must cost at least one crown."));
            }

            if (!IsHex(item.SkyTop) || !IsHex(item.SkyBottom) || !IsHex(item.Track))
            {
                errors.Add(new BuildError("shop-color", $"Shop item '{item.Id}' needs #RRGGBB colours."));
            }
        }

        if (track.Ads is { } ads)
        {
            if (ads.DailyCap is < 1 or > 10)
            {
                errors.Add(new BuildError("ads-cap", "The rewarded-ad daily cap must be between 1 and 10."));
            }

            if (ads.Crowns is < 1 or > 100)
            {
                errors.Add(new BuildError("ads-crowns", "A rewarded ad must pay between 1 and 100 cosmetic crowns."));
            }
        }

        if (track.Weekly.Count > 10)
        {
            errors.Add(new BuildError("weekly-length", "At most ten weekly goals are supported."));
        }

        var goalIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var goal in track.Weekly)
        {
            if (string.IsNullOrWhiteSpace(goal.Id) || !goalIds.Add(goal.Id))
            {
                errors.Add(new BuildError("weekly-id", "Every weekly goal needs a unique id."));
            }

            if (string.IsNullOrWhiteSpace(goal.Title))
            {
                errors.Add(new BuildError("weekly-title", $"Weekly goal '{goal.Id}' needs a title."));
            }

            if (goal.Kind is not ("stars" or "topples" or "gems"))
            {
                errors.Add(new BuildError("weekly-kind", $"Weekly goal '{goal.Id}' kind must be stars, topples or gems."));
            }

            if (goal.Target < 1)
            {
                errors.Add(new BuildError("weekly-target", $"Weekly goal '{goal.Id}' needs a positive target."));
            }

            if (goal.Crowns is < 1 or > 500)
            {
                errors.Add(new BuildError("weekly-crowns", $"Weekly goal '{goal.Id}' must pay between 1 and 500 crowns."));
            }
        }

        if (track.SeasonPass is { } pass)
        {
            if (string.IsNullOrWhiteSpace(pass.Id) || string.IsNullOrWhiteSpace(pass.Name))
            {
                errors.Add(new BuildError("pass-id", "The season pass needs an id and a name."));
            }

            if (pass.Tiers.Count is < 1 or > 30)
            {
                errors.Add(new BuildError("pass-tiers", "The season pass needs between 1 and 30 tiers."));
            }

            int previousTier = 0;
            int previousThreshold = 0;
            var tiers = new HashSet<int>();
            foreach (var tier in pass.Tiers.OrderBy(t => t.Tier))
            {
                if (tier.Tier <= previousTier || !tiers.Add(tier.Tier))
                {
                    errors.Add(new BuildError("pass-tier", $"Pass tier {tier.Tier} must be unique and increasing."));
                }

                if (tier.Stars <= previousThreshold)
                {
                    errors.Add(new BuildError("pass-stars", $"Pass tier {tier.Tier} must raise the star threshold above {previousThreshold}."));
                }

                if (tier.Crowns < 0)
                {
                    errors.Add(new BuildError("pass-crowns", $"Pass tier {tier.Tier} cannot pay negative crowns."));
                }

                if (tier.ItemId is not null && !shopIds.Contains(tier.ItemId))
                {
                    errors.Add(new BuildError("pass-item", $"Pass tier {tier.Tier} names unknown shop item '{tier.ItemId}'."));
                }

                previousTier = tier.Tier;
                previousThreshold = tier.Stars;
            }
        }

        return errors.Count == 0 ? BuildValidation.Ok : new BuildValidation(errors);
    }

    private static bool IsHex(string value) =>
        value.Length == 7
        && value[0] == '#'
        && value.Skip(1).All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}
