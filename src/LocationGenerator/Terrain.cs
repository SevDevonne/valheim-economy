using UnityEngine;

namespace ValeriusLocationGenerator
{
    using global::HarmonyLib;

    public sealed class Terrain : MonoBehaviour
    {
        public float TargetGradient = .2f;
        public float MaximumBlendWidth = 150f;
        private BlendProfile _profile;
        private WorldGenerator _world;
        private Vector3 _center;

        internal BlendProfile Profile(TerrainModifier modifier)
        {
            Vector3 center = modifier.transform.position + Vector3.up * modifier.m_levelOffset;
            if (_profile == null || _world != WorldGenerator.instance || _center != center)
            {
                _world = WorldGenerator.instance;
                _center = center;
                _profile = BlendProfile.Calculate(center, modifier.m_levelRadius, TargetGradient, MaximumBlendWidth,
                    new NaturalTerrain(_world));
                Generator.ReportBlend(center, modifier.m_levelRadius, _profile);
            }
            return _profile;
        }
    }

    public static partial class Generator
    {
        public static bool TryGround(Vector3 point, out float height)
        {
            foreach (Heightmap map in Heightmap.GetAllHeightmaps())
                if (map != null && !map.IsDistantLod && map.IsPointInside(point) && map.GetWorldHeight(point, out height))
                    return true;
            height = 0f;
            return false;
        }

        internal static void ReportBlend(Vector3 center, float radius, BlendProfile profile)
        {
            if (profile.UnresolvedDirections > 0)
                _log.LogWarning(string.Format("Adaptive terrain at {0:0},{1:0}: {2} directions could not meet the gradient within the safety limit (platform radius {3:0.0}m).", center.x, center.z, profile.UnresolvedDirections, radius));
        }

        [HarmonyPatch(typeof(Heightmap), "ApplyModifier")]
        private static class Blend
        {
            private static bool Prefix(Heightmap __instance, TerrainModifier modifier)
            {
                if (modifier == null)
                    return true;
                Terrain terrain = modifier.GetComponent<Terrain>();
                if (terrain == null || WorldGenerator.instance == null)
                    return true;
                if (!modifier.m_level || modifier.m_playerModifiction || modifier.m_paintCleared)
                    return true;

                Vector3 center = modifier.transform.position + Vector3.up * modifier.m_levelOffset;
                Apply(__instance, center, modifier.m_levelRadius, modifier.m_smooth ? terrain.Profile(modifier) : null);
                return false;
            }
        }

        [HarmonyPatch(typeof(Heightmap), "ApplyModifiers")]
        private static class PersistentBlend
        {
            private static void Prefix(Heightmap __instance)
            {
                foreach (Site site in Sites)
                    if (site.Smooth && Intersects(__instance, site))
                        Apply(__instance, site.Center, site.Radius, site.Profile);
            }
        }

        private static void Apply(Heightmap map, Vector3 center, float inner, BlendProfile profile)
        {
            Vector3 origin = map.transform.position;
            float outer = inner + (profile?.Maximum ?? 0f);
            float scale = map.m_scale;
            int width = map.m_width;
            float half = width * scale * 0.5f;
            float startX = origin.x - half;
            float startZ = origin.z - half;
            float target = center.y - origin.y;
            int minX = Mathf.Max(0, Mathf.CeilToInt((center.x - outer - startX) / scale));
            int maxX = Mathf.Min(width, Mathf.FloorToInt((center.x + outer - startX) / scale));
            int minZ = Mathf.Max(0, Mathf.CeilToInt((center.z - outer - startZ) / scale));
            int maxZ = Mathf.Min(width, Mathf.FloorToInt((center.z + outer - startZ) / scale));

            for (int z = minZ; z <= maxZ; z++)
            {
                float dz = startZ + z * scale - center.z;
                for (int x = minX; x <= maxX; x++)
                {
                    float dx = startX + x * scale - center.x;
                    float distance = Mathf.Sqrt(dx * dx + dz * dz);
                    if (distance > outer)
                        continue;
                    if (distance <= inner)
                    {
                        map.SetHeight(x, z, target);
                        continue;
                    }

                    if (profile == null)
                        continue;
                    float blendWidth = profile.Width(dx, dz);
                    if (distance >= inner + blendWidth)
                        continue;
                    float blend = BlendProfile.Weight((distance - inner) / blendWidth);
                    float height = Mathf.Lerp(target, map.GetHeight(x, z), blend);
                    map.SetHeight(x, z, height);
                }
            }
        }
    }
}

