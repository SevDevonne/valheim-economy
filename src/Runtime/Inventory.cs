using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private static bool DeliverReward(Player player, RewardItemSpec reward) =>
            reward != null && DeliverReward(player, reward.Prefab, reward.Amount);

        private static bool DeliverReward(Player player, string prefab, int amount) =>
            amount > 0 && DeliverItems(player, prefab, amount) == amount;

        private static int DeliverItems(Player player, string prefabName, int amount, bool dropOverflow = true)
        {
            if (player == null || ObjectDB.instance == null || amount <= 0)
            {
                return 0;
            }

            var template = CreateInventoryTemplate(prefabName);
            if (template == null) return 0;

            Inventory inventory = player.GetInventory();
            if (inventory == null)
            {

                return 0;
            }

            int remaining = amount;
            int maximumStackSize = Math.Max(1, template.m_shared.m_maxStackSize);
            while (remaining > 0)
            {
                long capacity = GetInventoryCapacity(inventory, template, maximumStackSize);
                int quantity = (int)Math.Min(capacity, Math.Min(remaining, maximumStackSize));
                if (quantity == 0 || !inventory.CanAddItem(template, quantity))
                {
                    break;
                }

                ItemDrop.ItemData stack = template.Clone();
                stack.m_stack = quantity;
                // A failed AddItem may still add items. Do not retry.
                if (!inventory.AddItem(stack))
                {

                    throw new System.InvalidOperationException("Inventory changed during item delivery.");
                }

                remaining -= quantity;
            }
            while (dropOverflow && remaining > 0)
            {
                int quantity = Math.Min(remaining, maximumStackSize);
                Vector3 position = player.transform.position + player.transform.forward * .65f + Vector3.up * .6f;
                ItemDrop spawned = ItemDrop.DropItem(template, quantity, position, Quaternion.identity);
                ZNetView view = spawned == null ? null : spawned.GetComponent<ZNetView>();
                if (view == null || !view.IsValid() || !view.IsOwner())
                {

                    throw new System.InvalidOperationException(string.Format("World item drop failed: {0}", prefabName));
                }

                remaining -= quantity;
            }
            return amount - remaining;
        }

        internal const string InventorySpaceMessage = "Not enough inventory space.";

        // Simulate ordered changes using vanilla's stack matching rules. Positive
        // amounts are deliveries; negative amounts are payments from local inventory.
        private static bool CanFitInventoryChanges(IEnumerable<KeyValuePair<string, long>> changes,
            bool shopkeeperPayment = false, bool allowNearbyPayment = false)
        {
            var inventory = Player.m_localPlayer?.GetInventory();
            if (inventory == null || ObjectDB.instance == null) return false;
            var stacks = inventory.GetAllItems().Select(item => item.Clone()).ToList();
            int slots = inventory.GetWidth() * inventory.GetHeight();
            foreach (var change in changes)
            {
                if (change.Value == 0) continue;
                var template = CreateInventoryTemplate(change.Key);
                if (template == null) return false;
                if (change.Value < 0)
                {
                    long remaining = -change.Value;
                    foreach (var stack in stacks.ToArray())
                    {
                        if (remaining == 0) break;
                        if (shopkeeperPayment ? !Plugin.IsQuantityLedgerItem(stack, change.Key) :
                            stack.m_shared.m_name != template.m_shared.m_name || stack.m_worldLevel < Game.m_worldLevel) continue;
                        int take = (int)Math.Min(remaining, stack.m_stack);
                        stack.m_stack -= take;
                        remaining -= take;
                        if (stack.m_stack == 0) stacks.Remove(stack);
                    }
                    if (remaining > 0 && !allowNearbyPayment) return false;
                    continue;
                }
                long amount = change.Value;
                int max = Math.Max(1, template.m_shared.m_maxStackSize);
                if (max > 1)
                    foreach (var stack in stacks)
                    {
                        if (amount == 0) break;
                        if (stack.m_shared.m_name != template.m_shared.m_name || stack.m_quality != template.m_quality ||
                            stack.m_worldLevel != template.m_worldLevel) continue;
                        int add = (int)Math.Min(amount, Math.Max(0, stack.m_shared.m_maxStackSize - stack.m_stack));
                        stack.m_stack += add;
                        amount -= add;
                    }
                if (amount > (long)Math.Max(0, slots - stacks.Count) * max) return false;
                while (amount > 0)
                {
                    var stack = template.Clone();
                    stack.m_stack = (int)Math.Min(amount, max);
                    stacks.Add(stack);
                    amount -= stack.m_stack;
                }
            }
            return true;
        }

        private static bool CanFitRewards(IEnumerable<RewardItemSpec> items) => CanFitInventoryChanges(
            items.Where(item => item != null && item.Amount > 0).Select(item => new KeyValuePair<string, long>(item.Prefab, item.Amount)));

        private bool CanFitContributionChanges(string[] prefabs, int[] amounts) => CanFitInventoryChanges(
            prefabs.Select((name, i) => new KeyValuePair<string, long>(name, -(long)amounts[i]))
                .Where(change => !RestrictionsRemoved || change.Value > 0).OrderBy(change => change.Value > 0));

        private static long GetInventoryCapacity(Inventory inventory, ItemDrop.ItemData template, int maximumStackSize)
        {
            long capacity = (long)Math.Max(0, inventory.GetEmptySlots()) * maximumStackSize;
            if (maximumStackSize == 1)
            {
                return capacity;
            }

            // CanAddItem ignores quality; AddItem checks quality and world level.

            foreach (ItemDrop.ItemData existing in inventory.GetAllItems())
            {
                if (existing.m_shared.m_name != template.m_shared.m_name ||
                    existing.m_quality != template.m_quality || existing.m_worldLevel != template.m_worldLevel)
                {
                    continue;
                }

                capacity += Math.Max(0, existing.m_shared.m_maxStackSize - existing.m_stack);
            }
            return capacity;
        }

        internal static ItemDrop.ItemData CreateInventoryTemplate(string prefabName)
        {
            var prefab = ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(prefabName);
            var drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
            if (drop == null || drop.m_itemData == null) return null;
            var template = drop.m_itemData.Clone();
            template.m_dropPrefab = prefab;
            template.m_worldLevel = (byte)Game.m_worldLevel;
            return template;
        }

        // Quantity-only ledger deliberately excludes equipment, custom data, variants and unique items.
        internal static bool SupportsQuantityLedger(string prefab)
        {
            var item = ResolveInventoryItem(prefab)?.m_itemData;
            return item != null && item.m_shared != null && item.m_shared.m_maxStackSize > 1 &&
                item.m_shared.m_maxQuality == 1 && item.m_shared.m_variants <= 1 && !item.m_shared.m_questItem;
        }

        internal static string InventoryPrefabName(ItemDrop.ItemData item) =>
            item?.m_dropPrefab == null ? "" : Utils.GetPrefabName(item.m_dropPrefab);

        internal static bool IsQuantityLedgerItem(ItemDrop.ItemData item, string prefab) =>
            item != null && InventoryPrefabName(item) == prefab && SupportsQuantityLedger(prefab) &&
            item.m_quality == 1 && item.m_variant == 0 && !item.m_equipped &&
            item.m_crafterID == 0 && !item.m_cheated &&
            (item.m_customData == null || item.m_customData.Count == 0) &&
            item.m_worldLevel == Game.m_worldLevel;

        internal static int CountQuantityLedgerItems(Inventory inv, string prefab) =>
            CountMatchingInventoryItems(inv, item => IsQuantityLedgerItem(item, prefab));

        internal static ItemDrop ResolveInventoryItem(string prefab) =>
            ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(prefab)?.GetComponent<ItemDrop>();

        internal static int CountMatchingInventoryItems(Inventory inventory, Func<ItemDrop.ItemData, bool> matches)
        {
            if (inventory == null) return 0;
            int amount = 0;
            foreach (var item in inventory.GetAllItems())
                if (item != null && matches(item)) amount += item.m_stack;
            return amount;
        }

        private static int InventoryAmount(string prefab)
        {
            Player player = Player.m_localPlayer;
            ItemDrop item = ResolveInventoryItem(prefab);
            if (player == null || item == null)
            {
                return 0;
            }

            return CountLocal(player.GetInventory(), item.m_itemData.m_shared.m_name);
        }

        // Exclude nearby containers from payment checks.
        private static int CountLocal(Inventory inventory, string sharedName) =>
            CountMatchingInventoryItems(inventory, item =>
                item.m_shared.m_name == sharedName && item.m_worldLevel >= Game.m_worldLevel);

        // Bypass modded removal methods that can take items from nearby containers.
        private static bool ConsumeLocal(Inventory inventory, string sharedName, int amount)
        {
            if (CountLocal(inventory, sharedName) < amount)
            {

                return false;
            }

            var stacks = inventory.GetAllItems().Where(item => item != null &&
                item.m_shared.m_name == sharedName && item.m_worldLevel >= Game.m_worldLevel).ToArray();
            foreach (ItemDrop.ItemData stack in stacks)
            {
                if (amount <= 0)
                {
                    break;
                }

                int take = Math.Min(amount, stack.m_stack);
                if (!inventory.RemoveItem(stack, take))
                {

                    throw new System.InvalidOperationException(string.Format("Inventory payment was interrupted: {0}.", sharedName));
                }

                amount -= take;
            }
            if (amount != 0)
            {

                throw new System.InvalidOperationException(string.Format("Inventory payment was interrupted: {0}.", sharedName));
            }

            return true;
        }

        private bool ConsumeNetworkItems(string[] prefabs, int[] amounts)
        {
            Player player = Player.m_localPlayer;
            if (player == null || ObjectDB.instance == null)
            {

                return false;
            }

            Inventory inv = player.GetInventory();
            var names = new string[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
            {
                GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabs[i]);
                ItemDrop drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
                if (drop == null || drop.m_itemData == null)
                {
                    return false;
                }

                names[i] = drop.m_itemData.m_shared.m_name;
                if (CountLocal(inv, names[i]) < amounts[i])
                {

                    return false;
                }
            }
            for (int i = 0; i < prefabs.Length; i++)
            {

                if (amounts[i] > 0 && !ConsumeLocal(inv, names[i], amounts[i]))
                {
                    for (int j = 0; j < i; j++)
                    {

                        if (amounts[j] > 0)
                        {

                            if (!DeliverReward(player, prefabs[j], amounts[j]))
                            {

                                throw new System.InvalidOperationException(string.Format("Inventory payment was interrupted: {0}.", prefabs[j]));
                            }
                        }
                    }

                    return false;
                }
            }

            return true;
        }
        private bool ReturnNetworkItems(string[] prefabs, int[] amounts)
        {
            bool delivered = true;
            for (int i = 0; i < prefabs.Length; i++)
            {

                if (amounts[i] > 0)
                {
                    if (!DeliverReward(Player.m_localPlayer, prefabs[i], amounts[i]))
                    {
                        delivered = false;
                        Log.LogError(string.Format("Could not return these items: {1} x {0}.", prefabs[i], amounts[i]));
                    }
                }
            }

            return delivered;
        }

        private static string ItemLabel(string prefab)
        {
            if (string.IsNullOrEmpty(prefab))
            {

                return "";
            }

            if (prefab == "TrophyForestTroll" || prefab == "TrophyTroll")
            {

                return "Troll Trophy";
            }

            GameObject item = ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(prefab);
            ItemDrop drop = item == null ? null : item.GetComponent<ItemDrop>();
            string token = drop == null || drop.m_itemData == null ? null : drop.m_itemData.m_shared.m_name;
            if (string.IsNullOrEmpty(token))
            {

                return prefab;
            }

            if (!token.StartsWith("$", StringComparison.Ordinal))
                return token;
            string label = Jotunn.Managers.LocalizationManager.Instance.TryTranslate(token);
            return string.IsNullOrEmpty(label) || label.StartsWith("$", StringComparison.Ordinal) || label.StartsWith("[", StringComparison.Ordinal)
                ? prefab : label;
        }

    }

}
