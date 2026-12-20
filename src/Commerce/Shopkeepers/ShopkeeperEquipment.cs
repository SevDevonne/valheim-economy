using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ItemType = ItemDrop.ItemData.ItemType;

namespace ValeriusYAMM
{
    // Equipment is separate from the sale ledger. Store the entire vanilla item
    // in the persistent merchant ZDO; the VisEquipment keys are only its visual projection.
    internal static class ShopkeeperEquipment
    {
        internal static readonly VisSlot[] Slots =
        {
            VisSlot.Chest, VisSlot.Legs, VisSlot.Helmet, VisSlot.Shoulder, VisSlot.Utility,
            VisSlot.HandRight, VisSlot.HandLeft, VisSlot.BackRight, VisSlot.BackLeft
        };

        private static readonly MethodInfo InventoryChanged = AccessTools.Method(typeof(Inventory), "Changed",
            new[] { typeof(bool), typeof(bool) });

        internal static string Key(VisSlot slot) => "YAMM_ShopkeeperEquipment_" + (int)slot;

        private static bool TrySlot(ItemDrop.ItemData item, GameObject prefab, out VisSlot slot)
        {
            slot = default;
            var type = item.m_shared.m_attachOverride != ItemType.None
                ? item.m_shared.m_attachOverride : item.m_shared.m_itemType;

            // Match vanilla armor stand's attachment model check.
            if (item.m_shared.m_itemType != ItemType.Chest && item.m_shared.m_itemType != ItemType.Legs &&
                prefab.transform.Find("attach") == null && prefab.transform.Find("attach_skin") == null)
                return false;

            // Prefer the actual vanilla slot configuration, including modded attach overrides.
            // A single interaction target chooses one deterministic slot instead of a body-part switch.
            bool configured = false;
            foreach (string name in new[] { "ArmorStand", "ArmorStand_Male", "ArmorStand_Female" })
            {
                var stand = ZNetScene.instance?.GetPrefab(name)?.GetComponentInChildren<ArmorStand>(true);
                if (stand == null || stand.m_slots == null) continue;
                foreach (var candidate in stand.m_slots)
                {
                    if (candidate == null || Array.IndexOf(Slots, candidate.m_slot) < 0 ||
                        candidate.m_supportedTypes == null || candidate.m_supportedTypes.Count == 0) continue;
                    configured = true;
                    if (!candidate.m_supportedTypes.Contains(type)) continue;
                    slot = candidate.m_slot;
                    return true;
                }
            }

            // Known humanoid slots for builds without explicit vanilla stand slot definitions.
            if (configured) return false;
            switch (type)
            {
                case ItemType.Chest: slot = VisSlot.Chest; return true;
                case ItemType.Legs: slot = VisSlot.Legs; return true;
                case ItemType.Helmet: slot = VisSlot.Helmet; return true;
                case ItemType.Shoulder: slot = VisSlot.Shoulder; return true;
                case ItemType.Utility: slot = VisSlot.Utility; return true;
                case ItemType.Shield:
                case ItemType.Bow:
                case ItemType.TwoHandedWeaponLeft: slot = VisSlot.HandLeft; return true;
                case ItemType.OneHandedWeapon:
                case ItemType.TwoHandedWeapon:
                case ItemType.Torch:
                case ItemType.Tool:
                case ItemType.Attach_Atgeir: slot = VisSlot.HandRight; return true;
                default: return false;
            }
        }

        private static bool BeginEdit(ShopkeeperInteraction merchant, Player player)
        {
            if (!merchant.InRange(player) || !merchant.IsOwner(player) || player != Player.m_localPlayer)
                return false;
            if (!PrivateArea.CheckAccess(merchant.transform.position, 0f, false))
                return Fail(player, "No access.");
            if (merchant.Data.GetInt("YAMM_Appearance") != 1 || ObjectDB.instance == null || InventoryChanged == null)
                return Fail(player, "Shopkeeper equipment is not ready.");
            if (!merchant.View.IsOwner()) merchant.View.ClaimOwnership();
            return merchant.CanEdit;
        }

