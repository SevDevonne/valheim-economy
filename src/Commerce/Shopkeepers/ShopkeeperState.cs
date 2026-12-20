using System;
using System.Collections.Generic;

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

        // The ledger stores quantities, not physical inventory stacks.
        // Keep the existing serialized and transaction amount bound.
        internal static int DepositCapacity(string prefab, int stock) =>
            Plugin.SupportsQuantityLedger(prefab) && Bounded(stock) ? MaxAmount - stock : 0;


    }

}
