using System;
using System.Collections;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValeriusLocationGenerator
{
    public static partial class Generator
    {
        private static SelectionStats _selection;

        private sealed class SelectionStats
        {
            internal ZoneSystem.ZoneLocation Location;
            internal ZoneSystem System;
            internal bool PreferDense;
            internal float LargestRadius;
            internal HashSet<Vector2s> Generated;
            internal ZoneSystem.LocationInstance[] Managed;
            internal int DenseRejected;
        }

        [HarmonyPatch(typeof(ZoneSystem), "GenerateLocationsTimeSliced", new Type[]
        {
            typeof(ZoneSystem.ZoneLocation), typeof(System.Diagnostics.Stopwatch), typeof(ZPackage)
        })]
        private static class Selection
        {
            private static bool _creatingFallback;

            private static void Postfix(ZoneSystem __instance, ZoneSystem.ZoneLocation location,
                System.Diagnostics.Stopwatch timeSliceStopwatch, ZPackage iterationsPkg,
                MethodBase __originalMethod, ref IEnumerator __result)
            {
                if (!_creatingFallback)
                    __result = Scope(__instance, location, timeSliceStopwatch, iterationsPkg, __originalMethod, __result);
            }

            private static int Count(ZoneSystem system, ZoneSystem.ZoneLocation location)
            {
                int count = 0;
                foreach (var instance in system.GetLocationList())
                    if (instance.m_location != null && instance.m_location.m_prefabName == location.m_prefabName)
                        count++;
                return count;
            }

            private static IEnumerator Scope(ZoneSystem system, ZoneSystem.ZoneLocation location,
                System.Diagnostics.Stopwatch stopwatch, ZPackage iterations, MethodBase method, IEnumerator source)
            {
                var stats = CreateStats(system, location, true);
                try
                {
                    while (true)
                    {
                        bool next;
                        SelectionStats previous = _selection;
                        _selection = stats;
                        try
                        {
                            next = source.MoveNext();
                        }
                        finally { _selection = previous; }
                        if (!next)
                            break;
                        yield return source.Current;
                    }
                }
                finally { (source as IDisposable)?.Dispose(); }

                if (Find(location) == null)
                    yield break;
                int count = Count(system, location);
                if (count >= location.m_quantity || (location.m_unique && count > 0) || stats.DenseRejected == 0)
                    yield break;

                // Keep the original generation criteria as a fallback, without relaxing the user's settings.
                // Existing locations remain registered, so the native iterator only fills the missing quantity.
                iterations.SetPos(0);
                int firstPassIterations = iterations.ReadInt();
                var retryIterations = new ZPackage();
                IEnumerator retry;
                _creatingFallback = true;
                try
                {
                    retry = (IEnumerator)method.Invoke(system, new object[] { location, stopwatch, retryIterations });
                }
                finally { _creatingFallback = false; }
                try
                {
                    var fallback = CreateStats(system, location, false);
                    while (true)
                    {
                        bool next;
                        SelectionStats previous = _selection;
                        _selection = fallback;
                        try
                        {
                            next = retry.MoveNext();
                        }
                        finally { _selection = previous; }
                        if (!next)
                            break;
                        yield return retry.Current;
                    }
                }
                finally { (retry as IDisposable)?.Dispose(); }
                retryIterations.SetPos(0);
                iterations.SetPos(0);
                iterations.Write(firstPassIterations + retryIterations.ReadInt());
                iterations.SetPos(0);
                if (Count(system, location) < location.m_quantity)
                    _log.LogWarning(Diagnostics.Message(Diagnostic.LocationPlacementIncomplete, location.m_prefabName));
            }
        }

        [HarmonyPatch(typeof(WorldGenerator), nameof(WorldGenerator.GetTerrainDelta))]
        private static class Suitability
        {
            private static void Postfix(WorldGenerator __instance, Vector3 center, float radius, ref float delta)
            {
                SelectionStats stats = _selection;
                if (stats == null || radius != stats.Location.m_exteriorRadius)
                    return;
                ZoneSystem.ZoneLocation location = stats.Location;
                Definition definition = Find(location);
                if (delta > location.m_maxTerrainDelta || delta < location.m_minTerrainDelta)
                    return;
                if (Conflicts(stats, center, definition))
                {
                    delta = float.PositiveInfinity;
                    return;
                }
                if (definition == null || !stats.PreferDense)
                    return;

                // The preferred search area is independent of the native placement radius.
                // Sample each point in its own zone so biome interpolation remains valid.
                radius = definition.PlatformRadius + SuitabilityMargin;
                float limit = location.m_maxTerrainDelta;
                var terrain = new NaturalTerrain(__instance);
                float minimum = terrain.Sample(center.x, center.z);
                float maximum = minimum;

                bool Accept(float x, float z)
                {
                    float height = terrain.Sample(x, z);
                    minimum = Mathf.Min(minimum, height);
                    maximum = Mathf.Max(maximum, height);
                    return maximum - minimum <= limit;
                }

                const float spacing = 2f;
                int steps = Mathf.Max(1, Mathf.CeilToInt(radius / spacing));
                float step = radius / steps;
                int edges = Mathf.Max(8, Mathf.CeilToInt(2f * Mathf.PI * radius / spacing));
                for (int i = 0; i < edges; i++)
                {
                    float angle = i * 2f * Mathf.PI / edges;
                    if (!Accept(center.x + radius * Mathf.Cos(angle), center.z + radius * Mathf.Sin(angle)))
                    {
                        stats.DenseRejected++;
                        delta = maximum - minimum;
                        return;
                    }
                }
                for (int z = -steps; z <= steps; z++)
                {
                    for (int x = -steps; x <= steps; x++)
                    {
                        float dx = x * step;
                        float dz = z * step;
                        if (dx * dx + dz * dz > radius * radius)
                            continue;
                        if (!Accept(center.x + dx, center.z + dz))
                        {
                            stats.DenseRejected++;
                            delta = maximum - minimum;
                            return;
                        }
                    }
                }
                delta = Mathf.Max(delta, maximum - minimum);
            }
        }

    }
}