        internal static bool TryEquipmentSlot(ItemDrop.ItemData item, out GameObject prefab, out VisSlot slot)
        {
            prefab = null;
            slot = default;
            if (item?.m_shared == null || item.m_dropPrefab == null || ObjectDB.instance == null) return false;
            prefab = ObjectDB.instance.GetItemPrefab(Utils.GetPrefabName(item.m_dropPrefab));
            return prefab != null && TrySlot(item, prefab, out slot);
        }

        internal static bool CanAttach(ItemDrop.ItemData item) => TryEquipmentSlot(item, out _, out _);

        // A draft is a view of the existing equipment and the player's actual inventory.
        // No inventory or world mutation is performed until Commit.
        internal sealed class Draft
        {
            private readonly Dictionary<VisSlot, ItemDrop.ItemData> _original = new Dictionary<VisSlot, ItemDrop.ItemData>();
            private readonly Dictionary<VisSlot, ItemDrop.ItemData> _selected = new Dictionary<VisSlot, ItemDrop.ItemData>();
            private readonly Dictionary<VisSlot, byte[]> _saved = new Dictionary<VisSlot, byte[]>();
            private readonly MerchantTuning.AppearanceDefinition _outfit;
            private bool CosmeticOnly => _outfit != null;
            internal bool Valid { get; }
            internal int DefaultHash(VisSlot slot) => OutfitHash(_outfit ?? ShopkeeperRegistration.DefaultAppearance, slot);
            internal bool HasChanges => Valid && Slots.Any(slot => !ReferenceEquals(_selected[slot], _original[slot]));

            internal Draft(ZDO data, MerchantTuning.AppearanceDefinition outfit = null)
            {
                _outfit = outfit;
                Valid = data != null;
                if (!Valid) return;
                foreach (var slot in Slots)
                {
                    _saved[slot] = data.GetByteArray(Key(slot)) ?? Array.Empty<byte>();
                    ItemDrop.ItemData item;
                    if (!(CosmeticOnly ? TryReadVisual(data, slot, out item) : TryRead(data, slot, out item)))
                    { Valid = false; return; }
                    _original[slot] = _selected[slot] = item;
                }
            }

            internal ItemDrop.ItemData Item(VisSlot slot) => _selected.TryGetValue(slot, out var item) ? item : null;
            internal bool Selected(ItemDrop.ItemData item) => _selected.Values.Any(value => ReferenceEquals(value, item));
            internal IEnumerable<ItemDrop.ItemData> Items(Inventory inventory) =>
                (inventory?.GetAllItems() ?? new List<ItemDrop.ItemData>()).Where(item => !item.m_equipped && CanAttach(item))
                    .OrderBy(item => item.m_gridPos.y).ThenBy(item => item.m_gridPos.x)
                    .Concat(_original.Values).Concat(_selected.Values)
                    .Where(item => item != null).Distinct();

            internal bool TryToggle(ItemDrop.ItemData item, Inventory inventory, out string error, bool apply = true)
            {
                var previous = _selected.ToDictionary(pair => pair.Key, pair => pair.Value);
                Toggle(item);
                error = "";
                bool ok = CosmeticOnly ? Valid : CanFit(inventory, out error);
                if (!ok || !apply)
                    foreach (var pair in previous) _selected[pair.Key] = pair.Value;
                return ok;
            }

            private bool CanFit(Inventory inventory, out string error)
            {
                error = "Equipment is not ready.";
                if (!Valid || inventory == null) return false;
                var list = inventory.GetAllItems();
                var changed = Slots.Where(slot => !ReferenceEquals(_selected[slot], _original[slot])).ToArray();
                var consumed = new HashSet<ItemDrop.ItemData>();
                foreach (var slot in changed)
                {
                    var item = _selected[slot];
                    if (item == null) continue;
                    if (!list.Contains(item) || item.m_equipped || item.m_stack < 1 || !consumed.Add(item))
                    { error = "Inventory changed. Select the items again."; return false; }
                }
                var occupied = new HashSet<Vector2i>(list.Where(item => !consumed.Contains(item) || item.m_stack > 1)
                    .Select(item => item.m_gridPos));
                int free = 0;
                for (int y = 0; y < inventory.GetHeight(); y++)
                    for (int x = 0; x < inventory.GetWidth(); x++)
                        if (!occupied.Contains(new Vector2i(x, y))) free++;
                if (changed.Count(slot => _original[slot] != null) > free)
                { error = Plugin.InventorySpaceMessage; return false; }
                error = "";
                return true;
            }

