namespace ValeriusYAMM
{
    using global::HarmonyLib;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::System;
    using global::UnityEngine;

    internal static partial class MailLocations
    {
        private static readonly FieldInfo Objects = AccessTools.Field(typeof(ZDOMan), "m_objectsByID");
        private static readonly Dictionary<int, HashSet<ZDOID>> Index = CreateIndex();
        private static readonly int MailboxHash = MailboxUnlock.PrefabName.GetStableHashCode();
        private static ZDOMan _manager;
        private static bool _warned;
        private const float IndexRefreshSeconds = 2f;
        private static float _nextRefresh;

        private static Dictionary<int, HashSet<ZDOID>> CreateIndex()
        {
            var result = new Dictionary<int, HashSet<ZDOID>>();
            result.Add(MailboxUnlock.PrefabName.GetStableHashCode(), new HashSet<ZDOID>());
            foreach (string merchant in EconomyState.Types)
            {
                result.Add(Prefabs.Merchant(merchant).GetStableHashCode(), new HashSet<ZDOID>());
                result.Add(Prefabs.Merchant(merchant, true).GetStableHashCode(), new HashSet<ZDOID>());
                result.Add(Prefabs.Stall(merchant).GetStableHashCode(), new HashSet<ZDOID>());
            }
            return result;
        }

        private static void Clear()
        {
            _manager = null;
            _nextRefresh = 0f;
            foreach (var ids in Index.Values)
            {
                ids.Clear();
            }
        }

        private static bool EnsureIndex(bool refresh = false)
        {
            ZDOMan manager = ZDOMan.instance;
            if (manager == null)
            {
                return false;
            }

            if (_manager == manager && !refresh)
            {
                return true;
            }

            if (_manager == manager && Time.unscaledTime < _nextRefresh)
            {

                return false;
            }

            Clear();
            // Include unloaded zones and refresh when a lookup fails.
            var objects = Objects?.GetValue(manager) as IDictionary<ZDOID, ZDO>;
            if (objects == null)
            {
                if (!_warned)
                {
                    _warned = true;
                    Plugin.Log.LogError("Merchant and mailbox ZDO index unavailable; remote merchant interactions disabled.");
                }
                return false;
            }
            _manager = manager;
            _nextRefresh = Time.unscaledTime + IndexRefreshSeconds;
            foreach (ZDO zdo in objects.Values)
            {
                Track(zdo);
            }

            return true;
        }

        private static void Track(ZDO zdo)
        {
            if (zdo != null && zdo.IsValid() && Index.TryGetValue(zdo.GetPrefab(), out var ids))
            {
                ids.Add(zdo.m_uid);
            }
        }

        private static void Search(int hash, Vector3 origin, ref Vector3 result, ref float best, ref bool found)
        {
            if (!Index.TryGetValue(hash, out var ids))
            {
                return;
            }
            // Store IDs so moved or destroyed objects do not leave stale ZDO references.

            ids.RemoveWhere(id =>
            {
                ZDO zdo = _manager.GetZDO(id);
                return zdo == null || !zdo.IsValid() || zdo.GetPrefab() != hash;
            });
            foreach (ZDOID id in ids)
            {
                Vector3 point = _manager.GetZDO(id).GetPosition();
                float squared = (point - origin).sqrMagnitude;
                if (!(squared <= best))
                {
                    continue;
                }

                result = point;
                best = squared;
                found = true;
            }
        }

        internal static bool NearMailbox(Vector3 position, out Vector3 mailbox)
        {
            mailbox = Vector3.zero;
            if (!EnsureIndex())
            {

                return false;
            }

            float best = MerchantAccess.InteractionRangeSquared;
            bool found = false;
            Search(MailboxHash, position, ref mailbox, ref best, ref found);
            if (!found && EnsureIndex(refresh: true))
            {
                Search(MailboxHash, position, ref mailbox, ref best, ref found);
            }

            return found;
        }

