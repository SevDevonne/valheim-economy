using System;
using Jotunn.Configs;
using UnityEngine;

namespace ValeriusLocationGenerator
{
    public sealed class Definition
    {
        internal const float MaximumPlacementRadius = 25f;

        public string Name { get; }
        public LocationConfig Config { get; }

        public float PlatformRadius { get; set; }
        public float ProtectionRadius { get; set; }
        public float VegetationRadius { get; set; }
        public bool SmoothTerrain { get; set; }

        public Func<GameObject, bool> IsAnchor { get; set; }
        public Action<GameObject> PrepareAsset { get; set; }

        internal float PlacementRadius =>
            Mathf.Min(MaximumPlacementRadius, Config.ExteriorRadius);

        public Definition(string name, LocationConfig config)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new ArgumentException("Location name required", nameof(name));
            }

            Name = name;
            Config = config ?? throw new ArgumentNullException(nameof(config));
        }
    }
}
