using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace ValeriusLocationGenerator
{
    public static partial class Generator
    {
        private const int TerrainFormat = 1;
        private const int MaxRecords = 1024;
        private static readonly List<Site> Sites = [];
        private static long _siteWorld;
        private static bool _sitesDirty = true;
        private static bool _siteFileLoaded;
        public static event Action TerrainChanged;

        private sealed class Site
        {
            internal string Name;
            internal Vector3 Center;
            internal float PlatformRadius, ProtectionRadius;
            internal bool Clear, Smooth;
            internal BlendProfile BlendProfile;
            internal float OuterRadius => Mathf.Max(ProtectionRadius, PlatformRadius + (BlendProfile?.Maximum ?? 0f));
        }

        private static bool SamePoint(Vector3 a, Vector3 b) =>
            new Vector2(a.x, a.z).Equals(new Vector2(b.x, b.z));
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Inside(Vector3 a, Vector3 b, float radius)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz < radius * radius;
        }

        private static Site FindSite(string name, Vector3 center) => Sites.Find(s => s.Name == name && SamePoint(s.Center, center));

        private static string SitePath => Path.Combine(Paths.ConfigPath, "ValeriusLocationGenerator", "world_" + _siteWorld + ".terrain");

        private static void EnsureSites()
        {
            if (ZNet.m_loadError || ZNet.instance == null || ZNet.World == null || !ZNet.instance.IsServer() || ZoneSystem.instance == null || WorldGenerator.instance == null)
            {
                return;
            }

            long uid = ZNet.instance.GetWorldUID();
            bool loadedNow = _siteWorld != uid || !_siteFileLoaded;
            if (loadedNow)
            {
                ReadSites(uid);
            }

            if (!_sitesDirty)
            {
                return;
            }

            _sitesDirty = false;
            var previous = Sites.ToArray();
            var next = CollectSites(previous);
            bool changed = previous.Length != next.Count || next.Any(s => !previous.Contains(s));
            Sites.Clear();
            Sites.AddRange(next.OrderBy(s => s.Name, StringComparer.Ordinal).ThenBy(s => s.Center.x).ThenBy(s => s.Center.z));
            if (!changed)
            {
                if (loadedNow)
                {
                    RefreshTerrain(Sites);
                }

                return;
            }
            SaveSites();
            RefreshTerrain(previous.Concat(Sites));
            TerrainChanged?.Invoke();
        }

        private static List<Site> CollectSites(Site[] previous)
        {
            var next = new List<Site>();
            List<ZDO> proxies = null;
            foreach (var instance in ZoneSystem.instance.GetLocationList())
            {
                Definition definition = Find(instance.m_location);
                if (definition == null)
                {
                    continue;
                }

                if (next.Count >= MaxRecords)
                {
                    _log.LogError("Location terrain record limit reached");
                    break;
                }
                Vector3 center = instance.m_position;
                Site old = Array.Find(previous, s => s.Name == definition.Name && SamePoint(s.Center, center));
                if (old != null)
                {
                    next.Add(old);
                    continue;
                }
                var natural = new NaturalTerrain(WorldGenerator.instance);
                if (instance.m_placed)
                {
                    proxies ??= CollectProxies();
                    center = ResolveCenter(definition.Name, center, proxies);
                }
                else if (definition.SmoothTerrain)
                {
                    natural.PlatformRange(center, definition.PlatformRadius, out float minimum, out float maximum);
                    center.y = Mathf.Max(ZoneSystem.instance.m_waterLevel + Mathf.Max(0f, instance.m_location.m_minAltitude), (minimum + maximum) * .5f);
                }
                var site = new Site
                {
                    Name = definition.Name,
                    Center = center,
                    PlatformRadius = definition.PlatformRadius,
                    ProtectionRadius = definition.NoBuild ? definition.ProtectionRadius : 0f,
                    Clear = definition.ClearVegetation,
                    Smooth = definition.SmoothTerrain
                };
                if (site.Smooth)
                {
                    site.BlendProfile = BlendProfile.Calculate(center, site.PlatformRadius, TargetGradient, MaximumBlend, natural);
                    ReportBlend(center, site.PlatformRadius, site.BlendProfile);
                }
                next.Add(site);
            }

            return next;
        }

        private static List<ZDO> CollectProxies()
        {
            var proxies = new List<ZDO>();
            int index = 0;
            bool complete;

            do
            {
                complete = ZDOMan.instance.GetAllZDOsWithPrefabIterative(
                    ZoneSystem.instance.m_locationProxyPrefab.name,
                    proxies, ref index);
            }
            while (!complete);

            return proxies;
        }

        private static Vector3 ResolveCenter(string name, Vector3 center, List<ZDO> proxies)
        {
            // Existing locations store their original Y, while proxies store the actual placement Y.
            ZDO proxy = proxies.Find(z =>
                z.GetInt(ZDOVars.s_location) == name.GetStableHashCode() &&
                SamePoint(z.GetPosition(), center));

            if (proxy != null)
            {

                return proxy.GetPosition();
            }

            _log.LogWarning($"Location proxy missing for terrain migration: {name}");
            return center;
        }

        private static void ReadSites(long uid)
        {
            Sites.Clear();
            _siteWorld = uid;
            _siteFileLoaded = true;
            _sitesDirty = true;

            try
            {
                if (File.Exists(SitePath))
                {
                    Sites.AddRange(Decode(new ZPackage(File.ReadAllBytes(SitePath))));
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning($"Could not read saved location terrain: {ex.Message}");
            }
        }

        private static void SaveSites()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SitePath));
                string temp = SitePath + ".tmp";

                var packet = new ZPackage();
                Encode(packet);

                using (var stream = new FileStream(temp, FileMode.Create,
                    FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = packet.GetArray();
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }

                if (File.Exists(SitePath))
                {
                    File.Replace(temp, SitePath, SitePath + ".bak");
                }
                else
                {
                    File.Move(temp, SitePath);
                }
            }
            catch (Exception ex)
            {
                _log.LogError($"Could not save location terrain: {ex.Message}");
            }
        }

        private static void Encode(ZPackage packet)
        {
            packet.Write(TerrainFormat);
            packet.Write(Sites.Count);
            foreach (Site site in Sites)
            {
                packet.Write(site.Name);
                packet.Write(site.Center);
                packet.Write(site.PlatformRadius);
                packet.Write(site.ProtectionRadius);
                packet.Write(site.Clear);
                packet.Write(site.Smooth);
                float[] widths = site.BlendProfile?.GetWidths() ?? Array.Empty<float>();
                packet.Write(widths.Length);
                foreach (float width in widths)
                {
                    packet.Write(width);
                }
            }
        }

        private static List<Site> Decode(ZPackage packet)
        {
            if (packet.ReadInt() != TerrainFormat)
            {

                throw new InvalidDataException("Unsupported location terrain format");
            }

            int count = packet.ReadInt();
            if (count < 0 || count > MaxRecords)
            {

                throw new InvalidDataException("Invalid location terrain count");
            }

            var result = new List<Site>(count);
            for (int i = 0; i < count; i++)
            {
                var site = new Site
                {
                    Name = packet.ReadString(),
                    Center = packet.ReadVector3(),
                    PlatformRadius = packet.ReadSingle(),
                    ProtectionRadius = packet.ReadSingle(),
                    Clear = packet.ReadBool(),
                    Smooth = packet.ReadBool()
                };
                if (site.Name.Length > 200 || !Finite(site.Center.x) || !Finite(site.Center.y) || !Finite(site.Center.z) ||
                    !(site.PlatformRadius > 0f && site.PlatformRadius <= 250f) || !(site.ProtectionRadius >= 0f && site.ProtectionRadius <= 400f))
                {

                    throw new InvalidDataException("Invalid location terrain footprint");
                }

                site.BlendProfile = DecodeProfile(packet, site.Smooth);
                result.Add(site);
            }
            return result;
        }

        private static BlendProfile DecodeProfile(ZPackage packet, bool smooth)
        {
            int length = packet.ReadInt();

            if (smooth ? length < BlendProfile.MinimumDirections || length > BlendProfile.MaximumDirections : length != 0)
            {

                throw new InvalidDataException("Invalid blend profile length");
            }

            if (!smooth)
            {

                return null;
            }

            var widths = new float[length];

            for (int i = 0; i < length; i++)
            {
                widths[i] = packet.ReadSingle();

                if (!(widths[i] > 0f && widths[i] <= 150.01f))
                {

                    throw new InvalidDataException("Invalid blend width");
                }
            }

            return new BlendProfile(widths, 0);
        }

        public static void WriteTerrain(ZPackage packet)
        {
            EnsureSites();
            Encode(packet);
        }

        public static void ReadTerrain(ZPackage packet)
        {
            var next = Decode(packet);
            if (packet.GetPos() != packet.Size())
            {

                throw new InvalidDataException("Unexpected terrain data");
            }

            var previous = Sites.ToArray();
            Sites.Clear();
            Sites.AddRange(next);
            RefreshTerrain(previous.Concat(Sites));
        }

        private static void RefreshTerrain(IEnumerable<Site> affected)
        {
            Site[] areas = affected.ToArray();
            foreach (Heightmap map in Heightmap.GetAllHeightmaps().ToArray())
            {

                if (map != null && areas.Any(site => Intersects(map, site)))
                {
                    map.Poke(1);
                }
            }
        }

        private static bool Intersects(Heightmap map, Site site)
        {
            Vector3 point = map.transform.position;
            float half = map.m_width * map.m_scale * .5f;
            return Mathf.Abs(point.x - site.Center.x) <= half + site.OuterRadius && Mathf.Abs(point.z - site.Center.z) <= half + site.OuterRadius;
        }

        [HarmonyPatch(typeof(ZNet), "ServerLoadWorld")]
        private static class LoadSites
        {
            [HarmonyPostfix]
            private static void Postfix() => EnsureSites();
        }

        [HarmonyPatch(typeof(ZoneSystem), "RegisterLocation")]
        private static class DirtySites
        {
            [HarmonyPostfix]
            private static void Postfix(ZoneSystem.ZoneLocation location)
            {
                if (Find(location) != null)
                {

                    _sitesDirty = true;
                }
            }
        }

        [HarmonyPatch(typeof(ZoneSystem), "ClearNonPlacedLocations")]
        private static class ClearSites
        {
            [HarmonyPostfix]
            private static void Postfix() => _sitesDirty = true;
        }

        [HarmonyPatch(typeof(ZoneSystem), "RemoveUnplacedLocations")]
        private static class RemovedSites
        {
            [HarmonyPostfix]
            private static void Postfix(ZoneSystem.ZoneLocation location)
            {
                if (Find(location) != null)
                {

                    _sitesDirty = true;
                }
            }
        }

        [HarmonyPatch(typeof(ZoneSystem), "SpawnZone")]
        private static class PrepareSites
        {
            [HarmonyPrefix]
            private static void Prefix() => EnsureSites();
        }

        [HarmonyPatch(typeof(ZoneSystem), "OnDestroy")]
        private static class ResetSites
        {
            [HarmonyPrefix]
            private static void Prefix()
            {
                Sites.Clear();
                _siteWorld = 0;
                _siteFileLoaded = false;
                _sitesDirty = true;
            }
        }

        [HarmonyPatch(typeof(Location), nameof(Location.IsInsideNoBuildLocation))]
        private static class Protection
        {
            [HarmonyPostfix]
            private static void Postfix(Vector3 point, ref bool __result)
            {
                if (!__result)
                {

                    __result = Sites.Any(site => site.ProtectionRadius > 0f && Inside(point, site.Center, site.ProtectionRadius));
                }
            }
        }
    }
}