        internal static bool NearestMerchant(string merchant, Vector3 position, out Vector3 target)
        {
            target = Vector3.zero;
            if (!EnsureIndex())
            {
                return false;
            }

            float best = float.PositiveInfinity;
            bool found = false;
            SearchMerchant(merchant, position, ref target, ref best, ref found);
            if (!found && EnsureIndex(refresh: true))
            {
                SearchMerchant(merchant, position, ref target, ref best, ref found);
            }

            if (found)
            {
                return true;
            }

            // Standalone development stations can also identify merchant sites.
            Search(Prefabs.Merchant(merchant, true).GetStableHashCode(), position, ref target, ref best, ref found);
            if (found)
            {
                return true;
            }

            // Generated locations remain recorded even before their stalls spawn.

            if (ZoneSystem.instance == null || ZNet.instance == null || !ZNet.instance.IsServer())
            {

                return false;
            }

            string name = Prefabs.Location(merchant);
            foreach (var location in ZoneSystem.instance.GetLocationList())
            {
                if (!location.m_placed || location.m_location == null || location.m_location.m_prefabName != name)
                {
                    continue;
                }

                float squared = (location.m_position - position).sqrMagnitude;
                if (!(squared <= best))
                {
                    continue;
                }

                target = location.m_position;
                best = squared;
                found = true;
            }
            return found;
        }

        private static void SearchMerchant(string merchant, Vector3 position, ref Vector3 target, ref float best, ref bool found)
        {
            Search(Prefabs.Merchant(merchant).GetStableHashCode(), position, ref target, ref best, ref found);
            Search(Prefabs.Stall(merchant).GetStableHashCode(), position, ref target, ref best, ref found);
        }

        internal static bool NearMerchantTerminal(string merchant, Vector3 position, bool development)
        {
            if (!MerchantIdentity.TryParse(merchant, out _) || !EnsureIndex())
            {
                return false;
            }

            Vector3 target = Vector3.zero;
            float best = MerchantAccess.InteractionRangeSquared;
            bool found = false;
            Search(Prefabs.Merchant(merchant, development).GetStableHashCode(), position, ref target, ref best, ref found);
            if (found)
            {

                return true;
            }

            return NearStall(merchant, Prefabs.Stall(merchant).GetStableHashCode(), position, development);
        }

        private static bool NearStall(string merchant, int hash, Vector3 position, bool development)
        {
            if (!Index.TryGetValue(hash, out var ids))
            {
                return false;
            }

            ids.RemoveWhere(id =>
            {
                ZDO record = _manager.GetZDO(id);
                return record == null || !record.IsValid() || record.GetPrefab() != hash;
            });
            foreach (ZDOID id in ids)
            {
                ZDO zdo = _manager.GetZDO(id);
                if (!((zdo.GetPosition() - position).sqrMagnitude <= MerchantAccess.SiteRangeSquared))
                {
                    continue;
                }

                ZNetView view = ZNetScene.instance == null ? null : ZNetScene.instance.FindInstance(zdo);
                MerchantStallController stall = view == null ? null : view.GetComponent<MerchantStallController>();
                if (stall != null && stall.HasLoadedStructure)
                {
                    if (stall.NearTerminal(position, development))
                    {
                        return true;
                    }

                    continue;
                }
                if (Plugin.State == null || !TerminalLayout.TryPosition(Plugin.State.FindMerchant(merchant), development, out Vector3 local))
                {
                    continue;
                }

                Vector3 terminal = zdo.GetPosition() + zdo.GetRotation() * local;
                if (MerchantAccess.NearUnloadedTerminal(position, terminal))
                {
                    return true;
                }
            }
            return false;
        }

        [HarmonyPatch(typeof(ZDO), nameof(ZDO.SetPrefab))]
        private static class Prefab
        {
            [HarmonyPostfix]
            private static void Postfix(ZDO __instance)
            {
                if (_manager != null && _manager == ZDOMan.instance)
                {

                    Track(__instance);
                }
            }
        }

        [HarmonyPatch(typeof(ZDO), nameof(ZDO.Deserialize))]
        private static class Incoming
        {
            [HarmonyPostfix]
            private static void Postfix(ZDO __instance)
            {
                if (_manager != null && _manager == ZDOMan.instance)
                {

                    Track(__instance);
                }
            }
        }

        [HarmonyPatch(typeof(ZDOMan), nameof(ZDOMan.Load))]
        private static class Loading
        {
            [HarmonyPrefix]
            private static void Prefix() => Clear();
        }

