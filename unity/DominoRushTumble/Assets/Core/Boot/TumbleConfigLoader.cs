using System;
using DominoRush.Core.Config;
using UnityEngine;

namespace DominoRush.Core.Boot
{
    public static class TumbleConfigLoader
    {
        public const string ResourceName = "tumble-config.v3";

        public static TumbleConfig Load()
        {
            var asset = Resources.Load<TextAsset>(ResourceName);
            if (asset == null) throw new InvalidOperationException("Resources/" + ResourceName + ".json is missing");
            var config = JsonUtility.FromJson<TumbleConfig>(asset.text);
            var errors = TumbleConfigValidator.Validate(config);
            if (errors.Count > 0)
            {
                throw new InvalidOperationException("Invalid Tumble config: " + string.Join("; ", errors));
            }

            return config;
        }
    }
}