namespace ValeriusLocationGenerator
{
    using global::System.Collections.Generic;
    using global::System;

    // Sample natural terrain even in unloaded zones.
    // This mirrors the near-field biome interpolation in HeightmapBuilder.
    internal sealed class NaturalTerrain
    {
        private readonly WorldGenerator _world;
        private readonly Dictionary<Vector2s, Heightmap.Biome[]> _corners = new Dictionary<Vector2s, Heightmap.Biome[]>();

        internal NaturalTerrain(WorldGenerator world)
        {
            _world = world;
        }

        internal float Sample(float x, float z)
        {
            Vector2s zone = ZoneSystem.GetZone(new Vector3(x, 0f, z));
            Vector3 center = ZoneSystem.GetZonePos(zone);
            float left = center.x - 32f, bottom = center.z - 32f;
            if (!_corners.TryGetValue(zone, out var corners))
            {
                corners = new[] { _world.GetBiome(left, bottom), _world.GetBiome(left + 64f, bottom),
                    _world.GetBiome(left, bottom + 64f), _world.GetBiome(left + 64f, bottom + 64f) };
                _corners.Add(zone, corners);
            }
            float sw = _world.GetBiomeHeight(corners[0], x, z, out _);
            if (corners[0] == corners[1] && corners[0] == corners[2] && corners[0] == corners[3])
                return sw;
            float tx = Mathf.SmoothStep(0f, 1f, (x - left) / 64f);
            float tz = Mathf.SmoothStep(0f, 1f, (z - bottom) / 64f);
            float se = _world.GetBiomeHeight(corners[1], x, z, out _);
            float nw = _world.GetBiomeHeight(corners[2], x, z, out _);
            float ne = _world.GetBiomeHeight(corners[3], x, z, out _);
            return Mathf.Lerp(Mathf.Lerp(sw, se, tx), Mathf.Lerp(nw, ne, tx), tz);
        }

        internal void PlatformRange(Vector3 center, float radius, out float minimum, out float maximum)
        {
            minimum = maximum = Sample(center.x, center.z);
            int steps = Mathf.Max(1, Mathf.CeilToInt(radius / 2f));
            float step = radius / steps;
            for (int z = -steps; z <= steps; z++)
                for (int x = -steps; x <= steps; x++)
                {
                    float dx = x * step, dz = z * step;
                    if (dx * dx + dz * dz > radius * radius)
                        continue;
                    float height = Sample(center.x + dx, center.z + dz);
                    minimum = Mathf.Min(minimum, height);
                    maximum = Mathf.Max(maximum, height);
                }
        }
    }

    internal sealed class BlendProfile
    {
        private readonly float[] _widths;
        internal readonly float Minimum, Maximum;
        internal readonly int UnresolvedDirections;

        internal BlendProfile(float[] widths, int unresolved)
        {
            _widths = widths;
            Minimum = float.PositiveInfinity;
            foreach (float width in widths)
            {
                Minimum = Mathf.Min(Minimum, width);
                Maximum = Mathf.Max(Maximum, width);
            }
            UnresolvedDirections = unresolved;
        }

        internal float[] Widths => (float[])_widths.Clone();

        internal float Width(float dx, float dz)
        {
            float angle = Mathf.Atan2(dz, dx);
            if (angle < 0f)
                angle += 2f * Mathf.PI;
            float index = angle * _widths.Length / (2f * Mathf.PI);
            int first = Mathf.FloorToInt(index);
            return Mathf.Lerp(_widths[first % _widths.Length], _widths[(first + 1) % _widths.Length], index - first);
        }

