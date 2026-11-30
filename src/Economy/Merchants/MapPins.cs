using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValeriusEconomy
{
    internal static class MapPins
    {
        private const string TraderLocation = "Vendor_BlackForest";
        private const string TraderSprite = "mapicon_trader";
        private static readonly Dictionary<string, string> Names = MerchantIdentity.Names()
            .ToDictionary(Prefabs.Location, MerchantIdentity.DisplayName, StringComparer.Ordinal);
        private static bool _missingIcon;
        private static bool _refreshing;
        private static Dictionary<Vector3, string> _locations;

        [HarmonyPatch(typeof(Minimap), "UpdateLocationPins")]
        private static class PinRefresh
        {
            private static void Prefix() => _refreshing = true;

            private static Exception Finalizer(Exception __exception)
            {
                _locations = null;
                _refreshing = false;
                return __exception;
            }
        }

        [HarmonyPatch(typeof(ZoneSystem), nameof(ZoneSystem.GetLocationIcons))]
        private static class LocationIcons
        {
            private static void Postfix(Dictionary<Vector3, string> icons)
            {
                if (_refreshing && _locations == null)
                    _locations = icons;
            }
        }

        [HarmonyPatch(typeof(Minimap), "GetLocationIcon")]
        private static class MerchantIcon
        {
            private static void Postfix(Minimap __instance, string name, ref Sprite __result)
            {
                if (__result != null || name == null || !Names.ContainsKey(name))
                    return;
                foreach (Minimap.LocationSpriteData location in __instance.m_locationIcons)
                {
                    if (location.m_icon == null)
                        continue;
                    if (location.m_name == TraderLocation || location.m_icon.name == TraderSprite)
                    {
                        __result = location.m_icon;
                        return;
                    }
                }
                if (_missingIcon)
                    return;
                _missingIcon = true;
                Plugin.Log.LogWarning(Diagnostics.Message(Diagnostic.TraderMapIconMissing));
            }
        }

        [HarmonyPatch(typeof(Minimap), nameof(Minimap.AddPin))]
        private static class MerchantLabel
        {
            private static void Prefix(Vector3 pos, Minimap.PinType type, ref string name, bool save)
            {
                // Native location pins are transient and initially unnamed. Label only our discovered locations.
                if (type != Minimap.PinType.None || save || !string.IsNullOrEmpty(name) ||
                    _locations == null)
                    return;
                if (_locations.TryGetValue(pos, out string location) && Names.TryGetValue(location, out string label))
                    name = label;
            }
        }
    }
}
