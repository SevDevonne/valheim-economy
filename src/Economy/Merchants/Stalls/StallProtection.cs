using HarmonyLib;
using UnityEngine;

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Reflection;

    // Apply merchant restrictions only to marked instances; never change their source prefabs.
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
            [HarmonyPrefix]
            private static bool Prefix(ZNetView ___m_nview) => ___m_nview == null || !StallInteractables.IsManaged(___m_nview.GetZDO());
        }

        [HarmonyPatch(typeof(Destructible), "RPC_Damage")]
        private static class DestructibleDamage
        {
            [HarmonyPrefix]
            private static bool Prefix(Destructible __instance) => !StallInteractables.IsManaged(__instance);
        }

        [HarmonyPatch(typeof(Piece), nameof(Piece.CanBeRemoved))]
        private static class Removal
        {
            [HarmonyPrefix]
            private static bool Prefix(Piece __instance, ref bool __result)
            {
                if (!StallInteractables.IsManaged(__instance))
                {

                    return true;
                }

                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Piece), nameof(Piece.GetAllComfortPiecesInRadius))]
        private static class Comfort
        {
            [HarmonyPostfix]
            private static void Postfix(List<Piece> pieces) => pieces.RemoveAll(piece => piece != null && StallInteractables.IsManaged(piece));
        }

        private static readonly System.Type[] DecorativeTypes =
        {
            typeof(Container), typeof(ItemStand), typeof(Bed), typeof(Fireplace), typeof(Switch)
        };

        private static bool IsDecorative(Component component)
        {
            if (component is Switch && component.GetComponentInParent<ArmorStand>() == null)
            {

                return false;
            }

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

                    yield return AccessTools.Method(type, "GetHoverText");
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

        [HarmonyPatch(typeof(Fireplace), "CheckEnv")]
        private static class FireWeather
        {
            [HarmonyPrefix]
            private static bool Prefix(Fireplace __instance, ref bool ___m_blocked, ref bool ___m_wet)
            {
                if (!StallInteractables.IsManaged(__instance))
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
                if (view == null || !StallInteractables.IsManaged(view.GetZDO()))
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
            private static bool Prefix(Fireplace __instance) => !StallInteractables.IsManaged(__instance);
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System;

    // Only the stall association and blueprint record identity are added to native pieces.
    internal static class StallInteractables
    {
        private const string Parent = "yamm_stall_parent";
        private const string Identity = "yamm_stall_function_id";
        private const string Range = "yamm_stall_function_range";
        private const string Retired = "yamm_stall_function_retired";
        private const string Record = "yamm_stall_blueprint_record";
        private const string Applied = "yamm_stall_applied_blueprint";

        internal sealed class Part
        {
            internal GameObject Prefab;
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal Vector3 Scale;
            internal string Record;
            internal BlueprintData Data;
        }

        private static bool Has<T>(GameObject source) where T : Component => source.GetComponentInChildren<T>(true) != null;

        internal static bool IsManaged(ZDO zdo) => zdo != null && !string.IsNullOrEmpty(zdo.GetString(Parent));
        internal static bool IsManaged(Component component)
        {
            ZNetView view = component.GetComponentInParent<ZNetView>();
            return view != null && IsManaged(view.GetZDO());
        }

        private static List<ZDO> Children(ZDO parent, string identity)
        {
            var nearby = new List<ZDO>();
            int range = Mathf.Max(1, parent.GetInt(Range, 1));
            ZDOMan.instance.FindSectorObjects(parent.GetSector(), new SimulationDistance(range, 0, true), nearby);
            nearby.RemoveAll(child => child == null || child.GetString(Parent) != identity);
            return nearby;
        }

        internal static void Reconcile(ZNetView view, List<Part> desired, string stamp)
        {
            if (view == null || !view.IsValid() || !view.IsOwner() || ZDOMan.instance == null || string.IsNullOrEmpty(stamp))
            {
                return;
            }

            ZDO parent = view.GetZDO();
            if (parent.GetString(Applied) == stamp)
            {
                return;
            }

            string identity = parent.GetString(Identity);
            if (string.IsNullOrEmpty(identity))
            {
                identity = Guid.NewGuid().ToString("N");
                parent.Set(Identity, identity);
            }
            int range = Mathf.Max(1, parent.GetInt(Range, 1));
            foreach (Part part in desired)
            {
                Vector3 delta = part.Position - parent.GetPosition();
                range = Mathf.Max(range, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.z)) / ZoneSystem.c_ZoneSize) + 1);
            }
            parent.Set(Range, range);
            List<ZDO> previous = Children(parent, identity);
            var existing = new Dictionary<string, Queue<ZDO>>(StringComparer.Ordinal);
            var keep = new HashSet<ZDO>();
            foreach (ZDO child in previous)
            {
                string record = child.GetString(Record);
                if (string.IsNullOrEmpty(record) || child.GetBool(Retired))
                {
                    continue;
                }

                if (!existing.TryGetValue(record, out Queue<ZDO> queue))
                {
                    existing[record] = queue = new Queue<ZDO>();
                }

                queue.Enqueue(child);
            }
            var missing = new List<Part>();
            foreach (Part part in desired)
            {
                int hash = part.Prefab.name.GetStableHashCode();
                if (existing.TryGetValue(part.Record, out Queue<ZDO> queue))
                {
                    ZDO match = null;
                    while (queue.Count > 0)
                    {
                        ZDO candidate = queue.Dequeue();
                        if (candidate.GetPrefab() != hash || (candidate.GetPosition() - part.Position).sqrMagnitude > .01f)
                        {
                            continue;
                        }

                        match = candidate;
                        break;
                    }
                    if (match != null)
                    {
                        keep.Add(match);
                        continue;
                    }
                }
                missing.Add(part);
            }
            bool finished = true;
            foreach (ZDO child in previous)
            {

                if (!keep.Contains(child) && !Retire(child, true))
                {
                    finished = false;
                }
            }

            if (!finished)
            {
                return;
            }

            foreach (Part part in missing)
            {
                int hash = part.Prefab.name.GetStableHashCode();
                ZNetView template = part.Prefab.GetComponent<ZNetView>();
                ZDO child = ZDOMan.instance.CreateNewZDO(part.Position, hash);
                child.Persistent = true;
                child.SetType(template.m_type);
                child.SetDistant(template.m_distant);
                child.SetPrefab(hash);
                child.SetRotation(part.Rotation);
                part.Data.Apply(child);
                child.Set(ZDOVars.s_scaleHash, part.Scale);
                child.Set(Parent, identity);
                child.Set(Record, part.Record);
            }
            parent.Set(Applied, stamp);
        }

        private static bool Retire(ZDO child, bool recover)
        {
            GameObject instance = ZNetScene.instance.FindInstance(child.m_uid);
            GameObject prefab = ZNetScene.instance.GetPrefab(child.GetPrefab());
            bool hasContents = prefab != null && (Has<Smelter>(prefab) || Has<CookingStation>(prefab) || Has<Fermenter>(prefab));
            if (recover && hasContents && instance == null && !child.GetBool(Retired))
            {

                return false;
            }

            child.SetOwner(ZDOMan.GetSessionID());
            if (recover && hasContents && !child.GetBool(Retired))
            {
                child.Set(Retired, true);
                foreach (MonoBehaviour component in instance.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (!(component is Smelter) && !(component is CookingStation) && !(component is Fermenter))
                    {
                        continue;
                    }

                    try
                    {
                        AccessTools.Method(component.GetType(), "DropAllItems", Type.EmptyTypes)?.Invoke(component, null);
                    }
                    catch (Exception ex) { Plugin.Log.LogWarning(string.Format("Stall machine contents could not be fully returned: {0}", ex.Message)); }
                }
            }
            child.Set(Retired, true);
            if (instance != null)
            {
                ZNetScene.instance.Destroy(instance);
            }
            else
            {

                ZDOMan.instance.DestroyZDO(child);
            }

            return true;
        }

        [HarmonyPatch(typeof(ZNetScene), "CreateObject")]
        private static class SkipRetired
        {
            [HarmonyPrefix]
            private static bool Prefix(ZDO zdo) => !IsManaged(zdo) || !zdo.GetBool(Retired);
        }

        [HarmonyPatch(typeof(ZDOMan), "HandleDestroyedZDO")]
        private static class Cleanup
        {
            [HarmonyPrefix]
            private static void Prefix(ZDOMan __instance, ZDOID uid)
            {
                if (ZNet.instance == null || !ZNet.instance.IsServer() || ZNetScene.instance == null)
                {
                    return;
                }

                ZDO parent = __instance.GetZDO(uid);
                if (parent == null)
                {
                    return;
                }

                string identity = parent.GetString(Identity);
                if (string.IsNullOrEmpty(identity))
                {
                    return;
                }

                foreach (ZDO child in Children(parent, identity))
                {

                    Retire(child, false);
                }
            }
        }

        // Some original prefabs do not enable native initial scale synchronization.
        [HarmonyPatch(typeof(ZNetView), "Awake")]
        private static class Scale
        {
            [HarmonyPostfix]
            private static void Postfix(ZNetView __instance)
            {
                ZDO zdo = __instance.GetZDO();
                if (IsManaged(zdo))
                {

                    __instance.transform.localScale = zdo.GetVec3(ZDOVars.s_scaleHash, __instance.transform.localScale);
                }
            }
        }
    }
}

