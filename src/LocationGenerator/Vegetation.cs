using System;
using HarmonyLib;
using UnityEngine;

namespace ValeriusLocationGenerator
{
    public static partial class Generator
    {
        private static bool _placingVegetation;

        [HarmonyPatch(typeof(ZoneSystem), "PlaceVegetation")]
        private static class VegetationScope
        {
            private static void Prefix(out bool __state)
            {
                __state = _placingVegetation;
                _placingVegetation = true;
            }

            private static Exception Finalizer(Exception __exception, bool __state)
            {
                _placingVegetation = __state;
                return __exception;
            }
        }

        [HarmonyPatch(typeof(ZoneSystem), "InsideClearArea")]
        private static class VegetationCheck
        {
            private static void Postfix(Vector3 point, ref bool __result)
            {
                if (__result || !_placingVegetation)
                    return;
                foreach (Site site in Sites)
                {
                    if (!site.Clear || !Inside(point, site.Center, site.Radius))
                        continue;
                    __result = true;
                    return;
                }
            }
        }
    }
}
