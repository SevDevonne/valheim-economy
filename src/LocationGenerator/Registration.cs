using Jotunn.Utils;
using System;
using System.Collections.Generic;
using BepInEx.Logging;
using BepInEx.Configuration;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace ValeriusLocationGenerator
{
    public static partial class Generator
    {
        private static readonly ManualLogSource _log =
            BepInEx.Logging.Logger.CreateLogSource("ValeriusLocationGenerator");

        private static readonly Dictionary<string, Definition> Definitions = new(StringComparer.Ordinal);
        private static ConfigEntry<float> _gradient, _maximumBlend, _suitabilityMargin;
        private static float TargetGradient => _gradient?.Value ?? .2f;
        private static float MaximumBlend => _maximumBlend?.Value ?? 150f;
        private static float SuitabilityMargin => _suitabilityMargin?.Value ?? 20f;

        public static void Initialize(ConfigFile config = null)
        {
            if (config == null)
            {
                return;
            }

            _gradient = config.Bind("General", "TargetGradient", .2f,
                new ConfigDescription(
                    "Preferred rise per metre of adaptive terrain transition. Restart after changing; match server and clients.",
                    new AcceptableValueRange<float>(.05f, 1f),
                    new ConfigurationManagerAttributes { IsAdminOnly = true }));

            _maximumBlend = config.Bind("General", "MaximumBlendExtent", 150f,
                new ConfigDescription(
                    "Maximum terrain transition distance outside the platform.",
                    new AcceptableValueRange<float>(5f, 150f),
                    new ConfigurationManagerAttributes { IsAdminOnly = true }));

            _suitabilityMargin = config.Bind("General", "TerrainSuitabilityMargin", 20f,
                new ConfigDescription(
                    "Additional radius sampled when evaluating natural terrain suitability.",
                    new AcceptableValueRange<float>(0f, 100f),
                    new ConfigurationManagerAttributes { IsAdminOnly = true }));
        }

        public static bool IsRegistered(string name) => Definitions.ContainsKey(name);

        private static Definition Find(ZoneSystem.ZoneLocation location)
        {
            if (location == null || location.m_prefabName == null)
            {

                return null;
            }

            return Definitions.TryGetValue(location.m_prefabName, out Definition definition) ? definition : null;
        }

        public static bool Register(Definition definition, Action<GameObject> populate)
        {

            if (!Finite(definition.PlatformRadius) || definition.PlatformRadius < 0f ||
                !Finite(definition.ProtectionRadius) || definition.ProtectionRadius < 0f ||
                !Finite(definition.VegetationRadius) || definition.VegetationRadius < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(definition), "Invalid location radius.");
            }

            if (definition.SmoothTerrain && definition.PlatformRadius <= 0f)
            {
                throw new ArgumentException("Terrain smoothing requires a platform radius.");
            }

            if (IsRegistered(definition.Name))
            {

                return true;
            }

            GameObject container = ZoneManager.Instance.CreateLocationContainer(definition.Name);
            populate(container);
            float exteriorRadius = definition.Config.ExteriorRadius;
            definition.Config.ExteriorRadius = definition.NativeRadius;
            // Use circular vegetation clearing instead of native square clearing.
            if (definition.VegetationRadius > 0f)
            {
                definition.Config.ClearArea = false;
            }

            var custom = new CustomLocation(container, false, definition.Config);
            definition.Config.ExteriorRadius = exteriorRadius;

            if (definition.ProtectionRadius > 0f)
            {
                custom.Location.m_noBuild = false;
            }
            if (!ZoneManager.Instance.AddCustomLocation(custom))
            {

                return false;
            }

            Definitions.Add(definition.Name, definition);
            return true;
        }
    }
}