        internal static float Weight(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        internal static BlendProfile Calculate(Vector3 center, float radius, float gradient, float maximum, NaturalTerrain terrain)
        {
            int directions = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * radius / 6f), 64, 256);
            int steps = Mathf.Max(1, Mathf.CeilToInt(maximum / 2f));
            float spacing = maximum / steps;
            float[] widths = new float[directions];
            float[][] heights = new float[directions][];
            for (int i = 0; i < directions; i++)
            {
                float angle = i * 2f * Mathf.PI / directions;
                float dx = Mathf.Cos(angle), dz = Mathf.Sin(angle);
                float[] ray = heights[i] = new float[steps + 1];
                for (int j = 0; j <= steps; j++)
                {
                    float distance = radius + j * spacing;
                    ray[j] = terrain.Sample(center.x + dx * distance, center.z + dz * distance);
                }
                widths[i] = FindWidth(ray, center.y, gradient, spacing, 1) * spacing;
            }

            // Never shorten a direction below the width found by its slope check.
            // Recheck wider rays because they may cross new hills.
            for (int pass = 0; pass < 4; pass++)
            {
                widths = SmoothWidths(widths, radius, maximum);
                bool changed = false;
                for (int i = 0; i < directions; i++)
                {
                    int start = Mathf.Clamp(Mathf.CeilToInt(widths[i] / spacing - 0.0001f), 1, steps);
                    int next = FindWidth(heights[i], center.y, gradient, spacing, start);
                    float width = Mathf.Min(maximum, next * spacing);
                    if (width > widths[i] + 0.001f)
                    {
                        widths[i] = width;
                        changed = true;
                    }
                }
                if (!changed)
                    break;
            }
            widths = SmoothWidths(widths, radius, maximum);
            int unresolved = 0;
            for (int i = 0; i < directions; i++)
                if (!Accept(heights[i], center.y, gradient, spacing, widths[i]))
                    unresolved++;
            return new BlendProfile(widths, unresolved);
        }

        private static int FindWidth(float[] ray, float target, float gradient, float spacing, int start)
        {
            for (int step = start; step < ray.Length; step++)
                if (Accept(ray, target, gradient, spacing, step * spacing))
                    return step;
            return ray.Length - 1;
        }

        private static bool Accept(float[] ray, float target, float gradient, float spacing, float width)
        {
            float previous = target;
            int last = Mathf.Min(ray.Length - 1, Mathf.CeilToInt(width / spacing));
            for (int i = 1; i <= last; i++)
            {
                float height = Mathf.Lerp(target, ray[i], Weight(i * spacing / width));
                float naturalSlope = Mathf.Abs(ray[i] - ray[i - 1]) / spacing;
                float slope = Mathf.Abs(height - previous) / spacing;
                // Preserve natural cliffs without exceeding the target or existing slope.
                if (slope > Mathf.Max(gradient, naturalSlope) + 0.01f)
                    return false;
                previous = height;
            }
            return true;
        }

        private static float[] SmoothWidths(float[] widths, float radius, float maximum)
        {
            int count = widths.Length;
            float[] envelope = new float[count];
            float stepLimit = Mathf.Max(2f, radius * Mathf.PI / count);
            for (int i = 0; i < count; i++)
            {
                float width = widths[i];
                for (int j = 0; j < count; j++)
                {
                    int offset = Mathf.Abs(i - j);
                    offset = Mathf.Min(offset, count - offset);
                    width = Mathf.Max(width, widths[j] - offset * stepLimit);
                }
                envelope[i] = width;
            }
            float[] smoothed = new float[count];
            for (int i = 0; i < count; i++)
            {
                float average = (envelope[(i + count - 2) % count] + 2f * envelope[(i + count - 1) % count] +
                    3f * envelope[i] + 2f * envelope[(i + 1) % count] + envelope[(i + 2) % count]) / 9f;
                smoothed[i] = Mathf.Min(maximum, Mathf.Max(envelope[i], average));
            }
            return smoothed;
        }
    }
}