            private void Toggle(ItemDrop.ItemData item)
            {
                if (!Valid || item == null) return;
                foreach (var slot in Slots)
                    if (ReferenceEquals(_selected[slot], item)) { _selected[slot] = null; return; }
                // An existing merchant item must stay in its original slot.
                foreach (var slot in Slots)
                    if (ReferenceEquals(_original[slot], item)) { _selected[slot] = item; return; }
                if (TryEquipmentSlot(item, out _, out var target)) _selected[target] = item;
            }

            private bool TryReadVisual(ZDO data, VisSlot slot, out ItemDrop.ItemData item)
            {
                item = null;
                int key;
                int variant = 0, quality = 1;
                switch (slot)
                {
                    case VisSlot.Chest: key = ZDOVars.s_chestItem; break;
                    case VisSlot.Legs: key = ZDOVars.s_legItem; break;
                    case VisSlot.Helmet: key = ZDOVars.s_helmetItem; break;
                    case VisSlot.Utility: key = ZDOVars.s_utilityItem; break;
                    case VisSlot.Shoulder:
                        key = ZDOVars.s_shoulderItem;
                        variant = data.GetInt(ZDOVars.s_shoulderItemVariant);
                        quality = data.GetInt(ZDOVars.s_shoulderItemQuality, 1);
                        break;
                    case VisSlot.HandLeft:
                        key = ZDOVars.s_leftItem;
                        variant = data.GetInt(ZDOVars.s_leftItemVariant);
                        quality = data.GetInt(ZDOVars.s_leftItemQuality, 1);
                        break;
                    case VisSlot.HandRight:
                        key = ZDOVars.s_rightItem;
                        quality = data.GetInt(ZDOVars.s_rightItemQuality, 1);
                        break;
                    case VisSlot.BackLeft:
                        key = ZDOVars.s_leftBackItem;
                        variant = data.GetInt(ZDOVars.s_leftBackItemVariant);
                        quality = data.GetInt(ZDOVars.s_leftBackItemQuality, 1);
                        break;
                    case VisSlot.BackRight:
                        key = ZDOVars.s_rightBackItem;
                        quality = data.GetInt(ZDOVars.s_rightBackItemQuality, 1);
                        break;
                    default: return false;
                }
                int hash = data.GetInt(key);
                if (hash == 0 || (hash == DefaultHash(slot) && variant == 0 && quality <= 1)) return true;
                var prefab = ObjectDB.instance.GetItemPrefab(hash);
                var template = prefab?.GetComponent<ItemDrop>()?.m_itemData;
                if (template == null) return false;
                item = template.Clone();
                item.m_dropPrefab = prefab;
                item.m_quality = Mathf.Max(1, quality);
                item.m_variant = variant;
                item.m_stack = 1;
                item.m_equipped = false;
                return true;
            }

            internal void CommitAppearance(ZDO data)
            {
                if (!Valid || !CosmeticOnly) return;
                foreach (var slot in Slots)
                    if (!ReferenceEquals(_selected[slot], _original[slot]))
                        ApplyVisual(data, slot, _selected[slot], _outfit);
            }

