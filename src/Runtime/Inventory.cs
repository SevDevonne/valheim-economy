using System;
using System.Linq;
using UnityEngine;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private static bool DeliverReward(Player player, RewardItemSpec reward) =>
            reward != null && DeliverReward(player, reward.Prefab, reward.Amount);

        private static bool DeliverReward(Player player, string prefab, int amount) =>
            amount > 0 && DeliverItems(player, prefab, amount) == amount;

        private static int DeliverItems(Player player, string prefabName, int amount)
        {
            if (player == null || ObjectDB.instance == null || amount <= 0)
            {
                return 0;
            }

            GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            ItemDrop drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
            if (drop == null || drop.m_itemData == null)
            {
                return 0;
            }

            Inventory inventory = player.GetInventory();
            if (inventory == null)
            {

                return 0;
            }

            ItemDrop.ItemData template = drop.m_itemData.Clone();
            template.m_dropPrefab = prefab;
            template.m_worldLevel = (byte)Game.m_worldLevel;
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
            while (remaining > 0)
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

        private static int InventoryAmount(string prefab)
        {
            Player player = Player.m_localPlayer;
            GameObject itemPrefab = ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(prefab);
            ItemDrop item = itemPrefab == null ? null : itemPrefab.GetComponent<ItemDrop>();
            if (player == null || item == null)
            {
                return 0;
            }

            return CountLocal(player.GetInventory(), item.m_itemData.m_shared.m_name);
        }

        // Exclude nearby containers from payment checks.
        private static int CountLocal(Inventory inventory, string sharedName)
        {
            if (inventory == null)
            {
                return 0;
            }

            int amount = 0;
            foreach (ItemDrop.ItemData item in inventory.GetAllItems())
            {
                if (item != null && item.m_shared.m_name == sharedName && item.m_worldLevel >= Game.m_worldLevel)
                {
                    amount += item.m_stack;
                }
            }

            return amount;
        }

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
                        Log.LogError(string.Format("REFUND DELIVERY FAILURE: {0} x {1}", prefabs[i], amounts[i]));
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
