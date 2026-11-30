using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValeriusLocationGenerator
{
    public static partial class Generator
    {
        private static readonly System.Reflection.FieldInfo GeneratedZones = AccessTools.Field(typeof(ZoneSystem), "m_generatedZones");

        private static float Footprint(ZoneSystem.ZoneLocation location)
        {
            Definition definition = Find(location);
            return definition != null ? definition.ProtectionRadius : Mathf.Max(location.m_exteriorRadius, location.m_interiorRadius);
        }

        private static SelectionStats CreateStats(ZoneSystem system, ZoneSystem.ZoneLocation location, bool dense)
        {
            return new SelectionStats
            {
                System = system,
                Location = location,
                PreferDense = dense,
                LargestRadius = system.m_locations.Where(l => l != null).Select(Footprint).DefaultIfEmpty(Definition.MaximumPlacementRadius).Max(),
                Generated = (HashSet<Vector2s>)GeneratedZones.GetValue(system),
                Managed = system.GetLocationList().Where(l => Find(l.m_location) != null).ToArray()
            };
        }

        private static bool Conflicts(SelectionStats stats, Vector3 center, Definition definition)
        {
            float radius = Footprint(stats.Location);
            if (definition == null)
            {
                foreach (var existing in stats.Managed)
                    if (Inside(center, existing.m_position, radius + Footprint(existing.m_location)))
                        return true;
                return false;
            }

            // Check nearby native anchors as well as large footprints that extend into other zones.
            float reach = radius + stats.LargestRadius;
            Vector2s first = ZoneSystem.GetZone(center - new Vector3(reach, 0f, reach));
            Vector2s last = ZoneSystem.GetZone(center + new Vector3(reach, 0f, reach));
            for (int z = first.y; z <= last.y; z++)
                for (int x = first.x; x <= last.x; x++)
                {
                    var zone = new Vector2s(x, z);
                    if (stats.System.m_locationInstances.TryGetValue(zone, out var existing) && existing.m_location != null &&
                        Inside(center, existing.m_position, radius + Footprint(existing.m_location)))
                        return true;
                    if (radius <= definition.PlacementRadius || !stats.Generated.Contains(zone))
                        continue;
                    Vector3 zoneCenter = ZoneSystem.GetZonePos(zone);
                    float dx = Mathf.Max(0f, Mathf.Abs(center.x - zoneCenter.x) - 32f);
                    float dz = Mathf.Max(0f, Mathf.Abs(center.z - zoneCenter.z) - 32f);
                    if (dx * dx + dz * dz < radius * radius)
                        return true;
                }
            return false;
        }
    }
}
