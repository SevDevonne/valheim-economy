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
        private static readonly List<Site> Sites = new List<Site>();
        private static long _siteWorld;
        private static bool _sitesDirty = true;
        private static bool _siteFileLoaded;
        public static event Action TerrainChanged;

        private sealed class Site
        {
            internal string Name;
            internal Vector3 Center;
            internal float Radius, Protection;
            internal bool Clear, Smooth;
            internal BlendProfile Profile;
            internal float Outer => Mathf.Max(Protection, Radius + (Profile?.Maximum ?? 0f));
        }

        private static bool SamePoint(Vector3 a, Vector3 b) => a.x == b.x && a.z == b.z;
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
                return;
            long uid = ZNet.instance.GetWorldUID();
            bool loadedNow = _siteWorld != uid || !_siteFileLoaded;
            if (loadedNow)
            {
                Sites.Clear();
                _siteWorld = uid;
                _siteFileLoaded = true;
                _sitesDirty = true;
                try
                {
                    if (File.Exists(SitePath))
                        Sites.AddRange(Decode(new ZPackage(File.ReadAllBytes(SitePath))));
                }
                catch (Exception ex) { _log.LogWarning(string.Format("Could not read saved location terrain: {0}", ex.Message)); }
            }
            if (!_sitesDirty)
                return;
            _sitesDirty = false;
            var previous = Sites.ToArray();
            var next = new List<Site>();
            List<ZDO> proxies = null;
            foreach (var instance in ZoneSystem.instance.GetLocationList())
            {
                Definition definition = Find(instance.m_location);
                if (definition == null)
                    continue;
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
                    // Existing world locations store their original Y, while the proxy stores the actual placement Y.
                    if (proxies == null)
                    {
                        proxies = new List<ZDO>();
                        int index = 0;
                        while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(ZoneSystem.instance.m_locationProxyPrefab.name, proxies, ref index))
                        {
                        }
                    }
                    ZDO proxy = proxies.Find(z => z.GetInt(ZDOVars.s_location) == definition.Name.GetStableHashCode() && SamePoint(z.GetPosition(), center));
                    if (proxy != null)
                        center = proxy.GetPosition();
                    else
                        _log.LogWarning(string.Format("Location proxy missing for terrain migration: {0}", definition.Name));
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
                    Radius = definition.PlatformRadius,
                    Protection = definition.NoBuild ? definition.ProtectionRadius : 0f,
                    Clear = definition.ClearVegetation,
                    Smooth = definition.SmoothTerrain
                };
                if (site.Smooth)
                {
                    site.Profile = BlendProfile.Calculate(center, site.Radius, TargetGradient, MaximumBlend, natural);
                    ReportBlend(center, site.Radius, site.Profile);
                }
                next.Add(site);
            }
            bool changed = previous.Length != next.Count || next.Any(s => !previous.Contains(s));
            Sites.Clear();
            Sites.AddRange(next.OrderBy(s => s.Name, StringComparer.Ordinal).ThenBy(s => s.Center.x).ThenBy(s => s.Center.z));
            if (!changed)
            {
                if (loadedNow)
                    RefreshTerrain(Sites);
                return;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SitePath));
                string temp = SitePath + ".tmp";
                var packet = new ZPackage();
                Encode(packet);
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = packet.GetArray();
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(SitePath))
                    File.Replace(temp, SitePath, SitePath + ".bak");
                else
                    File.Move(temp, SitePath);
            }
            catch (Exception ex) { _log.LogError(string.Format("Could not save location terrain: {0}", ex.Message)); }
            RefreshTerrain(previous.Concat(Sites));
            TerrainChanged?.Invoke();
        }

        private static void Encode(ZPackage packet)
        {
            packet.Write(TerrainFormat);
            packet.Write(Sites.Count);
            foreach (Site site in Sites)
            {
                packet.Write(site.Name);
                packet.Write(site.Center);
                packet.Write(site.Radius);
                packet.Write(site.Protection);
                packet.Write(site.Clear);
                packet.Write(site.Smooth);
                float[] widths = site.Profile?.Widths ?? Array.Empty<float>();
                packet.Write(widths.Length);
                foreach (float width in widths)
                    packet.Write(width);
            }
        }

        private static List<Site> Decode(ZPackage packet)
        {
            if (packet.ReadInt() != TerrainFormat)
                throw new System.IO.InvalidDataException("Unsupported location terrain format");
            int count = packet.ReadInt();
            if (count < 0 || count > MaxRecords)
                throw new System.IO.InvalidDataException("Invalid location terrain count");
            var result = new List<Site>(count);
            for (int i = 0; i < count; i++)
            {
                var site = new Site
                {
                    Name = packet.ReadString(),
                    Center = packet.ReadVector3(),
                    Radius = packet.ReadSingle(),
                    Protection = packet.ReadSingle(),
                    Clear = packet.ReadBool(),
                    Smooth = packet.ReadBool()
                };
                if (site.Name.Length > 200 || !Finite(site.Center.x) || !Finite(site.Center.y) || !Finite(site.Center.z) ||
                    !(site.Radius > 0f && site.Radius <= 250f) || !(site.Protection >= 0f && site.Protection <= 400f))
                    throw new System.IO.InvalidDataException("Invalid location terrain footprint");
                int length = packet.ReadInt();
                if (site.Smooth ? length < 64 || length > 256 : length != 0)
                    throw new System.IO.InvalidDataException("Invalid blend profile length");
                if (site.Smooth)
                {
                    var widths = new float[length];
                    for (int n = 0; n < length; n++)
                    {
                        widths[n] = packet.ReadSingle();
                        if (!(widths[n] > 0f && widths[n] <= 150.01f))
                            throw new System.IO.InvalidDataException("Invalid blend width");
                    }
                    site.Profile = new BlendProfile(widths, 0);
                }
                result.Add(site);
            }
            return result;
        }

        public static string DescribeTerrain(string name, Vector3 point)
        {
            EnsureSites();
            Site site = FindSite(name, point);
            if (site == null)
                return "No persistent footprint";
            return $"platform={site.Radius:0.0}m, Y={site.Center.y:0.00}, blend={(site.Profile?.Minimum ?? 0f):0.0} to {(site.Profile?.Maximum ?? 0f):0.0}m, no-build={site.Protection:0.0}m";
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
                throw new System.IO.InvalidDataException("Unexpected terrain data");
            var previous = Sites.ToArray();
            Sites.Clear();
            Sites.AddRange(next);
            RefreshTerrain(previous.Concat(Sites));
        }

        private static void RefreshTerrain(IEnumerable<Site> affected)
        {
            Site[] areas = affected.ToArray();
            foreach (Heightmap map in Heightmap.GetAllHeightmaps().ToArray())
                if (map != null && areas.Any(site => Intersects(map, site)))
                    map.Poke(1);
        }

        private static bool Intersects(Heightmap map, Site site)
        {
            Vector3 point = map.transform.position;
            float half = map.m_width * map.m_scale * .5f;
            return Mathf.Abs(point.x - site.Center.x) <= half + site.Outer && Mathf.Abs(point.z - site.Center.z) <= half + site.Outer;
        }

        [HarmonyPatch(typeof(ZNet), "ServerLoadWorld")]
        private static class LoadSites
        {
            private static void Postfix() => EnsureSites();
        }

        [HarmonyPatch(typeof(ZoneSystem), "RegisterLocation")]
        private static class DirtySites
        {
            private static void Postfix(ZoneSystem.ZoneLocation location)
            {
                if (Find(location) != null)
                    _sitesDirty = true;
            }
        }

        [HarmonyPatch(typeof(ZoneSystem), "ClearNonPlacedLocations")]
        private static class ClearSites
        {
            private static void Postfix() => _sitesDirty = true;
        }

        [HarmonyPatch(typeof(ZoneSystem), "RemoveUnplacedLocations")]
        private static class RemovedSites
        {
            private static void Postfix(ZoneSystem.ZoneLocation location)
            {
                if (Find(location) != null)
                    _sitesDirty = true;
            }
        }

        [HarmonyPatch(typeof(ZoneSystem), "SpawnZone")]
        private static class PrepareSites
        {
            private static void Prefix() => EnsureSites();
        }

        [HarmonyPatch(typeof(ZoneSystem), "OnDestroy")]
        private static class ResetSites
        {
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
            private static void Postfix(Vector3 point, ref bool __result)
            {
                if (!__result)
                    __result = Sites.Any(site => site.Protection > 0f && Inside(point, site.Center, site.Protection));
            }
        }
    }
}
