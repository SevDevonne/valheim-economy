using System;
using HarmonyLib;
using UnityEngine;

namespace ValeriusLocationGenerator
{
    public static partial class Generator
    {
        private sealed class PlacementContext
        {
            internal readonly Definition Definition;
            internal readonly Vector3 Point;

            internal PlacementContext(Definition definition, Vector3 point)
            {
                Definition = definition;
                Point = point;
            }
        }

        private static PlacementContext _placement;

        [HarmonyPatch(typeof(ZoneSystem), "SpawnLocation")]
        private static class Placement
        {
            [HarmonyPriority(Priority.Last)]
            private static void Prefix(ZoneSystem.ZoneLocation location,
                ref Vector3 pos, ZoneSystem.SpawnMode mode, out PlacementContext __state)
            {
                __state = _placement;
                _placement = null;
                Definition definition = Find(location);
                if (definition == null)
                    return;
                location.m_prefab.Load();
                try
                {
                    GameObject asset = location.m_prefab.Asset;
                    if (asset == null)
                        return;
                    definition.PrepareAsset?.Invoke(asset);
                    if (mode == ZoneSystem.SpawnMode.Client)
                        return;
                    Site site = FindSite(definition.Name, pos);
                    if (site != null && site.Smooth)
                        pos.y = site.Center.y;
                    else
                        pos.y = Sample(pos);
                    SetPlacement(definition, pos, asset);
                }
                finally { location.m_prefab.Release(); }
            }

            private static float Sample(Vector3 point)
            {
                if (TryGround(point, out float height) && !float.IsNaN(height) && !float.IsInfinity(height))
                    return height;
                return WorldGenerator.instance.GetHeight(point);
            }

            private static void SetPlacement(Definition definition, Vector3 point, GameObject asset)
            {
                _placement = new PlacementContext(definition, point);
                if (definition.IsAnchor == null)
                    return;
                foreach (ZNetView view in asset.GetComponentsInChildren<ZNetView>(true))
                {
                    if (!definition.IsAnchor(view.gameObject))
                        continue;
                    view.transform.localPosition = Vector3.zero;
                    view.transform.localRotation = Quaternion.identity;
                    view.transform.localScale = Vector3.one;
                    definition.PrepareAsset?.Invoke(view.gameObject);
                }
            }

            private static Exception Finalizer(Exception __exception, PlacementContext __state)
            {
                _placement = __state;
                return __exception;
            }
        }

        [HarmonyPatch(typeof(ZNetView), "Awake")]
        private static class Anchor
        {
            private static void Postfix(ZNetView __instance)
            {
                PlacementContext context = _placement;
                if (context == null || context.Definition.IsAnchor == null ||
                    !context.Definition.IsAnchor(__instance.gameObject))
                    return;
                ZDO zdo = __instance.GetZDO();
                if (zdo == null || !zdo.IsOwner())
                    return;
                __instance.transform.position = context.Point;
                zdo.SetPosition(context.Point);
                if (!string.IsNullOrEmpty(context.Definition.GeneratedKey))
                    zdo.Set(context.Definition.GeneratedKey, true);
            }
        }

    }
}
