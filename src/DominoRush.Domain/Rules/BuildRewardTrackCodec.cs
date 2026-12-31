using System.Text.Json;

namespace DominoRush.Domain;

/// <summary>Reads <c>config/build/rewards.json</c>; semantic rules live in <see cref="BuildRewardTrack.Validate"/>.</summary>
public static class BuildRewardTrackCodec
{
    public static BuildRewardTrack Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatException("The reward track document is empty.");
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("A reward track must be a JSON object.");
            }

            if (!root.TryGetProperty("schemaVersion", out var schema) || schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out int schemaVersion))
            {
                throw new FormatException("rewards.schemaVersion must be an integer.");
            }

            if (!root.TryGetProperty("chests", out var chests) || chests.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("The reward track needs a chests array.");
            }

            var parsed = new List<BuildChest>();
            foreach (var chest in chests.EnumerateArray())
            {
                parsed.Add(new BuildChest(
                    String(chest, "id"),
                    Int(chest, "stars"),
                    Int(chest, "crowns")));
            }

            List<int>? daily = null;
            if (root.TryGetProperty("dailyCrowns", out var dailyElement))
            {
                if (dailyElement.ValueKind != JsonValueKind.Array)
                {
                    throw new FormatException("rewards.dailyCrowns must be an array.");
                }

                daily = [];
                foreach (var reward in dailyElement.EnumerateArray())
                {
                    if (reward.ValueKind != JsonValueKind.Number || !reward.TryGetInt32(out int crowns))
                    {
                        throw new FormatException("rewards.dailyCrowns must contain integers.");
                    }

                    daily.Add(crowns);
                }
            }

            List<BuildShopItem>? shop = null;
            if (root.TryGetProperty("shop", out var shopElement) && shopElement.ValueKind != JsonValueKind.Null)
            {
                if (shopElement.ValueKind != JsonValueKind.Array)
                {
                    throw new FormatException("rewards.shop must be an array.");
                }

                shop = [];
                foreach (var item in shopElement.EnumerateArray())
                {
                    shop.Add(new BuildShopItem(
                        String(item, "id"),
                        String(item, "name"),
                        Int(item, "cost"),
                        String(item, "skyTop"),
                        String(item, "skyBottom"),
                        String(item, "track")));
                }
            }

            BuildAdsConfig? ads = null;
            if (root.TryGetProperty("ads", out var adsElement) && adsElement.ValueKind != JsonValueKind.Null)
            {
                if (adsElement.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException("rewards.ads must be an object.");
                }

                ads = new BuildAdsConfig(Int(adsElement, "dailyCap"), Int(adsElement, "crowns"));
            }

            List<BuildWeeklyGoal>? weekly = null;
            if (root.TryGetProperty("weeklyGoals", out var weeklyElement) && weeklyElement.ValueKind != JsonValueKind.Null)
            {
                if (weeklyElement.ValueKind != JsonValueKind.Array)
                {
                    throw new FormatException("rewards.weeklyGoals must be an array.");
                }

                weekly = [];
                foreach (var goal in weeklyElement.EnumerateArray())
                {
                    weekly.Add(new BuildWeeklyGoal(
                        String(goal, "id"),
                        String(goal, "title"),
                        String(goal, "kind"),
                        Int(goal, "target"),
                        Int(goal, "crowns")));
                }
            }

            BuildSeasonPass? pass = null;
            if (root.TryGetProperty("seasonPass", out var passElement) && passElement.ValueKind != JsonValueKind.Null)
            {
                if (passElement.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException("rewards.seasonPass must be an object.");
                }

                if (!passElement.TryGetProperty("tiers", out var tiersElement) || tiersElement.ValueKind != JsonValueKind.Array)
                {
                    throw new FormatException("rewards.seasonPass.tiers must be an array.");
                }

                var tiers = new List<BuildPassTier>();
                foreach (var tier in tiersElement.EnumerateArray())
                {
                    string? itemId = null;
                    if (tier.TryGetProperty("itemId", out var itemElement) && itemElement.ValueKind != JsonValueKind.Null)
                    {
                        if (itemElement.ValueKind != JsonValueKind.String)
                        {
                            throw new FormatException("seasonPass.tiers.itemId must be a string or null.");
                        }

                        itemId = itemElement.GetString();
                    }

                    tiers.Add(new BuildPassTier(
                        Int(tier, "tier"),
                        Int(tier, "stars"),
                        Int(tier, "crowns"),
                        itemId));
                }

                pass = new BuildSeasonPass(String(passElement, "id"), String(passElement, "name"), tiers);
            }

            return new BuildRewardTrack(schemaVersion, parsed, daily, shop, ads, weekly, pass);
        }
        catch (JsonException ex)
        {
            throw new FormatException("The reward track is not valid JSON: " + ex.Message, ex);
        }
    }

    private static string String(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            throw new FormatException($"{name} must be a string.");
        }

        return value.GetString()!;
    }

    private static int Int(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number))
        {
            throw new FormatException($"{name} must be an integer.");
        }

        return number;
    }
}
