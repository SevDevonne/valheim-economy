using System;
using System.Linq;
using UnityEngine;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        // Use the same inventory and ground delivery path for trade rewards, purchases, refunds and mail.
        /// <summary>
        /// Delivers a reward using the player's inventory or the existing drop fallback.
        /// </summary>
        private static bool DeliverReward(Player player, RewardItemSpec reward) =>
            reward != null && reward.Amount > 0 && DeliverItems(player, reward.Prefab, reward.Amount) == reward.Amount;

        private static int DeliverItems(Player player, string prefabName, int amount)
        {
            if (player == null || ObjectDB.instance == null || amount <= 0)
                return 0;
            GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            ItemDrop drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
            if (drop == null || drop.m_itemData == null)
                return 0;
            Inventory inventory = player.GetInventory();
            if (inventory == null)
                return 0;
            ItemDrop.ItemData template = drop.m_itemData.Clone();
            template.m_dropPrefab = prefab;
            template.m_worldLevel = (byte)Game.m_worldLevel;
            int remaining = amount;
            int maximumStackSize = Math.Max(1, template.m_shared.m_maxStackSize);
            while (remaining > 0)
            {
                // Inventory change callbacks may alter capacity after each stack.
                long capacity = GetInventoryCapacity(inventory, template, maximumStackSize);
                int quantity = (int)Math.Min(capacity, Math.Min(remaining, maximumStackSize));
                // Respect additional inventory restrictions imposed by other mods.
                if (quantity == 0 || !inventory.CanAddItem(template, quantity))
                    break;

                ItemDrop.ItemData stack = template.Clone();
                stack.m_stack = quantity;
                // A failed AddItem may already have added some items, so never retry or drop that stack.
                if (!inventory.AddItem(stack))
                    throw Errors.Operation(Failure.InventoryDeliveryInterrupted);
                remaining -= quantity;
            }
            while (remaining > 0)
            {
                int quantity = Math.Min(remaining, maximumStackSize);
                Vector3 position = player.transform.position + player.transform.forward * .65f + Vector3.up * .6f;
                ItemDrop spawned = ItemDrop.DropItem(template, quantity, position, Quaternion.identity);
                ZNetView view = spawned == null ? null : spawned.GetComponent<ZNetView>();
                if (view == null || !view.IsValid() || !view.IsOwner())
                    throw Errors.Operation(Failure.ItemDropFailed, prefabName);
                remaining -= quantity;
            }
            return amount - remaining;
        }

        private static long GetInventoryCapacity(Inventory inventory, ItemDrop.ItemData template, int maximumStackSize)
        {
            long capacity = (long)Math.Max(0, inventory.GetEmptySlots()) * maximumStackSize;
            if (maximumStackSize == 1)
                return capacity;

            // CanAddItem ignores item quality, but AddItem requires matching quality and world level.
            foreach (ItemDrop.ItemData existing in inventory.GetAllItems())
            {
                if (existing.m_shared.m_name != template.m_shared.m_name ||
                    existing.m_quality != template.m_quality || existing.m_worldLevel != template.m_worldLevel)
                    continue;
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
                return 0;
            return CountLocal(player.GetInventory(), item.m_itemData.m_shared.m_name);
        }

        // Read the actual character inventory list, never container-aware CountItems hooks.
        private static int CountLocal(Inventory inventory, string sharedName)
        {
            if (inventory == null)
                return 0;
            int amount = 0;
            foreach (ItemDrop.ItemData item in inventory.GetAllItems())
                if (item != null && item.m_shared.m_name == sharedName && item.m_worldLevel >= Game.m_worldLevel)
                    amount += item.m_stack;
            return amount;
        }

        // Remove concrete player-owned stacks rather than using the container-aware RemoveItem(string, amount) overload potentially modified by inventory mods.
        private static bool ConsumeLocal(Inventory inventory, string sharedName, int amount)
        {
            if (CountLocal(inventory, sharedName) < amount)
                return false;
            var stacks = inventory.GetAllItems().Where(item => item != null &&
                item.m_shared.m_name == sharedName && item.m_worldLevel >= Game.m_worldLevel).ToArray();
            foreach (ItemDrop.ItemData stack in stacks)
            {
                if (amount <= 0)
                    break;
                int take = Math.Min(amount, stack.m_stack);
                if (!inventory.RemoveItem(stack, take))
                    throw Errors.Operation(Failure.InventoryPaymentInterrupted, sharedName);
                amount -= take;
            }
            if (amount != 0)
                throw Errors.Operation(Failure.InventoryPaymentInterrupted, sharedName);
            return true;
        }

        /// <summary>
        /// Validates and consumes the requested local payment items.
        /// </summary>
        private bool ConsumeNetworkItems(string[] prefabs, int[] amounts)
        {
            Player player = Player.m_localPlayer;
            if (player == null || ObjectDB.instance == null)
                return false;
            Inventory inv = player.GetInventory();
            var names = new string[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
            {
                GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabs[i]);
                ItemDrop drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
                if (drop == null || drop.m_itemData == null)
                    return false;
                names[i] = drop.m_itemData.m_shared.m_name;
                if (CountLocal(inv, names[i]) < amounts[i])
                    return false;
            }
            for (int i = 0; i < prefabs.Length; i++)
                if (amounts[i] > 0 && !ConsumeLocal(inv, names[i], amounts[i]))
                {
                    for (int j = 0; j < i; j++)
                        if (amounts[j] > 0)
                            if (!DeliverReward(player, new RewardItemSpec { Prefab = prefabs[j], Amount = amounts[j] }))
                                throw Errors.Operation(Failure.InventoryPaymentInterrupted, prefabs[j]);
                    return false;
                }
            return true;
        }
        /// <summary>
        /// Attempts to return all previously consumed payment items.
        /// </summary>
        private bool ReturnNetworkItems(string[] prefabs, int[] amounts)
        {
            bool delivered = true;
            for (int i = 0; i < prefabs.Length; i++)
                if (amounts[i] > 0)
                {
                    if (!DeliverReward(Player.m_localPlayer, new RewardItemSpec { Prefab = prefabs[i], Amount = amounts[i] }))
                    {
                        delivered = false;
                        Log.LogError(Diagnostics.Message(Diagnostic.RefundDeliveryFailed, prefabs[i], amounts[i]));
                    }
                }
            return delivered;
        }
    }
}