        [HarmonyPatch(typeof(ZDOMan), "HandleDestroyedZDO")]
        private static class Removed
        {
            [HarmonyPrefix]
            private static void Prefix(ZDOMan __instance, ZDOID uid)
            {
                if (_manager != __instance)
                {
                    return;
                }

                ZDO zdo = __instance.GetZDO(uid);
                if (zdo != null && Index.TryGetValue(zdo.GetPrefab(), out var ids))
                {

                    ids.Remove(uid);
                }
            }
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Linq;
    using global::System;
    using global::UnityEngine;

    internal static partial class MailLocations
    {
        internal static bool TryPeerPosition(ZNetPeer peer, out Vector3 position)
        {
            position = Vector3.zero;
            if (peer == null || ZDOMan.instance == null || peer.m_characterID.IsNone())
            {
                return false;
            }

            ZDO character = ZDOMan.instance.GetZDO(peer.m_characterID);
            if (character == null)
            {

                return false;
            }

            position = character.GetPosition();
            return true;
        }

        internal static string QuotePostage(EconomyState state, string merchant, Vector3 position,
            int minimumPostage, int postagePerKm, out float km, out int coins, bool restrictionsRemoved = false)
        {
            km = 0;
            coins = 0;
            string failure = CheckAccess(state, merchant, position, out var mailbox, out var target, restrictionsRemoved);
            if (failure != null)
            {

                return failure;
            }

            km = new Vector2(mailbox.x - target.x, mailbox.z - target.z).magnitude / 1000f;
            coins = Math.Max(minimumPostage, Mathf.CeilToInt(km * postagePerKm));
            return null;
        }

        // Checks remote access separately from postage and parcel capacity.
        internal static string CheckAccess(EconomyState state, string merchant, Vector3 position,
            out Vector3 mailbox, out Vector3 target, bool restrictionsRemoved = false)
        {
            mailbox = target = Vector3.zero;
            if (state == null)
            {

                return "World economy is still loading; retrying.";
            }

            if (!EconomyState.Types.Contains(merchant))
            {

                return "Unknown merchant.";
            }

            if (!restrictionsRemoved && !Tuning.Progression.HasRemoteTrading(state.Tier(merchant)))
            {

                return "This merchant has not unlocked Mail Orders.";
            }

            if (!EnsureIndex())
            {
                return "Merchant and mailbox location lookup unavailable. Check the host log.";
            }

            if (!NearMailbox(position, out mailbox))
            {

                return "Move closer to the mailbox. If already beside it, the host cannot find its location.";
            }

            if (!NearestMerchant(merchant, mailbox, out target))
            {

                return "No placed merchant of this type was found by the host.";
            }

            return null;
        }

        internal static string CheckAccess(EconomyState state, string merchant, ZNetPeer peer, bool restrictionsRemoved = false)
        {
            if (!TryPeerPosition(peer, out var position))
            {

                return "Economy: waiting for player character initialization.";
            }

            return CheckAccess(state, merchant, position, out _, out _, restrictionsRemoved);
        }
    }
}

namespace ValeriusYAMM
{
    internal sealed class MailPresence
    {
        internal int Ready { get; private set; } = -1;
        internal int Count { get; private set; } = -1;
        internal bool Waiting
        {
            get; private set;
        }
        internal bool ArrivalPending
        {
            get; private set;
        }
        internal bool ShouldShow => Ready > 0 && !Waiting;

        // Tracks new deliveries separately from older mail and raven visuals.
        internal bool Observe(int ready, int count)
        {
            bool arrived = Ready >= 0 && (ready > Ready || count - ready < Count - Ready);
            if (ready == 0)
            {
                ArrivalPending = false;
            }
            else if (arrived)
            {
                Waiting = false;
                ArrivalPending = true;
            }
            bool changed = ready != Ready || count != Count;
            Ready = ready;
            Count = count;
            return changed;
        }

        internal void Dispatch()
        {
            Waiting = true;
            ArrivalPending = false;
        }

        internal void MarkShown() => ArrivalPending = false;

        internal void Reset()
        {
            Ready = Count = -1;
            Waiting = false;
            ArrivalPending = false;
        }
    }
}
