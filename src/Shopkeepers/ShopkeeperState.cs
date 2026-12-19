using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusYAMM
{
    // One ledger per placed merchant. Price 0 means the item is not offered.
    internal sealed class ShopkeeperListing
    {
        internal string Prefab;
        internal int Stock, SellPrice;
    }

    internal sealed class ShopkeeperState
    {
        internal const string LedgerKey = "YAMM_ShopkeeperLedger";
        internal const int MaxListings = 64;
        internal const int MaxAmount = 1000000;
        internal int Coins;
        internal readonly List<ShopkeeperListing> Listings = new List<ShopkeeperListing>();
        internal ShopkeeperListing Find(string prefab) => Listings.Find(row => row.Prefab == prefab);

        internal static bool TryRead(ShopkeeperInteraction merchant, out ShopkeeperState state)
        {
            state = new ShopkeeperState();
            return merchant != null && merchant.Valid && TryDecode(merchant.Data.GetString(LedgerKey), out state);
        }

        internal static bool TryDecode(string encoded, out ShopkeeperState state)
        {
            state = new ShopkeeperState();
            if (string.IsNullOrEmpty(encoded)) return true;
            if (encoded.Length > 32768) return false;
            try
            {
                var package = new ZPackage(encoded);
                if (package.ReadInt() != 1) return false;
                state.Coins = package.ReadInt();
                int count = package.ReadInt();
                if (!Bounded(state.Coins) || count < 0 || count > MaxListings) return false;
                for (int i = 0; i < count; i++)
                {
                    var row = new ShopkeeperListing
                    {
                        Prefab = package.ReadString(), Stock = package.ReadInt()
                    };
                    // Keep the v1 layout to read existing saved ledgers without losing assets.
                    int legacyBuyPrice = package.ReadInt();
                    row.SellPrice = package.ReadInt();
                    if (string.IsNullOrWhiteSpace(row.Prefab) || row.Prefab.Length > 128 ||
                        state.Find(row.Prefab) != null || !Bounded(row.Stock) ||
                        !Bounded(legacyBuyPrice) || !Bounded(row.SellPrice)) return false;
                    state.Listings.Add(row);
                }
                return true;
            }
            catch (Exception ex)
            {
                Plugin.LogWarningOnce("Could not read the shopkeeper stock and earnings: " + ex.Message);
                return false;
            }
        }

        internal string Encode()
        {
            var package = new ZPackage();
            package.Write(1);
            package.Write(Coins);
            package.Write(Listings.Count);
            foreach (var row in Listings)
            {
                package.Write(row.Prefab);
                package.Write(row.Stock);
                package.Write(0); // Retired buying-price slot.
                package.Write(row.SellPrice);
            }
            return package.GetBase64();
        }

        internal static bool Bounded(int n) => n >= 0 && n <= MaxAmount;

        internal static ItemDrop Item(string prefab) =>
            ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(prefab)?.GetComponent<ItemDrop>();

        // The ledger stores quantities, not physical inventory stacks.
        // Keep the existing serialized and transaction amount bound.
        internal static int DepositCapacity(string prefab, int stock) =>
            Supported(prefab) && Bounded(stock) ? MaxAmount - stock : 0;

        // Quantity-only ledger deliberately excludes equipment, custom data, variants and unique items.
        internal static bool Supported(string prefab)
        {
            var item = Item(prefab)?.m_itemData;
            return item != null && item.m_shared != null && item.m_shared.m_maxStackSize > 1 &&
                item.m_shared.m_maxQuality == 1 && item.m_shared.m_variants <= 1 && !item.m_shared.m_questItem;
        }

        internal static string PrefabOf(ItemDrop.ItemData item) =>
            item?.m_dropPrefab == null ? "" : Utils.GetPrefabName(item.m_dropPrefab);

        internal static bool Eligible(ItemDrop.ItemData item, string prefab) =>
            item != null && PrefabOf(item) == prefab && Supported(prefab) &&
            item.m_quality == 1 && item.m_variant == 0 && !item.m_equipped &&
            item.m_crafterID == 0 && !item.m_cheated &&
            (item.m_customData == null || item.m_customData.Count == 0) &&
            item.m_worldLevel == Game.m_worldLevel;

        internal static int Count(Inventory inv, string prefab) =>
            inv.GetAllItems().Where(item => Eligible(item, prefab)).Sum(item => item.m_stack);
    }

}
