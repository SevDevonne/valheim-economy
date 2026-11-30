using HarmonyLib;
using UnityEngine;

namespace ValeriusLocationGenerator
{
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
                _log.LogWarning(Diagnostics.Message(Diagnostic.TerrainGradientUnresolved, center.x, center.z, profile.UnresolvedDirections, radius));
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

            // Blend from the platform to the original heights only within the outer ring.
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
