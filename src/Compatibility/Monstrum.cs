using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ValeriusYAMM
{
    internal static class Monstrum
    {
        internal static BountyCatalog.Commodity[] Commodities() => Items.Select(item =>
            new BountyCatalog.Commodity(MerchantIdentity.Name(item.Merchant), item.Prefab, item.UnlockTier,
                item.BaseQuantity, item.MaxTierQuantity, item.GrandQuantityCap, item.CoinsPerUnit,
                item.GrandOnly, optional: true)).ToArray();

        internal static BuyListing[] Listings() => Items.Where(item => item.BaseStock > 0).Select(item =>
            MerchantBuyCatalog.Listing(MerchantIdentity.Name(item.Merchant), item.Prefab, item.UnlockTier,
                item.BaseUnitPrice, item.BaseStock, optional: true)).ToArray();

        private static IReadOnlyList<MonstrumDefinition> Items { get; } = Array.AsReadOnly(new MonstrumDefinition[]
            {
                // prefab, tier, base quantity, max-tier quantity, grand cap, coins/unit, grand only, unit price, stock
                // Tier 1
                new MonstrumDefinition("FoxMeat_TW", 1, 22, 38, 76, 11, false, 70, 20),
                new MonstrumDefinition("FoxPelt_TW", 1, 15, 40, 80, 12, false, 80, 20),
                new MonstrumDefinition("TrophyFox_TW", 1, 1, 2, 2, 150, false, 0, 0),
                // Tier 2
                new MonstrumDefinition("BlackBearPelt_TW", 2, 9, 14, 28, 27, false, 180, 10),
                new MonstrumDefinition("BearSteak_TW", 2, 9, 14, 28, 27, false, 180, 10),
                new MonstrumDefinition("TrophyBlackBear_TW", 2, 1, 1, 1, 1000, true, 0, 0),
                new MonstrumDefinition("RottingElkMeat_TW", 2, 10, 20, 40, 22, false, 180, 10),
                new MonstrumDefinition("RottenPelt_TW", 2, 10, 20, 40, 22, false, 180, 10),
                new MonstrumDefinition("TrophyRottingElk_TW", 2, 1, 1, 1, 700, true, 0, 0),
                // Tier 3
                new MonstrumDefinition("GrizzlyBearPelt_TW", 3, 9, 14, 28, 35, false, 250, 8),
                new MonstrumDefinition("TrophyGrizzlyBear_TW", 3, 1, 1, 1, 1300, true, 0, 0),
                // Tier 5
                new MonstrumDefinition("ProwlerFang_TW", 5, 3, 5, 10, 70, false, 500, 5),
                new MonstrumDefinition("TrophyProwler_TW", 5, 1, 1, 1, 1300, true, 0, 0),
            });
        internal sealed class MonstrumDefinition : BountyTuning.CommodityDefinition
        {
            internal int BaseUnitPrice { get; }
            internal int BaseStock { get; }

            internal MonstrumDefinition(string prefab, int unlockTier, int baseQuantity, int maxTierQuantity,
                int grandQuantityCap, int coinsPerUnit, bool grandOnly, int baseUnitPrice, int baseStock)
                : base(MerchantId.Beastmaster, prefab, unlockTier, baseQuantity, maxTierQuantity, grandQuantityCap, coinsPerUnit, grandOnly)
            {
                BaseUnitPrice = baseUnitPrice;
                BaseStock = baseStock;
            }
        }
    }
}
