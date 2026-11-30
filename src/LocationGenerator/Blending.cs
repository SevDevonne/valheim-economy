using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValeriusLocationGenerator
{
    // Sample the natural terrain, even when the neighbouring zone has not been loaded.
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

            // Spread large changes in transition width into neighbouring directions.
            // Never shorten a direction below the width found by its slope check.
            // A wider candidate can cross a new hill, so check the widened rays again.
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
                // Do not require a natural cliff to become flat at the join. Avoid creating
                // a slope steeper than the target or the original slope at that sample.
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
