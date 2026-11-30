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
        private static ManualLogSource _log;
        private static readonly Dictionary<string, Definition> Definitions = new Dictionary<string, Definition>(StringComparer.Ordinal);

        private static ConfigEntry<float> _gradient, _maximumBlend, _suitabilityMargin;
        private static float TargetGradient => _gradient?.Value ?? .2f;
        private static float MaximumBlend => _maximumBlend?.Value ?? 150f;
        private static float SuitabilityMargin => _suitabilityMargin?.Value ?? 20f;

        public static void Initialize(ManualLogSource logger, ConfigFile config = null)
        {
            _log = logger ?? throw new ArgumentNullException(nameof(logger));
            if (config != null)
            {
                _gradient = config.Bind(LocationSettings.General, LocationSettings.Gradient, .2f,
                    new ConfigDescription("Preferred rise per metre of adaptive terrain transition. Restart after changing; match server and clients.", new AcceptableValueRange<float>(.05f, 1f), new ConfigurationManagerAttributes { IsAdminOnly = true }));
                _maximumBlend = config.Bind(LocationSettings.General, LocationSettings.BlendExtent, 150f,
                    new ConfigDescription("Safety limit for the adaptive transition outside the platform, in metres. Restart after changing; match server and clients.", new AcceptableValueRange<float>(5f, 150f), new ConfigurationManagerAttributes { IsAdminOnly = true }));
                _suitabilityMargin = config.Bind(LocationSettings.General, LocationSettings.SuitabilityMargin, 20f,
                    new ConfigDescription("Extra radius to inspect when preferring suitable natural terrain. Restart after changing.", new AcceptableValueRange<float>(0f, 100f), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            }
            RegisterTerrainTest();
        }

        public static bool IsRegistered(string name) => Definitions.ContainsKey(name);

        private static Definition Find(ZoneSystem.ZoneLocation location)
        {
            if (location == null || location.m_prefabName == null)
                return null;
            return Definitions.TryGetValue(location.m_prefabName, out Definition definition) ? definition : null;
        }

        public static bool Register(Definition definition, Action<GameObject> populate)
        {
            if (_log == null)
                throw Errors.Operation(Failure.GeneratorNotInitialized);
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            if (populate == null)
                throw new ArgumentNullException(nameof(populate));
            if (IsRegistered(definition.Name))
                return true;

            GameObject container = ZoneManager.Instance.CreateLocationContainer(definition.Name);
            populate(container);
            float radius = definition.PlacementRadius;

            definition.Config.ExteriorRadius = radius;
            // The native clear area uses the exterior radius and a square boundary.
            // Our vegetation patch uses only the circular platform.
            definition.Config.ClearArea = false;
            var custom = new CustomLocation(container, false, definition.Config);
            custom.Location.m_noBuild = false; // Persistent footprint protection is independent of the proxy.
            if (!ZoneManager.Instance.AddCustomLocation(custom))
                return false;

            Definitions.Add(definition.Name, definition);
            return true;
        }

        private static GameObject AddTerrainModifier(GameObject container, float platformRadius)
        {
            // Location proxies recreate this static modifier on each peer.
            GameObject ground = new GameObject("LocationTerrain");
            ground.SetActive(false);
            ground.transform.SetParent(container.transform, false);
            Terrain terrain = ground.AddComponent<Terrain>();
            terrain.TargetGradient = TargetGradient;
            terrain.MaximumBlendWidth = MaximumBlend;
            TerrainModifier modifier = ground.AddComponent<TerrainModifier>();
            modifier.m_useTerrainCompiler = false;
            modifier.m_playerModifiction = false;
            modifier.m_level = true;
            modifier.m_levelRadius = platformRadius;
            modifier.m_levelOffset = 0f;
            modifier.m_square = false;
            // Advertise the maximum possible radius before Awake so native heightmap
            // rebuild scheduling includes every intersecting zone. ApplyModifier uses the actual profile.
            modifier.m_smooth = true;
            modifier.m_smoothRadius = platformRadius + terrain.MaximumBlendWidth;
            modifier.m_smoothPower = 3f;
            modifier.m_paintCleared = false;
            ground.SetActive(true);
            return ground;
        }

    }
}
