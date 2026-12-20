using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValeriusYAMM
{
    // Index only Shopkeeper ZDOs, including unloaded zones. Rebuild once per world,
    // then track vanilla creation, incoming ZDO data and removal.
    internal static class ShopkeeperOwnership
    {
        private static readonly int PrefabHash = ShopkeeperRegistration.PrefabName.GetStableHashCode();
        private static readonly FieldInfo Objects = AccessTools.Field(typeof(ZDOMan), "m_objectsByID");
        private static readonly HashSet<ZDOID> Merchants = new HashSet<ZDOID>();
        private static ZDOMan _manager;
        private static long _world;
        private static readonly Dictionary<string, (ZDOID Merchant, long Expires)> NameReservations =
            new Dictionary<string, (ZDOID Merchant, long Expires)>(StringComparer.OrdinalIgnoreCase);

        private static bool EnsureIndex(bool refresh = false)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() ||
                ZDOMan.instance == null || Plugin.WorldUid == 0) return false;

            if (refresh || _manager != ZDOMan.instance || _world != Plugin.WorldUid)
            {
                if (!(Objects?.GetValue(ZDOMan.instance) is Dictionary<ZDOID, ZDO> objects)) return false;
                if (_manager != ZDOMan.instance || _world != Plugin.WorldUid) NameReservations.Clear();
                Merchants.Clear();
                foreach (var entry in objects)
                    if (entry.Value.IsValid() && entry.Value.GetPrefab() == PrefabHash)
                        Merchants.Add(entry.Key);
                _manager = ZDOMan.instance;
                _world = Plugin.WorldUid;
            }

            return true;
        }

        internal static void ResumePackedRemovals()
        {
            if (Plugin.State == null || !EnsureIndex()) return;
            foreach (var id in Merchants.ToArray())
            {
                var data = _manager.GetZDO(id);
                if (data == null || !data.IsValid()) continue;
                var record = Plugin.State.MerchantRecord(ShopkeeperIdentity.Read(data));
                if (record == null || !record.Packed || record.Owner != data.GetLong(ZDOVars.s_creator, 0L) ||
                    !IsUnique(data, record.Key, record.LegacyKey) ||
                    Plugin.Instance == null || !Plugin.Instance.PackShopkeeper(data)) continue;
                data.SetOwner(ZDOMan.GetSessionID());
                _manager.DestroyZDO(data);
            }
        }

        internal static bool TryCountMerchants(long player, out int count, bool refresh = false, ZDOID ignore = default)
        {
            count = 0;
            if (player <= 0 || !EnsureIndex(refresh)) return false;
            foreach (var id in Merchants)
            {
                if (id == ignore) continue;
                var data = _manager.GetZDO(id);
                if (data != null && data.IsValid() && data.GetPrefab() == PrefabHash &&
                    data.GetLong(ZDOVars.s_creator, 0L) == player) count++;
            }
            return true;
        }

        internal static bool CanPlace(long player, bool refresh = false, ZDOID ignore = default) =>
            TryCountMerchants(player, out int count, refresh, ignore) &&
            Plugin.WithinShopkeeperLimit(count, Plugin.MaximumShopkeepers);

        private static void ExpireNameReservations()
        {
            long now = DateTime.UtcNow.Ticks;
            foreach (var reserved in NameReservations.Keys.ToArray())
            {
                var lease = NameReservations[reserved];
                if (lease.Expires <= now || _manager.GetZDO(lease.Merchant) == null)
                    NameReservations.Remove(reserved);
            }
        }

        internal static string FindDefaultName(long player, string playerName)
        {
            if (Plugin.State == null || !EnsureIndex()) return null;
            ExpireNameReservations();
            var occupied = new HashSet<string>(NameReservations.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (var id in Merchants)
            {
                var data = _manager.GetZDO(id);
                if (data != null && data.IsValid() && data.GetPrefab() == PrefabHash &&
                    data.GetLong(ZDOVars.s_creator, 0L) != 0)
                    occupied.Add(ShopkeeperNames.Read(data));
            }
            foreach (var name in NpcNames()) occupied.Add(name);
            bool Available(string name) => !string.IsNullOrEmpty(name) && !ShopkeeperNames.IsReserved(name) &&
                !occupied.Contains(name) && !Plugin.State.DefaultShopkeeperNameTaken(name, player) &&
                !Plugin.State.PackedNameTaken(name);
            string preferred = Plugin.State.DefaultShopkeeperName(player);
            if (Available(preferred)) return preferred;
            for (int ordinal = 1; ordinal < int.MaxValue; ordinal++)
            {
                string name = ShopkeeperNames.DefaultName(playerName, ordinal);
                if (Available(name)) return name;
            }
            return null;
        }

        // Reserve before a remote editor can mutate appearance. The lease covers
        // network propagation time; the saved ZDO name takes over after it arrives.
        internal static string ReserveName(ZDO merchant, string name)
        {
            if (merchant == null || Plugin.State == null || !EnsureIndex()) return "Unable to check name. Try again.";
            long player = merchant.GetLong(ZDOVars.s_creator, 0L);
            if (ShopkeeperNames.IsReserved(name) || Plugin.State.DefaultShopkeeperNameTaken(name, player) ||
                Plugin.State.PackedNameTaken(name))
                return "That trader name is reserved.";
            if (ShopkeeperNames.Placeholder(name)) return "Enter a unique Shopkeeper name.";
            ExpireNameReservations();
            foreach (var id in Merchants)
            {
                if (id == merchant.m_uid) continue;
                var other = _manager.GetZDO(id);
                if (other != null && other.IsValid() && other.GetPrefab() == PrefabHash &&
                    ShopkeeperNames.Same(ShopkeeperNames.Read(other), name))
                    return "That trader name is already in use.";
            }
            if (NpcNames().Any(other => ShopkeeperNames.Same(other, name)))
                return "That trader name is already in use.";
            return LeaseName(merchant, name);
        }

        private static IEnumerable<string> NpcNames(ZDO except = null)
        {
            if (!(Objects?.GetValue(_manager) is Dictionary<ZDOID, ZDO> objects)) yield break;
            foreach (var other in objects.Values)
            {
                if (other == except) continue;
                string role = NpcMerchantNames.Role(other);
                if (role != null && !string.IsNullOrEmpty(other.GetString(NpcMerchantNames.Key)))
                    yield return NpcMerchantNames.Read(other, role);
            }
        }

        internal static string ReserveMerchantName(ZDO merchant, string role, string name)
        {
            if (merchant == null || Plugin.State == null || !EnsureIndex()) return "Unable to check name. Try again.";
            // The original role name is always available to its own merchant.
            if (ShopkeeperNames.Same(name, MerchantIdentity.DisplayName(role))) return "";
            if (ShopkeeperNames.IsReserved(name) || ShopkeeperNames.Placeholder(name) ||
                Plugin.State.DefaultShopkeeperNameTaken(name, 0) || Plugin.State.PackedNameTaken(name))
                return "That trader name is reserved.";
            ExpireNameReservations();
            foreach (var id in Merchants)
            {
                var other = _manager.GetZDO(id);
                if (other != null && other.IsValid() && other.GetPrefab() == PrefabHash &&
                    ShopkeeperNames.Same(ShopkeeperNames.Read(other), name))
                    return "That trader name is already in use.";
            }
            if (NpcNames(merchant).Any(other => ShopkeeperNames.Same(other, name)))
                return "That trader name is already in use.";
            return LeaseName(merchant, name);
        }

        private static string LeaseName(ZDO merchant, string name)
        {
            if (NameReservations.TryGetValue(name, out var existing) && existing.Merchant != merchant.m_uid)
                return "That trader name is already in use.";
            NameReservations[name] = (merchant.m_uid, DateTime.UtcNow.AddSeconds(30).Ticks);
            return "";
        }

        // Query the server index rather than the loaded client scene. Use the
        // placed object's ZDO ID for mailbox requests as well as map markers.
        internal static ShopkeeperMapPins.Entry[] OwnedMapPins(long player)
        {
            if (player <= 0 || !EnsureIndex()) return null;
            var result = new List<ShopkeeperMapPins.Entry>();
            foreach (var id in Merchants)
            {
                var data = _manager.GetZDO(id);
                if (data == null || !data.IsValid() || data.GetPrefab() != PrefabHash ||
                    data.GetLong(ZDOVars.s_creator, 0L) != player) continue;
                string identity = "zdo:" + id;
                string name = data.GetString(ShopkeeperInteraction.NameKey, ShopkeeperRegistration.DisplayName);
                name = name.Trim().Replace("<", "").Replace(">", "").Replace("\n", "").Replace("\r", "");
                if (string.IsNullOrWhiteSpace(name)) name = ShopkeeperRegistration.DisplayName;
                if (name.Length > 40) name = name.Substring(0, 40);
                result.Add(new ShopkeeperMapPins.Entry { Id = identity, Name = name, Position = data.GetPosition() });
            }
            return result.ToArray();
        }

        // Reject duplicate IDs or copied legacy authority markers, even in unloaded zones.
        internal static bool IsUnique(ZDO merchant, string identity, string legacy)
        {
            if (!EnsureIndex()) return false;
            foreach (var id in Merchants)
            {
                if (id == merchant.m_uid) continue;
                var other = _manager.GetZDO(id);
                if (other == null || !other.IsValid() || other.GetPrefab() != PrefabHash) continue;
                string otherId = ShopkeeperIdentity.Read(other);
                string otherAuthority = other.GetString(ShopkeeperIdentity.AuthorityKey);
                if ((!string.IsNullOrEmpty(identity) && (otherId == identity || otherAuthority == identity)) ||
                    (!string.IsNullOrEmpty(legacy) && (otherAuthority == legacy ||
                        (string.IsNullOrEmpty(otherId) && string.IsNullOrEmpty(otherAuthority) &&
                         ShopkeeperIdentity.LegacyKey(other) == legacy))))
                    return false;
            }
            return true;
        }

        // Called immediately after vanilla assigns the creator, including server-side placement.
        internal static bool RegisterPlaced(ZDO data)
        {
            if (data == null || data.GetLong(ZDOVars.s_creator, 0L) == 0L ||
                !EnsureIndex() || data.GetPrefab() != PrefabHash || Plugin.Instance == null) return false;
            if (string.IsNullOrEmpty(ShopkeeperIdentity.Read(data)) && string.IsNullOrEmpty(data.GetString(ShopkeeperIdentity.AuthorityKey)))
            {
                if (!CanPlace(data.GetLong(ZDOVars.s_creator), refresh: true, ignore: data.m_uid) ||
                    !Plugin.Instance.RestorePackedShopkeeper(data)) return false;
            }
            ShopkeeperIdentity.AssignNew(data);
            Track(data);
            Plugin.Instance.NotifyShopkeeperPlaced(data);
            return true;
        }

        private static void Track(ZDO data)
        {
            if (_manager == null || _manager != ZDOMan.instance ||
                ZNet.instance == null || !ZNet.instance.IsServer()) return;
            if (data.GetPrefab() == PrefabHash) Merchants.Add(data.m_uid);
            else Merchants.Remove(data.m_uid);
        }

        [HarmonyPatch(typeof(ZDOMan), "ResetBeforeLoad")]
        private static class ReloadWorld
        {
            private static void Prefix()
            {
                _manager = null;
                _world = 0L;
                Merchants.Clear();
                NameReservations.Clear();
            }
        }

        [HarmonyPatch(typeof(ZDO), nameof(ZDO.SetPrefab))]
        private static class NewPrefab
        {
            private static void Postfix(ZDO __instance) => Track(__instance);
        }

        [HarmonyPatch(typeof(ZDO), nameof(ZDO.Deserialize))]
        private static class ReceivedPrefab
        {
            private static void Postfix(ZDO __instance) => Track(__instance);
        }

        [HarmonyPatch(typeof(ZDOMan), "HandleDestroyedZDO")]
        private static class RemovedPrefab
        {
            private static bool Prefix(ZDOMan __instance, ZDOID uid, out bool __state)
            {
                var data = __instance.GetZDO(uid);
                __state = data != null && data.GetPrefab() == PrefabHash;
                if (!__state || data.GetLong(ZDOVars.s_creator, 0L) == 0L || ZNet.instance == null ||
                    !ZNet.instance.IsServer()) return true;
                if (Plugin.Instance != null && Plugin.Instance.PackShopkeeper(data)) return true;
                __state = false;
                return false;
            }

            private static void Postfix(ZDOMan __instance, ZDOID uid, bool __state)
            {
                if (__instance == _manager && __instance.GetZDO(uid) == null)
                {
                    Merchants.Remove(uid);
                    foreach (var name in NameReservations.Where(pair => pair.Value.Merchant == uid).Select(pair => pair.Key).ToArray())
                        NameReservations.Remove(name);
                }
                if (__state) Plugin.Instance?.InvalidateShopkeeperPlacement();
            }
        }
    }

    public partial class Plugin
    {
        private long _placementWorld, _placementPlayer, _placementToken;
        private float _nextPlacementQuery, _placementDeadline;
        private bool _placementAvailable, _placementPending;
        private int _placementCount = -1, _placementLimit = 1;
        private int PlacementLimit => RemoteClient ? _placementLimit : MaximumShopkeepers;
        private ShopkeeperMapPins.Entry[] _ownedShopkeepers;

        internal string ShopkeeperPlacementDescription
        {
            get
            {
                if (PlacementLimit == 0) return "Shopkeeper placement is disabled.";
                if (_placementPending)
                    return _removingShopkeeper.IsNone() ? "Placing Shopkeeper..." : "Moving Shopkeeper...";
                if (_placementCount < 0) return "Checking Shopkeeper ownership...";
                string usage = "Shopkeepers: " + _placementCount + " / " +
                    (PlacementLimit < 0 ? "Unlimited" : PlacementLimit.ToString());
                if (ShopkeeperPlacementAvailable) return ShopkeeperRegistration.Description + "\n" + usage;
                if (WithinShopkeeperLimit(_placementCount, PlacementLimit)) return usage;
                if (_ownedShopkeepers != null && _ownedShopkeepers.Length == 1)
                {
                    Vector3 position = _ownedShopkeepers[0].Position;
                    return "Shopkeeper limit reached. " + usage + "\nLocation: X: " +
                        Mathf.RoundToInt(position.x) + ", Z: " + Mathf.RoundToInt(position.z);
                }
                return "Shopkeeper limit reached. " + usage;
            }
        }

        internal bool ShopkeeperPlacementAvailable => _placementAvailable && !_placementPending &&
            WithinShopkeeperLimit(_placementCount, PlacementLimit) && _placementWorld == WorldUid && _placementPlayer == (Player.m_localPlayer?.GetPlayerID() ?? 0L);

        private void ResetShopkeeperPlacement()
        {
            ShopkeeperMapPins.Reset();
            _ownedShopkeepers = null;
            _placementCount = -1;
            _placementLimit = 1;
            _remoteMerchantPlacementEnabled = false;
            _placementWorld = _placementPlayer = _placementToken = 0L;
            _removingShopkeeper = ZDOID.None;
            _placementAvailable = _placementPending = false;
            _nextPlacementQuery = 0f;
        }

        internal void InvalidateShopkeeperPlacement() => _nextPlacementQuery = 0f;

        internal void NotifyShopkeeperPlaced(ZDO data)
        {
            InvalidateShopkeeperPlacement();
            long player = Player.m_localPlayer?.GetPlayerID() ?? 0L;
            if (player <= 0 || _placementWorld != WorldUid || _placementPlayer != player ||
                data.GetLong(ZDOVars.s_creator, 0L) != player) return;

            // Host/single-player placement is already authoritative here.
            // Do not wait for the periodic ownership query to update the hammer.
            _placementPending = false;
            _placementCount = ShopkeeperOwnership.TryCountMerchants(player, out int count) ? count : -1;
            _placementAvailable = ShopkeeperAvailable && WithinShopkeeperLimit(_placementCount, MaximumShopkeepers);
            var pins = ShopkeeperOwnership.OwnedMapPins(player);
            if (pins != null) _ownedShopkeepers = pins;
            ShopkeeperUnlock.RefreshPlacementUI();
        }

        private void RejectShopkeeperPlacement(string message)
        {
            _placementPending = _placementAvailable = false;
            InvalidateShopkeeperPlacement();
            Player.m_localPlayer?.Message(MessageHud.MessageType.Center, message);
        }

        internal void UpdateShopkeeperPlacement()
        {
            var player = Player.m_localPlayer;
            long id = player?.GetPlayerID() ?? 0L;
            if (_placementWorld != WorldUid || _placementPlayer != id)
            {
                ShopkeeperMapPins.Reset();
                _ownedShopkeepers = null;
                _placementCount = -1;
                _placementLimit = 1;
                _remoteMerchantPlacementEnabled = false;
                _placementWorld = WorldUid;
                _placementPlayer = id;
                _removingShopkeeper = ZDOID.None;
                _placementToken = 0;
                _placementPending = _placementAvailable = false;
                _nextPlacementQuery = 0f;
            }
            if (id <= 0 || WorldUid == 0L || !NetworkReady)
            {
                ShopkeeperMapPins.Reset();
                _ownedShopkeepers = null;
                _placementCount = -1;
                _remoteMerchantPlacementEnabled = false;
                _placementAvailable = false;
                return;
            }
            // Map visibility does not depend on the current development unlock.
            if (!ShopkeeperAvailable) _placementAvailable = false;
            if (State == null) return;
            float now = Time.unscaledTime;
            if (_placementPending)
            {
                if (now < _placementDeadline) return;
                _placementPending = false;
                _placementAvailable = false;
                _nextPlacementQuery = 0f;
            }
            if (now < _nextPlacementQuery) return;
            _nextPlacementQuery = now + 3f;
            if (RemoteClient)
            {
                _placementToken = ++_requestSequence;
                SendRequestPacket(Request.ShopkeeperPlacement, _placementToken, "", "", 0, null);
            }
            else
            {
                var pins = ShopkeeperOwnership.OwnedMapPins(id);
                _placementCount = ShopkeeperOwnership.TryCountMerchants(id, out int count) ? count : -1;
                _placementAvailable = ShopkeeperAvailable && pins != null && WithinShopkeeperLimit(_placementCount, MaximumShopkeepers);
                if (pins != null) _ownedShopkeepers = pins;
                ShopkeeperMapPins.Apply(pins);
                if (IsMailbox) _refreshMailboxHome?.Invoke();
            }
        }

        // The normal hammer still validates the ghost, wards and terrain before
        // calling PlacePiece. The host uses vanilla placement; remote clients
        // ask the server to instantiate the piece instead of spawning it locally.
        internal bool TryPlaceShopkeeper(Player player, Vector3 position, Quaternion rotation)
        {
            if (player == null || player != Player.m_localPlayer || !ShopkeeperAvailable ||
                !ShopkeeperPlacementAvailable) return false;
            _removingShopkeeper = ZDOID.None;
            if (!RemoteClient)
            {
                if (!ShopkeeperOwnership.CanPlace(player.GetPlayerID(), refresh: true))
                    return false;
                if (!EnsureShopkeeperDefaultName(player.GetPlayerID(), player.GetPlayerName()))
                {
                    player.Message(MessageHud.MessageType.Center, "Unable to reserve Shopkeeper name. Try again.");
                    return false;
                }
                _placementAvailable = false;
                _nextPlacementQuery = 0f;
                return true;
            }

            var package = new ZPackage();
            package.Write(position);
            package.Write(rotation);
            _placementToken = ++_requestSequence;
            _placementPending = true;
            _placementAvailable = false;
            _placementDeadline = Time.unscaledTime + 10f;
            ShopkeeperUnlock.RefreshPlacementUI();
            SendRequestPacket(Request.ShopkeeperPlacement, _placementToken, package.GetBase64(), "", 1, null);
            return false;
        }

        private void HandleShopkeeperPlacement(ZNetPeer peer, long player, long token, string encoded, int operation, bool admin)
        {
            if (token <= 0 || (operation != 0 && operation != 1 && operation != 2)) return;
            bool available = (State.ShopkeeperUnlocked || admin) &&
                ShopkeeperOwnership.CanPlace(player, refresh: operation == 1);
            string message = "";
            if (operation == 2)
            {
                message = RemoveRemoteShopkeeper(peer, player, encoded);
                available = false; // The ZDO is removed by the next network update.
            }
            else if (operation == 1)
            {
                if (!available) message = MaximumShopkeepers == 0 ? "Shopkeeper placement is disabled." :
                    "Shopkeeper limit reached or not unlocked.";
                else if (!TryShopkeeperPeer(peer, player, out var origin) || encoded.Length > 64 ||
                    ZDOMan.instance.GetZDO(peer.m_characterID).GetBool(ZDOVars.s_dead))
                    message = "Character unavailable.";
                else
                {
                    GameObject placed = null;
                    try
                    {
                        var package = new ZPackage(encoded);
                        if (package.Size() != 28) throw new InvalidOperationException("Invalid placement data.");
                        Vector3 position = package.ReadVector3();
                        Quaternion rotation = package.ReadQuaternion();
                        float magnitude = Quaternion.Dot(rotation, rotation);
                        if (!((position - origin).sqrMagnitude <= 64f) ||
                            !(magnitude > .99f && magnitude < 1.01f) ||
                            Location.IsInsideNoBuildLocation(position) ||
                            !ShopkeeperWardAccess.Allowed(position, player))
                            message = "Invalid Shopkeeper placement.";
                        else
                        {
                            var prefab = ZNetScene.instance?.GetPrefab(ShopkeeperRegistration.PrefabName);
                            var info = ZNet.instance.GetPlayerList().FirstOrDefault(p => p.m_characterID == peer.m_characterID);
                            if (prefab == null || info.m_characterID != peer.m_characterID)
                                message = "Shopkeeper placement unavailable.";
                            else if (!EnsureShopkeeperDefaultName(player, info.m_name))
                                message = "Unable to reserve Shopkeeper name. Try again.";
                            else
                            {
                                // The server owns this new ZDO until vanilla assigns simulation authority.
                                placed = UnityEngine.Object.Instantiate(prefab, position, rotation);
                                var piece = placed.GetComponent<Piece>();
                                var view = placed.GetComponent<ZNetView>();
                                if (piece == null || view == null || !view.IsValid() || !view.IsOwner())
                                {
                                    if (view != null && view.IsValid()) view.Destroy();
                                    else UnityEngine.Object.Destroy(placed);
                                    message = "Shopkeeper placement failed.";
                                }
                                else
                                {
                                    piece.SetCreator(player, info.m_userInfo.m_id);
                                    var merchant = placed.GetComponent<ShopkeeperInteraction>();
                                    if (merchant == null || !merchant.AssignBuilder(player, info.m_userInfo.m_id, info.m_name))
                                    {
                                        if (string.IsNullOrEmpty(ShopkeeperIdentity.Read(view.GetZDO())) &&
                                            string.IsNullOrEmpty(view.GetZDO().GetString(ShopkeeperIdentity.AuthorityKey)))
                                            view.GetZDO().Set(ZDOVars.s_creator, 0L);
                                        view.Destroy();
                                        message = "Shopkeeper ownership could not be assigned.";
                                    }
                                    else
                                    {
                                        available = false;
                                        ZDOMan.instance.ForceSendZDO(view.GetZDO().m_uid);
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        if (placed != null)
                        {
                            var view = placed.GetComponent<ZNetView>();
                            if (view != null && view.IsValid())
                            {
                                // Never destroy a correctly owned merchant if only sync failed.
                                if (view.GetZDO().GetLong(ZDOVars.s_creator, 0L) == 0 && view.IsOwner())
                                    view.Destroy();
                            }
                            else UnityEngine.Object.Destroy(placed);
                        }
                        Log.LogWarning("Shopkeeper placement failed: " + ex);
                        message = "Shopkeeper placement failed.";
                    }
                }
                // Recheck after placement, including a partial failure.
                available = (State.ShopkeeperUnlocked || admin) &&
                    ShopkeeperOwnership.CanPlace(player, refresh: true);
            }
            var pins = ShopkeeperOwnership.OwnedMapPins(player);
            int total = ShopkeeperOwnership.TryCountMerchants(player, out int count) ? count : -1;
            Respond(peer.m_uid, Reply.ShopkeeperPlacement, token, p =>
            {
                p.Write(player);
                p.Write(available);
                p.Write(message);
                ShopkeeperMapPins.Write(p, pins);
                p.Write(total);
                p.Write(MaximumShopkeepers);
                p.Write(MerchantPlacementEnabled);
            });
        }

        private void ReceiveShopkeeperPlacement(long token, ZPackage package)
        {
            long player = package.ReadLong();
            bool available = package.ReadBool();
            string message = package.ReadString();
            if (token != _placementToken || player != _placementPlayer || _placementWorld != WorldUid ||
                player != (Player.m_localPlayer?.GetPlayerID() ?? 0L)) return;
            var pins = ShopkeeperMapPins.Read(package);
            _placementCount = package.ReadInt();
            _placementLimit = package.ReadInt();
            _remoteMerchantPlacementEnabled = package.ReadBool();
            _placementPending = false;
            _placementAvailable = available && ShopkeeperAvailable && pins != null &&
                WithinShopkeeperLimit(_placementCount, _placementLimit);
            if (pins != null) _ownedShopkeepers = pins;
            ShopkeeperMapPins.Apply(pins);
            if (IsMailbox) _refreshMailboxHome?.Invoke();
            _nextPlacementQuery = Time.unscaledTime + 3f;
            ShopkeeperUnlock.RefreshPlacementUI();
            if (!string.IsNullOrEmpty(message))
            {
                _removingShopkeeper = ZDOID.None;
                Player.m_localPlayer?.Message(MessageHud.MessageType.Center, message);
            }
        }
    }

    // Vanilla CheckAccess uses Player.m_localPlayer, which is not the requesting
    // character on a dedicated server. Match its ordinary ward access rules
    // for loaded wards using the authenticated character ID.
    internal static class ShopkeeperWardAccess
    {
        private static readonly FieldInfo Areas = AccessTools.Field(typeof(PrivateArea), "m_allAreas");
        private static readonly MethodInfo Enabled = AccessTools.Method(typeof(PrivateArea), "IsEnabled", Type.EmptyTypes);
        private static readonly MethodInfo Inside = AccessTools.Method(typeof(PrivateArea), "IsInside", new[] { typeof(Vector3), typeof(float) });
        private static readonly MethodInfo Permitted = AccessTools.Method(typeof(PrivateArea), "IsPermitted", new[] { typeof(long) });

        internal static bool Allowed(Vector3 position, long player)
        {
            if (!(Areas?.GetValue(null) is List<PrivateArea> areas) || Enabled == null || Inside == null || Permitted == null)
                return false;
            bool blocked = false;
            foreach (var area in areas)
            {
                if (area == null || !(bool)Enabled.Invoke(area, null) ||
                    !(bool)Inside.Invoke(area, new object[] { position, 0f })) continue;
                if (area.GetComponent<Piece>()?.GetCreator() == player ||
                    (bool)Permitted.Invoke(area, new object[] { player })) return true;
                blocked = true;
            }
            return !blocked;
        }
    }
}
