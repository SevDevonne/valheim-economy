using System.Collections.Generic;
using UnityEngine;

namespace ValeriusYAMM
{
    using global::HarmonyLib;
    using global::System.Reflection;

    internal static class StallPaint
    {
        private static readonly FieldInfo Modified = AccessTools.Field(typeof(TerrainComp), "m_modifiedPaint");
        private static readonly FieldInfo Mask = AccessTools.Field(typeof(TerrainComp), "m_paintMask");
        private static readonly FieldInfo Snow = AccessTools.Field(typeof(TerrainComp), "m_snowSettled");
        private static readonly MethodInfo Load = AccessTools.Method(typeof(TerrainComp), "CheckLoad");
        private static readonly MethodInfo Save = AccessTools.Method(typeof(TerrainComp), "Save", new[] { typeof(bool) });
        private static bool _warned;

        private sealed class Patch
        {
            internal Heightmap Map;
            internal TerrainComp Compiler;
            internal readonly Dictionary<int, Color> Colors = new Dictionary<int, Color>();
        }

        // Restores the captured paint through owned terrain compilers, leaving heights and empty cells unchanged.
        internal static bool Apply(PaintSnapshot snapshot, Transform root, Vector3 offset)
        {
            if (snapshot == null)
            {
                return true;
            }

            if (Modified == null || Mask == null || Snow == null || Load == null || Save == null)
            {
                if (!_warned)
                {
                    _warned = true;
                    Plugin.Log.LogWarning("Terrain paint restoration is unavailable: required TerrainComp members are missing.");
                }
                return false;
            }
            if (ZoneSystem.instance == null)
            {

                return false;
            }

            Vector3 center = snapshot.Center(root, offset);
            Quaternion rotation = snapshot.Rotation(root);
            Quaternion inverse = Quaternion.Inverse(rotation);
            Vector2 extent = snapshot.Extent;
            Vector3 xAxis = rotation * Vector3.right * extent.x;
            Vector3 zAxis = rotation * Vector3.forward * extent.y;
            Vector3 bounds = new Vector3(Mathf.Abs(xAxis.x) + Mathf.Abs(zAxis.x), 0f,
                Mathf.Abs(xAxis.z) + Mathf.Abs(zAxis.z));
            // Adjacent masks share border samples, including the half-cell outside a zone.
            Vector3 padding = new Vector3(1f, 0f, 1f);
            Vector2s first = ZoneSystem.GetZone(center - bounds - padding);
            Vector2s last = ZoneSystem.GetZone(center + bounds + padding);
            var patches = new List<Patch>();
            for (int z = first.y; z <= last.y; z++)
            {

                for (int x = first.x; x <= last.x; x++)
                {
                    var zone = new Vector2s(x, z);
                    if (!ZoneSystem.instance.IsZoneLoaded(zone))
                    {
                        return false;
                    }

                    Heightmap map = Heightmap.FindHeightmap(ZoneSystem.GetZonePos(zone));
                    if (map == null || map.IsDistantLod || map.GetPaintMask() == null)
                    {

                        return false;
                    }

                    var patch = new Patch { Map = map };
                    int pitch = map.m_width + 1;
                    for (int row = 0; row < pitch; row++)
                    {

                        for (int col = 0; col < pitch; col++)
                        {
                            Vector3 point = map.VertexMaskToWorld(col, row);
                            Color? color = snapshot.Sample(inverse * (point - center));
                            if (color.HasValue)
                            {
                                patch.Colors.Add(row * pitch + col, color.Value);
                            }
                        }
                    }

                    if (patch.Colors.Count > 0)
                    {
                        patches.Add(patch);
                    }
                }
            }
            // Require local ownership of every affected terrain compiler before painting.
            foreach (Patch patch in patches)
            {
                patch.Compiler = patch.Map.GetAndCreateTerrainCompiler();
                if (patch.Compiler == null)
                {
                    return false;
                }

                ZNetView view = patch.Compiler.GetComponent<ZNetView>();
                if (view == null || !view.IsValid())
                {
                    return false;
                }

                if (!view.HasOwner())
                {
                    view.ClaimOwnership();
                }

                if (!patch.Compiler.IsOwner())
                {
                    return false;
                }

                Load.Invoke(patch.Compiler, null);
                int length = (patch.Map.m_width + 1) * (patch.Map.m_width + 1);
                if (!(Modified.GetValue(patch.Compiler) is bool[] modified) || modified.Length != length ||
                    !(Mask.GetValue(patch.Compiler) is Color[] mask) || mask.Length != length ||
                    !(Snow.GetValue(patch.Compiler) is bool[] snow) || snow.Length != length)
                {
                    return false;
                }
            }
            foreach (Patch patch in patches)
            {
                var modified = (bool[])Modified.GetValue(patch.Compiler);
                var mask = (Color[])Mask.GetValue(patch.Compiler);
                var snow = (bool[])Snow.GetValue(patch.Compiler);
                foreach (var color in patch.Colors)
                {
                    modified[color.Key] = true;
                    mask[color.Key] = color.Value;
                    snow[color.Key] = false;
                }
                // Serialize fully to bypass the paint-only hash shortcut and preserve heights.
                Save.Invoke(patch.Compiler, new object[] { false });
                patch.Map.Poke(1, true);
                if (ClutterSystem.instance != null)
                {
                    ClutterSystem.instance.ResetGrass(patch.Map.transform.position, patch.Map.m_width * patch.Map.m_scale / 2f);
                }
            }
            return true;
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Globalization;
    using global::System;

    internal sealed class PaintSnapshot
    {
        private const string Header = "#TerrainPaint:";
        private readonly Vector3 _center;
        private readonly float _yaw;
        private readonly float _spacing;
        private readonly Color?[][] _rows;

        private PaintSnapshot(Vector3 center, float yaw, float spacing, Color?[][] rows)
        {
            _center = center;
            _yaw = yaw;
            _spacing = spacing;
            _rows = rows;
        }

        // Reads the optional Infinity Hammer paint grid without interpreting height or piece records.
        internal static PaintSnapshot Read(IEnumerable<string> lines)
        {
            string header = null;
            var rows = new List<Color?[]>();
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    if (header != null)
                    {
                        break;
                    }

                    if (line.StartsWith(Header, StringComparison.OrdinalIgnoreCase))
                    {
                        header = line.Substring(Header.Length);
                    }

                    continue;
                }
                if (header == null || line.Length == 0)
                {
                    continue;
                }

                string[] fields = line.Split(';');
                if (rows.Count > 0 && fields.Length != rows[0].Length)
                {
                    throw new System.FormatException("Invalid blueprint terrain paint snapshot.");
                }

                var row = new Color?[fields.Length];
                for (int x = 0; x < fields.Length; x++)
                {
                    if (string.IsNullOrWhiteSpace(fields[x]))
                    {
                        continue;
                    }

                    string[] channels = fields[x].Split(':');
                    if (channels.Length != 4)
                    {
                        throw new System.FormatException("Invalid blueprint terrain paint snapshot.");
                    }

                    row[x] = new Color(Number(channels[0]), Number(channels[1]), Number(channels[2]), Number(channels[3]));
                }
                rows.Add(row);
            }
            if (header == null)
            {
                return null;
            }

            string[] parts = header.Split(';');
            if (parts.Length != 3 || rows.Count == 0)
            {
                throw new System.FormatException("Invalid blueprint terrain paint snapshot.");
            }

            string[] center = parts[0].Split(',');
            if (center.Length != 3)
            {
                throw new System.FormatException("Invalid blueprint terrain paint snapshot.");
            }

            float spacing = Number(parts[2]);
            if (spacing <= 0f)
            {
                throw new System.FormatException("Invalid blueprint terrain paint snapshot.");
            }

            return new PaintSnapshot(new Vector3(Number(center[0]), Number(center[2]), Number(center[1])),
                Number(parts[1]), spacing, rows.ToArray());
        }

        private static float Number(string value)
        {
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ||
                float.IsNaN(number) || float.IsInfinity(number))
            {
                throw new System.FormatException("Invalid blueprint terrain paint snapshot.");
            }

            return number;
        }

        internal Vector3 Center(Transform root, Vector3 offset)
        {
            Quaternion capture = Quaternion.Euler(0f, _yaw, 0f);
            return root.position + Rotation(root) * (_center - capture * offset);
        }

        internal Quaternion Rotation(Transform root) => Quaternion.Euler(0f, root.eulerAngles.y - _yaw, 0f);

        internal Vector2 Extent => new Vector2(_rows[0].Length * _spacing / 2f, _rows.Length * _spacing / 2f);

        internal Color? Sample(Vector3 relative)
        {
            int x = Mathf.FloorToInt(relative.x / _spacing + _rows[0].Length / 2f);
            int z = Mathf.FloorToInt(relative.z / _spacing + _rows.Length / 2f);
            if (z < 0 || z >= _rows.Length || x < 0 || x >= _rows[0].Length)
            {
                return null;
            }

            return _rows[z][x];
        }
    }
}