            internal bool Commit(ShopkeeperInteraction merchant, Player player, out string error)
            {
                error = "Equipment is not ready.";
                if (!Valid || !BeginEdit(merchant, player)) return false;
                var data = merchant.Data;
                var inventory = player.GetInventory();
                var list = inventory.GetAllItems();
                var slots = Slots.Where(slot => !ReferenceEquals(_selected[slot], _original[slot])).ToArray();
                var incoming = new Dictionary<VisSlot, ItemDrop.ItemData>();
                var encoded = new Dictionary<VisSlot, byte[]>();
                var consumed = new HashSet<ItemDrop.ItemData>();
                foreach (var slot in Slots)
                    if (!_saved[slot].SequenceEqual(data.GetByteArray(Key(slot)) ?? Array.Empty<byte>()))
                    { error = "Equipment changed. Reopen the editor."; return false; }
                try
                {
                    foreach (var slot in slots)
                    {
                        var source = _selected[slot];
                        if (source == null) { encoded[slot] = Array.Empty<byte>(); incoming[slot] = null; continue; }
                        if (!list.Contains(source) || source.m_equipped || source.m_stack < 1 || !consumed.Add(source) ||
                            !TryEquipmentSlot(source, out var prefab, out var actual) || actual != slot)
                        { error = "Inventory changed. Select the items again."; return false; }
                        var item = source.Clone();
                        item.m_dropPrefab = prefab;
                        item.m_stack = 1;
                        item.m_equipped = false;
                        var package = new ZPackage();
                        package.Write((byte)global::Version.c_ItemDataVersion);
                        item.Save(package);
                        incoming[slot] = item;
                        encoded[slot] = package.GetArray();
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning("Could not prepare the shopkeeper equipment for saving: " + ex);
                    return false;
                }

                // Plan all returns before taking anything, including cells freed by incoming gear.
                var occupied = new HashSet<Vector2i>(list.Where(item => !consumed.Contains(item) || item.m_stack > 1)
                    .Select(item => item.m_gridPos));
                var returned = new List<ItemDrop.ItemData>();
                foreach (var slot in slots)
                {
                    var old = _original[slot];
                    if (old == null) continue;
                    bool found = false;
                    for (int y = 0; y < inventory.GetHeight() && !found; ++y)
                        for (int x = 0; x < inventory.GetWidth(); ++x)
                        {
                            var pos = new Vector2i(x, y);
                            if (!occupied.Add(pos)) continue;
                            var copy = old.Clone();
                            copy.m_gridPos = pos;
                            copy.m_equipped = false;
                            returned.Add(copy);
                            found = true;
                            break;
                        }
                    if (!found) { error = Plugin.InventorySpaceMessage; return false; }
                }

                // All checks and serialization have completed. Batch exact item changes
                // without calling inventory callbacks between transfers.
                if (slots.Length == 0) { error = ""; return true; }
                var before = list.ToArray();
                var equipped = consumed.Where(item => item.m_stack == 1 && player.IsItemEquiped(item)).ToArray();
                var amounts = consumed.ToDictionary(item => item, item => item.m_stack);
                try
                {
                    foreach (var item in equipped) player.UnequipItem(item);
                    foreach (var item in consumed)
                        if (item.m_stack == 1) list.Remove(item); else item.m_stack--;
                    list.AddRange(returned);
                    foreach (var slot in slots)
                    {
                        data.Set(Key(slot), encoded[slot]);
                        ApplyVisual(data, slot, incoming[slot]);
                    }
                }
                catch (Exception ex)
                {
                    list.Clear(); list.AddRange(before);
                    foreach (var pair in amounts) pair.Key.m_stack = pair.Value;
                    foreach (var slot in slots)
                    {
                        data.Set(Key(slot), _saved[slot]);
                        ApplyVisual(data, slot, _original[slot]);
                    }
                    foreach (var item in equipped) player.EquipItem(item, false);
                    try { InventoryChanged.Invoke(inventory, new object[] { false, false }); }
                    catch (Exception refresh) { Plugin.Log.LogWarning("Could not update the inventory after undoing the equipment changes: " + refresh); }
                    Plugin.Log.LogWarning("Could not save shopkeeper equipment. The changes were undone: " + ex);
                    error = "Could not save equipment.";
                    return false;
                }
                try { InventoryChanged.Invoke(inventory, new object[] { true, false }); }
                catch (Exception ex) { Plugin.Log.LogWarning("Could not update the inventory after changing shopkeeper equipment: " + ex); }
                // The appearance editor sends the completed equipment and cosmetic data together.
                error = "";
                return true;
            }
        }

