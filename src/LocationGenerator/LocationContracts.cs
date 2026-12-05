namespace ValeriusLocationGenerator
{
    using global::Jotunn.Configs;
    using global::System;
    using global::UnityEngine;

    public sealed class Definition
    {
        public string Name
        {
            get;
        }
        public LocationConfig Config
        {
            get;
        }
        public float PlatformRadius
        {
            get;
        }
        // Native placement and no-build padding, not terrain blending width.
        public float BlendWidth
        {
            get;
        }
        public bool SmoothTerrain
        {
            get;
        }
        public bool ClearVegetation
        {
            get;
        }
        public bool NoBuild
        {
            get; set;
        }
        public Func<GameObject, bool> IsAnchor
        {
            get; set;
        }
        public Action<GameObject> PrepareAsset
        {
            get; set;
        }

        // Native placement currently limits the exterior radius to a single zone.
        public float ProtectionRadius => PlatformRadius + (SmoothTerrain ? BlendWidth : 0f);
        internal const float MaximumPlacementRadius = 25f;
        public float PlacementRadius => Mathf.Min(MaximumPlacementRadius, ProtectionRadius);

        public Definition(string name, LocationConfig config, float platformRadius, float blendWidth, bool smoothTerrain)
        {
            if (string.IsNullOrEmpty(name))
            {

                throw new System.ArgumentException("Location name required", nameof(name));
            }

            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (float.IsNaN(platformRadius) || platformRadius <= 0f || platformRadius > 250f)
            {

                throw new ArgumentOutOfRangeException(nameof(platformRadius));
            }

            if (float.IsNaN(blendWidth) || float.IsInfinity(blendWidth) || blendWidth < 0f || blendWidth > 150f)
            {

                throw new ArgumentOutOfRangeException(nameof(blendWidth));
            }

            Name = name;
            Config = config;
            ClearVegetation = config.ClearArea;
            PlatformRadius = platformRadius;
            BlendWidth = blendWidth;
            SmoothTerrain = smoothTerrain;
        }
    }
}

namespace ValeriusLocationGenerator
{
    internal static class LocationSettings
    {
        internal const string General = "General";
        internal const string Gradient = "TargetGradient";
        internal const string BlendExtent = "MaximumBlendExtent";
        internal const string SuitabilityMargin = "TerrainSuitabilityMargin";
    }
}
