using System;
using HarmonyLib;
using UnityEngine;

namespace ValeriusEconomy
{
    internal static class MerchantWear
    {
        private static bool _warned;

        internal static bool IsEconomyPrefab(string name) => name != null &&
            (name.StartsWith(Prefabs.StallPrefix, StringComparison.Ordinal) ||
             name.StartsWith(Prefabs.MerchantPrefix, StringComparison.Ordinal) ||
             name == MailboxUnlock.PrefabName || name == Prefabs.Leaderboard);

        internal static void Strip(GameObject root)
        {
            foreach (WearNTear wear in root.GetComponentsInChildren<WearNTear>(true))
            {
                if (wear == null)
                    continue;
                RestoreVisual(wear);
                UnityEngine.Object.DestroyImmediate(wear);
            }
        }

        private static void RestoreVisual(WearNTear wear)
        {
            if (wear.m_new == null)
                return;
            if (wear.m_worn != null && wear.m_worn != wear.m_new &&
                wear.m_worn != wear.gameObject && wear.m_worn.transform.IsChildOf(wear.transform) &&
                !wear.m_new.transform.IsChildOf(wear.m_worn.transform))
                wear.m_worn.SetActive(false);
            if (wear.m_broken != null && wear.m_broken != wear.m_new &&
                wear.m_broken != wear.gameObject && wear.m_broken.transform.IsChildOf(wear.transform) &&
                !wear.m_new.transform.IsChildOf(wear.m_broken.transform))
                wear.m_broken.SetActive(false);
            if (wear.m_new != wear.gameObject && wear.m_new.transform.IsChildOf(wear.transform))
                wear.m_new.SetActive(true);
        }

        private static bool IsEconomyObject(Component component)
        {
            for (Transform node = component.transform; node != null; node = node.parent)
            {
                if (node.GetComponent<MerchantStallController>() != null ||
                    node.GetComponent<MerchantTerminal>() != null ||
                    node.GetComponent<MailboxTerminal>() != null ||
                    node.GetComponent<LeaderboardTerminal>() != null)
                    return true;
            }
            return false;
        }

        // Recheck the actual network prefab before saved ZDOs are instantiated.
        [HarmonyPatch(typeof(ZNetScene), "CreateObject")]
        private static class Restore
        {
            private static void Prefix(ZNetScene __instance, ZDO zdo)
            {
                GameObject prefab = __instance.GetPrefab(zdo.GetPrefab());
                if (prefab != null && IsEconomyPrefab(prefab.name))
                    Strip(prefab);
            }
        }

        // A late-added component must not register with WearNTear's global update list.
        [HarmonyPatch(typeof(WearNTear), "Awake")]
        private static class Initialize
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(WearNTear __instance)
            {
                if (!IsEconomyObject(__instance))
                    return true;
                RestoreVisual(__instance);
                __instance.enabled = false;
                UnityEngine.Object.Destroy(__instance);
                if (!_warned)
                {
                    _warned = true;
                    Plugin.Log.LogWarning(Diagnostics.Message(Diagnostic.UnexpectedWearRemoved, __instance.name));
                }
                return false;
            }
        }

        [HarmonyPatch(typeof(WearNTear), "Start")]
        private static class Start
        {
            private static bool Prefix(WearNTear __instance) => !IsEconomyObject(__instance);
        }

        [HarmonyPatch(typeof(WearNTear), nameof(WearNTear.Damage))]
        private static class Damage
        {
            private static bool Prefix(WearNTear __instance) => !IsEconomyObject(__instance);
        }
    }
}
