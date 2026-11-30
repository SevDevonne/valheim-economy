using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValeriusEconomy
{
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

        /// <summary>
        /// Restores the captured paint through owned terrain compilers, leaving heights and empty cells unchanged.
        /// </summary>
        internal static bool Apply(PaintSnapshot snapshot, Transform root, Vector3 offset)
        {
            if (snapshot == null)
                return true;
            if (Modified == null || Mask == null || Snow == null || Load == null || Save == null)
            {
                if (!_warned)
                {
                    _warned = true;
                    Plugin.Log.LogWarning(Diagnostics.Message(Diagnostic.TerrainPaintApiMissing));
                }
                return false;
            }
            if (ZoneSystem.instance == null)
                return false;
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
                for (int x = first.x; x <= last.x; x++)
                {
                    var zone = new Vector2s(x, z);
                    if (!ZoneSystem.instance.IsZoneLoaded(zone))
                        return false;
                    Heightmap map = Heightmap.FindHeightmap(ZoneSystem.GetZonePos(zone));
                    if (map == null || map.IsDistantLod || map.GetPaintMask() == null)
                        return false;
                    var patch = new Patch { Map = map };
                    int pitch = map.m_width + 1;
                    for (int row = 0; row < pitch; row++)
                        for (int col = 0; col < pitch; col++)
                        {
                            Vector3 point = map.VertexMaskToWorld(col, row);
                            Color? color = snapshot.Sample(inverse * (point - center));
                            if (color.HasValue)
                                patch.Colors.Add(row * pitch + col, color.Value);
                        }
                    if (patch.Colors.Count > 0)
                        patches.Add(patch);
                }
            // All affected compilers must be ready and locally owned before any paint is changed.
            foreach (Patch patch in patches)
            {
                patch.Compiler = patch.Map.GetAndCreateTerrainCompiler();
                if (patch.Compiler == null)
                    return false;
                ZNetView view = patch.Compiler.GetComponent<ZNetView>();
                if (view == null || !view.IsValid())
                    return false;
                if (!view.HasOwner())
                    view.ClaimOwnership();
                if (!patch.Compiler.IsOwner())
                    return false;
                Load.Invoke(patch.Compiler, null);
                int length = (patch.Map.m_width + 1) * (patch.Map.m_width + 1);
                if (!(Modified.GetValue(patch.Compiler) is bool[] modified) || modified.Length != length ||
                    !(Mask.GetValue(patch.Compiler) is Color[] mask) || mask.Length != length ||
                    !(Snow.GetValue(patch.Compiler) is bool[] snow) || snow.Length != length)
                    return false;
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
                // Full serialization avoids the paint-only hash shortcut and retains existing height data.
                Save.Invoke(patch.Compiler, new object[] { false });
                patch.Map.Poke(1, true);
                if (ClutterSystem.instance != null)
                    ClutterSystem.instance.ResetGrass(patch.Map.transform.position, patch.Map.m_width * patch.Map.m_scale / 2f);
            }
            return true;
        }
    }
}