namespace ValeriusYAMM
{
    using global::System;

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
                {
                    continue;
                }

                RestoreVisual(wear);
                UnityEngine.Object.DestroyImmediate(wear);
            }
        }

        private static void RestoreVisual(WearNTear wear)
        {
            if (wear.m_new == null)
            {
                return;
            }

            if (wear.m_worn != null && wear.m_worn != wear.m_new &&
                wear.m_worn != wear.gameObject && wear.m_worn.transform.IsChildOf(wear.transform) &&
                !wear.m_new.transform.IsChildOf(wear.m_worn.transform))
            {
                wear.m_worn.SetActive(false);
            }

            if (wear.m_broken != null && wear.m_broken != wear.m_new &&
                wear.m_broken != wear.gameObject && wear.m_broken.transform.IsChildOf(wear.transform) &&
                !wear.m_new.transform.IsChildOf(wear.m_broken.transform))
            {
                wear.m_broken.SetActive(false);
            }

            if (wear.m_new != wear.gameObject && wear.m_new.transform.IsChildOf(wear.transform))
            {
                wear.m_new.SetActive(true);
            }
        }

        private static bool IsEconomyObject(Component component)
        {
            for (Transform node = component.transform; node != null; node = node.parent)
            {
                if (node.GetComponent<MerchantStallController>() != null ||
                    node.GetComponent<MerchantTerminal>() != null ||
                    node.GetComponent<MailboxTerminal>() != null ||
                    node.GetComponent<LeaderboardTerminal>() != null)
                {

                    return true;
                }
            }
            return false;
        }

        // Recheck the actual network prefab before saved ZDOs are instantiated.
        [HarmonyPatch(typeof(ZNetScene), "CreateObject")]
        private static class Restore
        {
            [HarmonyPrefix]
            private static void Prefix(ZNetScene __instance, ZDO zdo)
            {
                GameObject prefab = __instance.GetPrefab(zdo.GetPrefab());
                if (prefab != null && IsEconomyPrefab(prefab.name))
                {

                    Strip(prefab);
                }
            }
        }

        // Keep late-added components out of WearNTear’s global update list.
        [HarmonyPatch(typeof(WearNTear), "Awake")]
        private static class Initialize
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(WearNTear __instance)
            {
                if (!IsEconomyObject(__instance))
                {

                    return true;
                }

                RestoreVisual(__instance);
                __instance.enabled = false;
                UnityEngine.Object.Destroy(__instance);
                if (!_warned)
                {
                    _warned = true;
                    Plugin.Log.LogWarning(string.Format("Removed unexpected runtime WearNTear from economy object: {0}", __instance.name));
                }
                return false;
            }
        }

        [HarmonyPatch(typeof(WearNTear), "Start")]
        private static class Start
        {
            [HarmonyPrefix]
            private static bool Prefix(WearNTear __instance) => !IsEconomyObject(__instance);
        }

        [HarmonyPatch(typeof(WearNTear), nameof(WearNTear.Damage))]
        private static class Damage
        {
            [HarmonyPrefix]
            private static bool Prefix(WearNTear __instance) => !IsEconomyObject(__instance);
        }
    }
}