        private static bool TryRead(ZDO data, VisSlot slot, out ItemDrop.ItemData item)
        {
            item = null;
            var bytes = data.GetByteArray(Key(slot));
            if (bytes == null || bytes.Length == 0) return true;
            try
            {
                var package = new ZPackage(bytes);
                var version = (global::Version.Item)package.ReadByte();
                if (version < global::Version.Item.NewCheats || version > global::Version.c_ItemDataVersion)
                    return false;
                var loaded = ItemDrop.ItemData.Load(package, version);
                var prefab = ObjectDB.instance.GetItemPrefab(loaded.prefabHash);
                var template = prefab?.GetComponent<ItemDrop>()?.m_itemData;
                if (template == null || loaded.itemData.m_stack != 1) return false;
                item = template.Clone();
                package.SetPos(1);
                ItemDrop.ItemData.Load(package, item, version);
                item.m_dropPrefab = prefab;
                item.m_equipped = false;
                return true;
            }
            catch (Exception e)
            {
                Plugin.LogWarningOnce("Shopkeeper equipment could not be loaded: " + e);
                return false;
            }
        }

        private static bool Fail(Player player, string message)
        {
            player.Message(MessageHud.MessageType.Center, message);
            return false;
        }

        private static int OutfitHash(MerchantTuning.AppearanceDefinition outfit, VisSlot slot)
        {
            string prefab;
            switch (slot)
            {
                case VisSlot.Chest: prefab = outfit.Chest; break;
                case VisSlot.Legs: prefab = outfit.Legs; break;
                case VisSlot.Helmet: prefab = outfit.Helmet; break;
                case VisSlot.Shoulder: prefab = outfit.Cape; break;
                case VisSlot.HandRight: prefab = outfit.RightHand; break;
                case VisSlot.HandLeft: prefab = outfit.LeftHand; break;
                default: return 0;
            }
            return string.IsNullOrEmpty(prefab) ? 0 : prefab.GetStableHashCode();
        }

        private static void ApplyVisual(ZDO data, VisSlot slot, ItemDrop.ItemData item,
            MerchantTuning.AppearanceDefinition outfit = null)
        {
            int hash = item == null ? OutfitHash(outfit ?? ShopkeeperRegistration.DefaultAppearance, slot) : item.m_dropPrefab.name.GetStableHashCode();
            int quality = item?.m_quality ?? 1;
            int variant = item?.m_variant ?? 0;
            switch (slot)
            {
                case VisSlot.Chest:
                    data.Set(ZDOVars.s_chestItem, hash);
                    break;
                case VisSlot.Legs:
                    data.Set(ZDOVars.s_legItem, hash);
                    break;
                case VisSlot.Helmet: data.Set(ZDOVars.s_helmetItem, hash); break;
                case VisSlot.Utility: data.Set(ZDOVars.s_utilityItem, hash); break;
                case VisSlot.Shoulder:
                    data.Set(ZDOVars.s_shoulderItem, hash);
                    data.Set(ZDOVars.s_shoulderItemVariant, variant);
                    data.Set(ZDOVars.s_shoulderItemQuality, quality);
                    break;
                case VisSlot.HandLeft:
                    data.Set(ZDOVars.s_leftItem, hash);
                    data.Set(ZDOVars.s_leftItemVariant, variant);
                    data.Set(ZDOVars.s_leftItemQuality, quality);
                    break;
                case VisSlot.HandRight:
                    data.Set(ZDOVars.s_rightItem, hash);
                    data.Set(ZDOVars.s_rightItemQuality, quality);
                    break;
                case VisSlot.BackLeft:
                    data.Set(ZDOVars.s_leftBackItem, hash);
                    data.Set(ZDOVars.s_leftBackItemVariant, variant);
                    data.Set(ZDOVars.s_leftBackItemQuality, quality);
                    break;
                case VisSlot.BackRight:
                    data.Set(ZDOVars.s_rightBackItem, hash);
                    data.Set(ZDOVars.s_rightBackItemQuality, quality);
                    break;
            }
        }
    }
}