namespace ValeriusLocationGenerator
{
    using global::HarmonyLib;
    using global::System.Globalization;

    public static partial class Generator
    {
        private static GameObject _terrainTest;

        private static void RegisterTerrainTest()
        {
            new Terminal.ConsoleCommand("valerius_test_terrain", "valerius_test_terrain <platform radius> | clear. Temporary local terrain test.",
                (Terminal.ConsoleEvent)TestTerrain, isCheat: true);
        }

        private static void TestTerrain(Terminal.ConsoleEventArgs args)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZNet.instance.IsDedicated() ||
                ZNet.instance.GetPeers().Count != 0 || Player.m_localPlayer == null || WorldGenerator.instance == null)
            {
                args.Context.AddString("Use this temporary test only in a single-player test world.");
                return;
            }
            if (args.Length == 2 && args[1].Equals("clear", System.StringComparison.OrdinalIgnoreCase))
            {
                ClearTerrainTest();
                args.Context.AddString("Temporary terrain test removed. Native heightmaps rebuild automatically.");
                return;
            }
            if (args.Length != 2 || !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float radius) ||
                !(radius >= 5f && radius <= 250f))
            {
                args.Context.AddString("Usage: valerius_test_terrain <platform radius 5-250> | clear");
                return;
            }
            ClearTerrainTest();
            Vector3 center = Player.m_localPlayer.transform.position;
            var natural = new NaturalTerrain(WorldGenerator.instance);
            natural.PlatformRange(center, radius, out float minimum, out float maximum);
            center.y = (minimum + maximum) * .5f;
            _terrainTest = new GameObject("LocationTerrainTest");
            _terrainTest.transform.position = center;
            GameObject ground = AddTerrainModifier(_terrainTest, radius);
            BlendProfile profile = ground.GetComponent<Terrain>().Profile(ground.GetComponent<TerrainModifier>());
            Heightmap.ForceGenerateAll();
            args.Context.AddString($"Temporary platform radius={radius:0.0}m, adaptive blend={profile.Minimum:0.0} to {profile.Maximum:0.0}m, Y={center.y:0.00}, center X={center.x:0.00} Z={center.z:0.00}. No vegetation clearing. Not saved to world.");
            if (profile.UnresolvedDirections > 0)
                args.Context.AddString($"Slope checks unresolved in {profile.UnresolvedDirections} sampled directions. See the terrain log.");
        }

        [HarmonyPatch(typeof(ZoneSystem), "OnDestroy")]
        private static class TerrainTestCleanup
        {
            private static void Prefix(ZoneSystem __instance)
            {
                if (__instance != ZoneSystem.instance || _terrainTest == null)
                    return;
                Object.Destroy(_terrainTest);
                _terrainTest = null;
            }
        }

        private static void ClearTerrainTest()
        {
            if (_terrainTest == null)
                return;
            Object.DestroyImmediate(_terrainTest);
            _terrainTest = null;
            Heightmap.ForceGenerateAll();
        }
    }
}

namespace ValeriusLocationGenerator
{
    using global::HarmonyLib;
    using global::System;

    public static partial class Generator
    {
        private static bool _placingVegetation;

        [HarmonyPatch(typeof(ZoneSystem), "PlaceVegetation")]
        private static class VegetationScope
        {
            private static void Prefix(out bool __state)
            {
                __state = _placingVegetation;
                _placingVegetation = true;
            }

            private static Exception Finalizer(Exception __exception, bool __state)
            {
                _placingVegetation = __state;
                return __exception;
            }
        }

        [HarmonyPatch(typeof(ZoneSystem), "InsideClearArea")]
        private static class VegetationCheck
        {
            private static void Postfix(Vector3 point, ref bool __result)
            {
                if (__result || !_placingVegetation)
                    return;
                foreach (Site site in Sites)
                {
                    if (!site.Clear || !Inside(point, site.Center, site.Radius))
                        continue;
                    __result = true;
                    return;
                }
            }
        }
    }
}
