using System;
using UnityEngine;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private static string TradeMessage(TradeCheck check)
        {
            switch (check.Status)
            {
                case TradeStatus.Settling:
                    return "Waiting for bounty settlement";
                case TradeStatus.Waiting:
                    return "Waiting for the server";
                case TradeStatus.Cooldown:
                    return "Next trade in " + FormatCooldown(check.RemainingCooldownTicks);
                case TradeStatus.MissingItem:
                    return "Missing item prefab: " + check.Prefab;
                case TradeStatus.MissingReward:
                    return "Missing reward prefab: " + check.Prefab;
                case TradeStatus.Postage:
                    return "Not enough coins for postage.";
                case TradeStatus.Ready:
                    return "Ready to submit";
                default:
                    return "Bounty requirements not met";
            }
        }

        private static string PurchaseMessage(PurchaseStatus status)
        {
            switch (status)
            {
                case PurchaseStatus.Waiting:
                    return "Waiting for server economy state.";
                case PurchaseStatus.InvalidListing:
                    return "Invalid or unavailable listing.";
                case PurchaseStatus.NotOffered:
                    return "Item not offered this refresh.";
                case PurchaseStatus.BountyReserved:
                    return "Requested by your current bounty. Temporarily unavailable.";
                case PurchaseStatus.OutOfStock:
                    return "OUT OF STOCK: Restocks hourly.";
                case PurchaseStatus.QuantityTooLarge:
                    return "Quantity too large.";
                case PurchaseStatus.MissingCoins:
                    return "Coins item unavailable.";
                case PurchaseStatus.InsufficientCoins:
                    return "Not enough Coins.";
                case PurchaseStatus.Ready:
                    return "Ready to purchase.";
                default:
                    throw new ArgumentOutOfRangeException(nameof(status));
            }
        }

        private static string ItemLabel(string prefab)
        {
            if (string.IsNullOrEmpty(prefab))
                return "";
            if (prefab == "TrophyForestTroll" || prefab == "TrophyTroll")
                return "Troll Trophy";
            GameObject item = ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(prefab);
            ItemDrop drop = item == null ? null : item.GetComponent<ItemDrop>();
            string token = drop == null || drop.m_itemData == null ? null : drop.m_itemData.m_shared.m_name;
            if (string.IsNullOrEmpty(token) || Localization.instance == null)
                return prefab;
            string label = Localization.instance.Localize(token);
            return string.IsNullOrEmpty(label) || label.StartsWith("$", StringComparison.Ordinal)
                ? prefab : label;
        }

        private static string ToRoman(int n)
        {
            switch (n)
            {
                case 1:
                    return "I";
                case 2:
                    return "II";
                case 3:
                    return "III";
                case 4:
                    return "IV";
                case 5:
                    return "V";
                case 6:
                    return "VI";
                case 7:
                    return "VII";
                default:
                    return "?";
            }
        }
    }
}
