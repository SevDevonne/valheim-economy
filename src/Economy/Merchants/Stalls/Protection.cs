using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValeriusEconomy
{
    // Apply merchant restrictions only to marked instances; never alter their source prefabs.
    internal static class StallProtection
    {
        [HarmonyPatch]
        private static class Wear
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(WearNTear), "UpdateWear");
                yield return AccessTools.Method(typeof(WearNTear), "RPC_Damage");
                yield return AccessTools.Method(typeof(WearNTear), "RPC_Remove");
            }
            private static bool Prefix(ZNetView ___m_nview) => ___m_nview == null || !StallInteractables.IsManaged(___m_nview.GetZDO());
        }

        [HarmonyPatch(typeof(Destructible), "RPC_Damage")]
        private static class DestructibleDamage
        {
            private static bool Prefix(Destructible __instance) => !StallInteractables.IsManaged(__instance);
        }

        [HarmonyPatch(typeof(Piece), nameof(Piece.CanBeRemoved))]
        private static class Removal
        {
            private static bool Prefix(Piece __instance, ref bool __result)
            {
                if (!StallInteractables.IsManaged(__instance))
                    return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Piece), nameof(Piece.GetAllComfortPiecesInRadius))]
        private static class Comfort
        {
            private static void Postfix(List<Piece> pieces) => pieces.RemoveAll(piece => piece != null && StallInteractables.IsManaged(piece));
        }

        private static readonly System.Type[] DecorativeTypes =
        {
            typeof(Container), typeof(ItemStand), typeof(Bed), typeof(Fireplace), typeof(Switch)
        };

        private static bool IsDecorative(Component component)
        {
            if (component is Switch && component.GetComponentInParent<ArmorStand>() == null)
                return false;
            return StallInteractables.IsManaged(component);
        }

        [HarmonyPatch]
        private static class Decorative
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (var type in DecorativeTypes)
                {
                    yield return AccessTools.Method(type, "Interact");
                    yield return AccessTools.Method(type, "UseItem");
                }
            }
            private static bool Prefix(Component __instance, ref bool __result)
            {
                if (!IsDecorative(__instance))
                    return true;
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
                    yield return AccessTools.Method(type, "GetHoverText");
            }

            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Component __instance, ref string __result)
            {
                if (IsDecorative(__instance))
                    __result = string.Empty;
            }
        }

        [HarmonyPatch(typeof(Fireplace), "CheckEnv")]
        private static class FireWeather
        {
            private static bool Prefix(Fireplace __instance, ref bool ___m_blocked, ref bool ___m_wet)
            {
                if (!StallInteractables.IsManaged(__instance))
                    return true;
                ___m_blocked = false;
                ___m_wet = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Fireplace), "UpdateFireplace")]
        private static class FireFuel
        {
            private static void Prefix(Fireplace __instance)
            {
                ZNetView view = __instance.GetComponentInParent<ZNetView>();
                if (view == null || !StallInteractables.IsManaged(view.GetZDO()))
                    return;
                __instance.m_infiniteFuel = true;
                __instance.m_disableCoverCheck = true;
                __instance.m_canTurnOff = false;
                __instance.m_canRefill = false;
                if (!view.IsOwner())
                    return;
                ZDO zdo = view.GetZDO();
                if (zdo.GetInt(ZDOVars.s_state, 1) != 1)
                    zdo.Set(ZDOVars.s_state, 1);
                if (zdo.GetFloat(ZDOVars.s_fuel) != __instance.m_maxFuel)
                    zdo.Set(ZDOVars.s_fuel, __instance.m_maxFuel);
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
            private static bool Prefix(Fireplace __instance) => !StallInteractables.IsManaged(__instance);
        }
    }
}
