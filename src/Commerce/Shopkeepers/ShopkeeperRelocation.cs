using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValeriusYAMM
{
    // Save only appearance and actual worn item data. Sale prices and earnings
    // remain in the existing server-side ledger, under the same merchant ID.
    internal sealed class ShopkeeperAppearanceSnapshot
    {
        private static readonly int[] Keys =
        {
            "YAMM_Appearance".GetStableHashCode(), "YAMM_HairColor".GetStableHashCode(),
            "YAMM_ProfessionOutfit".GetStableHashCode(),
            ZDOVars.s_modelIndex, ZDOVars.s_hairItem, ZDOVars.s_beardItem,
            ZDOVars.s_noHair, ZDOVars.s_noBeard,
            ZDOVars.s_chestItem, ZDOVars.s_legItem, ZDOVars.s_helmetItem, ZDOVars.s_utilityItem,
            ZDOVars.s_shoulderItem, ZDOVars.s_shoulderItemVariant, ZDOVars.s_shoulderItemQuality,
            ZDOVars.s_leftItem, ZDOVars.s_leftItemVariant, ZDOVars.s_leftItemQuality,
            ZDOVars.s_rightItem, ZDOVars.s_rightItemQuality,
            ZDOVars.s_leftBackItem, ZDOVars.s_leftBackItemVariant, ZDOVars.s_leftBackItemQuality,
            ZDOVars.s_rightBackItem, ZDOVars.s_rightBackItemQuality
        };
        private readonly int[] _values = new int[Keys.Length];
        private readonly byte[][] _equipment = new byte[ShopkeeperEquipment.Slots.Length][];
        private Vector3 _skin, _hair;

        internal static string Capture(ZDO data)
        {
            var package = new ZPackage();
            package.Write(1);
            foreach (int key in Keys)
                package.Write(data.GetInt(key, QualityKey(key) ? 1 : 0));
            package.Write(data.GetVec3(ZDOVars.s_skinColor, Vector3.one));
            package.Write(data.GetVec3(ZDOVars.s_hairColor, Vector3.one));
            foreach (var slot in ShopkeeperEquipment.Slots)
                package.Write(data.GetByteArray(ShopkeeperEquipment.Key(slot)) ?? Array.Empty<byte>());
            return package.GetBase64();
        }

        private static bool QualityKey(int key) => key == ZDOVars.s_shoulderItemQuality ||
            key == ZDOVars.s_leftItemQuality || key == ZDOVars.s_rightItemQuality ||
            key == ZDOVars.s_leftBackItemQuality || key == ZDOVars.s_rightBackItemQuality;

        internal static bool TryRead(string encoded, out ShopkeeperAppearanceSnapshot appearance)
        {
            appearance = null;
            if (string.IsNullOrEmpty(encoded) || encoded.Length > 1400000) return false;
            try
            {
                var package = new ZPackage(encoded);
                if (package.ReadInt() != 1) return false;
                var result = new ShopkeeperAppearanceSnapshot();
                for (int i = 0; i < Keys.Length; i++) result._values[i] = package.ReadInt();
                result._skin = package.ReadVector3();
                result._hair = package.ReadVector3();
                for (int i = 0; i < result._equipment.Length; i++)
                    result._equipment[i] = package.ReadByteArray();
                if (package.GetPos() != package.Size()) return false;
                appearance = result;
                return true;
            }
            catch (Exception ex)
            {
                Plugin.LogWarningOnce("Could not read the saved shopkeeper appearance: " + ex.Message);
                return false;
            }
        }

        internal void Apply(ZDO data)
        {
            for (int i = 0; i < Keys.Length; i++) data.Set(Keys[i], _values[i]);
            data.Set(ZDOVars.s_skinColor, _skin);
            data.Set(ZDOVars.s_hairColor, _hair);
            for (int i = 0; i < _equipment.Length; i++)
                data.Set(ShopkeeperEquipment.Key(ShopkeeperEquipment.Slots[i]), _equipment[i]);
        }
    }

    public partial class Plugin
    {
        internal const string PackedShopkeeperKey = "YAMM_ShopkeeperPacked";
        private ZDOID _removingShopkeeper = ZDOID.None;

        internal bool ShopkeeperIsBeingRemoved(ZDO data) =>
            data != null && (data.GetBool(PackedShopkeeperKey) ||
                (_removingShopkeeper == data.m_uid && Time.unscaledTime < _placementDeadline) ||
                (World.IsHost(WorldUid) && State?.MerchantRecord(ShopkeeperIdentity.Read(data))?.Packed == true));

        private bool CanPackShopkeeper(ZDO data, out string key, out ShopkeeperState ledger)
        {
            key = ShopkeeperIdentity.Read(data);
            ledger = null;
            if (data == null || State == null || !World.IsHost(WorldUid)) return false;
            long owner = data.GetLong(ZDOVars.s_creator, 0L);
            if (owner <= 0) return false;
            var record = State.MerchantRecord(key);
            if (record != null && record.Packed)
            {
                if (record.Owner != owner || !ShopkeeperOwnership.IsUnique(data, key, record.LegacyKey) ||
                    !ShopkeeperState.TryDecode(record.Ledger, out ledger)) return false;
            }
            else if (!LoadShopkeeperLedger(data, out key, out ledger)) return false;

            string id = key;
            return ledger.Coins == 0 && ledger.Listings.All(row => row.Stock == 0) &&
                !_pending.Values.Any(tx => tx.ShopkeeperKey == id);
        }

        internal bool PackShopkeeper(ZDO data)
        {
            try { return TryPackShopkeeper(data); }
            catch (Exception ex)
            {
                Log.LogError("Could not save the shopkeeper for removal: " + ex.Message);
                return false;
            }
        }

        private bool TryPackShopkeeper(ZDO data)
        {
            if (!CanPackShopkeeper(data, out string key, out _)) return false;
            var record = State.MerchantRecord(key);
            // The server's deletion callback may run after the removal request.
            // An existing packed record already holds the authoritative equipment.
            if (record.Packed)
            {
                data.Set(PackedShopkeeperKey, true);
                return true;
            }
            string name = ShopkeeperNames.Read(data);
            string appearance = ShopkeeperAppearanceSnapshot.Capture(data);
            if (!ShopkeeperAppearanceSnapshot.TryRead(appearance, out _)) return false;
            // Do not authorize deletion until the outfit is saved to disk.
            if (!TryPersist(() => State.SetPackedMerchant(key, true, name, appearance))) return false;
            data.Set(PackedShopkeeperKey, true);
            return true;
        }

        internal bool RestorePackedShopkeeper(ZDO data)
        {
            if (State == null || !World.IsHost(WorldUid)) return false;
            long owner = data.GetLong(ZDOVars.s_creator, 0L);
            var records = State.PackedMerchants(owner);
            if (records.Length == 0) return true;
            // Restore the oldest removed shopkeeper first, including its own prices,
            // equipment and sales history. Other packed shops remain available.
            var record = records[0];
            if (!ShopkeeperIdentity.ValidId(record.Key) ||
                !ShopkeeperOwnership.IsUnique(data, record.Key, record.LegacyKey) ||
                !ShopkeeperState.TryDecode(record.Ledger, out var ledger) || ledger.Coins != 0 ||
                ledger.Listings.Any(row => row.Stock != 0) ||
                !ShopkeeperAppearanceSnapshot.TryRead(record.PackedAppearance, out var appearance)) return false;

            // Consume the packed state before exposing its items on the new ZDO.
            // Keep the snapshot in the record for manual recovery if the next
            // vanilla world save fails; it cannot be restored automatically twice.
            if (!TryPersist(() => State.SetPackedMerchant(record.Key, false, record.PackedName, record.PackedAppearance)))
                return false;
            appearance.Apply(data);
            data.Set(PackedShopkeeperKey, false);
            data.Set(ShopkeeperInteraction.NameKey, record.PackedName);
            BindShopkeeperIdentity(data, record.Key, record.Ledger);
            return true;
        }

        private static int AppearanceFingerprint(ZDO data) =>
            (ShopkeeperNames.Read(data) + "\n" + ShopkeeperAppearanceSnapshot.Capture(data)).GetStableHashCode();

        private void RequestShopkeeperRemoval(ZDO data)
        {
            var player = Player.m_localPlayer;
            if (player == null || player.GetPlayerID() != data.GetLong(ZDOVars.s_creator, 0L) ||
                !NetworkReady || _placementPending) return;
            // Ensure the server receives the latest equipment/appearance before
            // authorizing removal. If it has not arrived yet, removal is rejected.
            ZDOMan.instance.ForceSendZDO(data.m_uid);
            var packet = new ZPackage();
            packet.Write(data.m_uid);
            packet.Write(data.DataRevision);
            packet.Write(AppearanceFingerprint(data));
            _removingShopkeeper = data.m_uid;
            _placementToken = ++_requestSequence;
            _placementPending = true;
            _placementAvailable = false;
            _placementDeadline = Time.unscaledTime + 10f;
            SendRequestPacket(Request.ShopkeeperPlacement, _placementToken, packet.GetBase64(), "", 2, null);
        }

        private string RemoveRemoteShopkeeper(ZNetPeer peer, long player, string encoded)
        {
            if (!TryShopkeeperPeer(peer, player, out var origin) || encoded.Length > 64)
                return "Unable to remove shopkeeper.";
            var packet = new ZPackage(encoded);
            if (packet.Size() != 20) return "Unable to remove shopkeeper.";
            var id = packet.ReadZDOID();
            uint revision = packet.ReadUInt();
            int fingerprint = packet.ReadInt();
            if (!ResolveShopkeeper(id.ToString(), out var data) ||
                data.GetLong(ZDOVars.s_creator, 0L) != player ||
                !((data.GetPosition() - origin).sqrMagnitude <= 64f) ||
                Location.IsInsideNoBuildLocation(data.GetPosition()) ||
                !ShopkeeperWardAccess.Allowed(data.GetPosition(), player))
                return "Unable to remove shopkeeper.";
            if (data.DataRevision < revision || AppearanceFingerprint(data) != fingerprint)
                return "Shopkeeper changes are still being saved. Try removing again.";
            if (!CanPackShopkeeper(data, out _, out var ledger))
                return ShopkeeperInteraction.StockRemovalReason(ledger) ?? "Shopkeeper busy or unavailable. Try again.";
            if (!PackShopkeeper(data))
                return "Could not save the shopkeeper for removal. Try again.";
            data.SetOwner(ZDOMan.GetSessionID());
            var view = ZNetScene.instance?.FindInstance(data);
            if (view != null) ZNetScene.instance.Destroy(view.gameObject);
            else ZDOMan.instance.DestroyZDO(data);
            return "";
        }

        // Ordinary hammer removal uses ZNetScene.Destroy for this non-WearNTear
        // piece. A remote client asks the server instead of deleting its ZDO.
        [HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Destroy))]
        private static class PackOnRemoval
        {
            private static bool Prefix(GameObject go)
            {
                var merchant = go == null ? null : go.GetComponent<ShopkeeperInteraction>();
                if (merchant == null || !merchant.Valid || merchant.Creator == 0L) return true;
                var plugin = Instance;
                if (plugin == null || ZNet.instance == null) return false;
                if (!ZNet.instance.IsServer())
                {
                    plugin.RequestShopkeeperRemoval(merchant.Data);
                    return false;
                }
                if (plugin.PackShopkeeper(merchant.Data))
                {
                    merchant.Data.SetOwner(ZDOMan.GetSessionID());
                    return true;
                }
                Player.m_localPlayer?.Message(MessageHud.MessageType.Center, "Could not save the shopkeeper for removal.");
                return false;
            }
        }
    }
}
