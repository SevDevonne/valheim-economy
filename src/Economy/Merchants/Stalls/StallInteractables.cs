using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValeriusEconomy
{
    // Only the stall association and blueprint record identity are added to native pieces.
    internal static class StallInteractables
    {
        private const string Parent = "valerius_stall_parent";
        private const string Identity = "valerius_stall_function_id";
        private const string Range = "valerius_stall_function_range";
        private const string Retired = "valerius_stall_function_retired";
        private const string Record = "valerius_stall_blueprint_record";
        private const string Applied = "valerius_stall_applied_blueprint";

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
                return;
            ZDO parent = view.GetZDO();
            if (parent.GetString(Applied) == stamp)
                return;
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
                    continue;
                if (!existing.TryGetValue(record, out Queue<ZDO> queue))
                    existing[record] = queue = new Queue<ZDO>();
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
                            continue;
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
                if (!keep.Contains(child) && !Retire(child, true))
                    finished = false;
            if (!finished)
                return;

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
                return false;
            child.SetOwner(ZDOMan.GetSessionID());
            if (recover && hasContents && !child.GetBool(Retired))
            {
                child.Set(Retired, true);
                foreach (MonoBehaviour component in instance.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (!(component is Smelter) && !(component is CookingStation) && !(component is Fermenter))
                        continue;
                    try
                    {
                        AccessTools.Method(component.GetType(), "DropAllItems", Type.EmptyTypes)?.Invoke(component, null);
                    }
                    catch (Exception ex) { Plugin.Log.LogWarning(Diagnostics.Message(Diagnostic.StallContentsReturnFailed, ex.Message)); }
                }
            }
            child.Set(Retired, true);
            if (instance != null)
                ZNetScene.instance.Destroy(instance);
            else
                ZDOMan.instance.DestroyZDO(child);
            return true;
        }

        [HarmonyPatch(typeof(ZNetScene), "CreateObject")]
        private static class SkipRetired
        {
            private static bool Prefix(ZDO zdo) => !IsManaged(zdo) || !zdo.GetBool(Retired);
        }

        [HarmonyPatch(typeof(ZDOMan), "HandleDestroyedZDO")]
        private static class Cleanup
        {
            private static void Prefix(ZDOMan __instance, ZDOID uid)
            {
                if (ZNet.instance == null || !ZNet.instance.IsServer() || ZNetScene.instance == null)
                    return;
                ZDO parent = __instance.GetZDO(uid);
                if (parent == null)
                    return;
                string identity = parent.GetString(Identity);
                if (string.IsNullOrEmpty(identity))
                    return;
                foreach (ZDO child in Children(parent, identity))
                    Retire(child, false);
            }
        }

        // Some original prefabs do not enable native initial scale synchronization.
        [HarmonyPatch(typeof(ZNetView), "Awake")]
        private static class Scale
        {
            private static void Postfix(ZNetView __instance)
            {
                ZDO zdo = __instance.GetZDO();
                if (IsManaged(zdo))
                    __instance.transform.localScale = zdo.GetVec3(ZDOVars.s_scaleHash, __instance.transform.localScale);
            }
        }
    }
}
