using System;
using HarmonyLib;
using UnityEngine;

namespace ValeriusEconomy
{
    // Blocks the same gameplay inputs that vanilla modal interfaces block.
    [HarmonyPatch(typeof(Player), "TakeInput")]
    internal static class MerchantInputGuard
    {
        private static void Postfix(ref bool __result)
        {
            if (Plugin.IsInfoOpen)
                __result = false;
        }
    }

    // Allow movement while the Economy menu is open, but keep mouse look disabled.
    [HarmonyPatch(typeof(PlayerController), "TakeInput", new Type[] { typeof(bool) })]
    internal static class MerchantLookGuard
    {
        private static void Postfix(bool look, ref bool __result)
        {
            if (look && Plugin.GuardMenuCamera)
                __result = false;
        }
    }

    // Leave the camera fixed in world space until the menu closes.
    [HarmonyPatch(typeof(GameCamera), "UpdateCamera", new Type[] { typeof(float) })]
    internal static class MerchantCameraGuard
    {
        private static bool Prefix(float dt, ref float ___m_shakeIntensity)
        {
            if (!Plugin.GuardMenuCamera)
                return true;
            // UpdateCamera normally ages shake every frame; freezing it used to queue stale shake.
            ___m_shakeIntensity = Mathf.Max(0f, ___m_shakeIntensity - dt);
            return false;
        }
    }

    // Avoid per-frame Hide/Show contention with the game's mouse capture logic.
    [HarmonyPatch(typeof(GameCamera), "UpdateMouseCapture")]
    internal static class MerchantCursorGuard
    {
        private static bool Prefix()
        {
            if (!Plugin.IsInfoOpen)
                return true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return false;
        }
    }

    // Close on Escape without also opening the vanilla pause menu.
    [HarmonyPatch(typeof(Menu), "Update")]
    internal static class MerchantEscapeGuard
    {
        private static bool Prefix()
        {
            if (!Plugin.IsInfoOpen)
                return true;
            if (Input.GetKeyDown(KeyCode.Escape))
                Plugin.CloseInfo();
            return false;
        }
    }
}
