using System;
using Jotunn.Configs;
using UnityEngine;

namespace ValeriusLocationGenerator
{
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
        // Legacy padding for native placement and no-build protection, not the adaptive transition.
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
        public string GeneratedKey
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
                throw Errors.Argument(Failure.LocationNameRequired, nameof(name));
            if (config == null)
                throw new ArgumentNullException(nameof(config));
            if (float.IsNaN(platformRadius) || platformRadius <= 0f || platformRadius > 250f)
                throw new ArgumentOutOfRangeException(nameof(platformRadius));
            if (float.IsNaN(blendWidth) || float.IsInfinity(blendWidth) || blendWidth < 0f || blendWidth > 150f)
                throw new ArgumentOutOfRangeException(nameof(blendWidth));
            Name = name;
            Config = config;
            ClearVegetation = config.ClearArea;
            PlatformRadius = platformRadius;
            BlendWidth = blendWidth;
            SmoothTerrain = smoothTerrain;
        }
    }
}
