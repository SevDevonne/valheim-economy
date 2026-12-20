using ValeriusLocationGenerator;
using HarmonyLib;
using UnityEngine;

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Reflection;

    // Apply merchant restrictions only to marked instances; never change their source prefabs.
    internal static class StallBehaviour
    {
        internal const string StructureKey = "yamm_stall";
        [HarmonyPatch(typeof(Piece), nameof(Piece.GetAllComfortPiecesInRadius))]
        private static class Comfort
        {
            [HarmonyPostfix]
            private static void Postfix(List<Piece> pieces) => pieces.RemoveAll(piece => piece != null && Structures.IsManaged(piece, StructureKey));
        }

        private static readonly System.Type[] DecorativeTypes =
        {
            typeof(Container), typeof(ItemStand), typeof(ArmorStand), typeof(Bed), typeof(Fireplace), typeof(Switch),
            typeof(ItemDrop), typeof(Pickable), typeof(PickableItem)
        };

        private static bool IsDecorative(Component component)
        {
            if (component == null || component is Switch && component.GetComponentInParent<ArmorStand>() == null)
            {
                return false;
            }

            if (Structures.IsManaged(component, StructureKey))
            {
                return true;
            }

            // Some interactive components are on a child of the managed network object.
            // Keep the check scoped to the merchant hierarchy or its persistent marker.
            for (Transform current = component.transform; current != null; current = current.parent)
            {
                if (Structures.IsManaged(current, StructureKey) || current.GetComponent<MerchantStallController>() != null)
                {
                    return true;
                }
            }

            return false;
        }

        [HarmonyPatch]
        private static class Decorative
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (var type in DecorativeTypes)
                {
                    foreach (string name in new[] { "Interact", "UseItem" })
                    {
                        MethodInfo method = AccessTools.Method(type, name);
                        if (method != null && method.ReturnType == typeof(bool))
                        {
                            yield return method;
                        }
                    }
                }
            }

            [HarmonyPrefix]
            private static bool Prefix(Component __instance, ref bool __result)
            {
                if (!IsDecorative(__instance))
                {
                    return true;
                }

                __result = false;
                return false;
            }
        }

        [HarmonyPatch]
        private static class DecorativeHover
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (var type in DecorativeTypes)
                {
                    MethodInfo method = AccessTools.Method(type, "GetHoverText");
                    if (method != null && method.ReturnType == typeof(string))
                    {
                        yield return method;
                    }
                }
            }

            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Component __instance, ref string __result)
            {
                if (IsDecorative(__instance))
                {
                    __result = string.Empty;
                }
            }
        }

        [HarmonyPatch(typeof(ItemDrop), "CanPickup")]
        private static class DecorativePickup
        {
            [HarmonyPrefix]
            private static bool Prefix(ItemDrop __instance, ref bool __result)
            {
                if (!IsDecorative(__instance))
                {
                    return true;
                }

                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Fireplace), "CheckEnv")]
        private static class FireWeather
        {
            [HarmonyPrefix]
            private static bool Prefix(Fireplace __instance, ref bool ___m_blocked, ref bool ___m_wet)
            {
                if (!Structures.IsManaged(__instance, StructureKey))
                {
                    return true;
                }

                ___m_blocked = false;
                ___m_wet = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Fireplace), "UpdateFireplace")]
        private static class FireFuel
        {
            [HarmonyPrefix]
            private static void Prefix(Fireplace __instance)
            {
                ZNetView view = __instance.GetComponentInParent<ZNetView>();
                if (view == null || !Structures.IsManaged(__instance, StructureKey))
                {
                    return;
                }

                __instance.m_infiniteFuel = true;
                __instance.m_disableCoverCheck = true;
                __instance.m_canTurnOff = false;
                __instance.m_canRefill = false;
                if (!view.IsOwner())
                {
                    return;
                }

                ZDO zdo = view.GetZDO();
                if (zdo.GetInt(ZDOVars.s_state, 1) != 1)
                {
                    zdo.Set(ZDOVars.s_state, 1);
                }

                if (zdo.GetFloat(ZDOVars.s_fuel) != __instance.m_maxFuel)
                {
                    zdo.Set(ZDOVars.s_fuel, __instance.m_maxFuel);
                }
            }
        }

        [HarmonyPatch]
        private static class FireSpread
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(Fireplace), "UpdateIgnite");
                yield return AccessTools.Method(typeof(Fireplace), "UpdateSnowMelt");
            }
            [HarmonyPrefix]
            private static bool Prefix(Fireplace __instance) => !Structures.IsManaged(__instance, StructureKey);
        }
    }
}
