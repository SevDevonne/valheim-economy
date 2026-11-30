using System.Linq;

namespace ValeriusEconomy
{
    internal static class Monstrum
    {
        internal static BountyCatalog.Commodity[] Commodities() => Tuning.Monstrum.Items.Select(item =>
            new BountyCatalog.Commodity(MerchantIdentity.Name(item.Merchant), item.Prefab, item.UnlockTier,
                item.BaseQuantity, item.MaxTierQuantity, item.GrandQuantityCap, item.CoinsPerUnit,
                item.GrandOnly, optional: true)).ToArray();

        internal static BuyListing[] Listings() => Tuning.Monstrum.Items.Where(item => item.BaseStock > 0).Select(item =>
            MerchantBuyCatalog.Listing(MerchantIdentity.Name(item.Merchant), item.Prefab, item.UnlockTier,
                item.BaseUnitPrice, item.BaseStock, optional: true)).ToArray();
    }
}
