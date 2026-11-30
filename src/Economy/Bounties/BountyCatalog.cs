using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    internal static partial class BountyCatalog
    {
        internal sealed class Commodity
        {
            internal readonly string Merchant, Prefab;
            internal readonly int UnlockTier, BaseQuantity, MaxTierQuantity, GrandQuantityCap, CoinsPerUnit;
            internal readonly bool GrandOnly, Optional;

            internal Commodity(string merchant, string prefab, int tier, int baseQuantity, int maxTierQuantity,
                int grandQuantityCap, int coinsPerUnit, bool grandOnly, bool optional = false)
            {
                Merchant = merchant;
                Prefab = prefab;
                UnlockTier = tier;
                BaseQuantity = baseQuantity;
                MaxTierQuantity = maxTierQuantity;
                GrandQuantityCap = grandQuantityCap;
                CoinsPerUnit = coinsPerUnit;
                GrandOnly = grandOnly;
                Optional = optional;
            }
        }

        private static readonly Commodity[] Commodities = Tuning.Commodities.Items
            .Select(x => new Commodity(MerchantIdentity.Name(x.Merchant), x.Prefab,
                x.UnlockTier, x.BaseQuantity, x.MaxTierQuantity,
                x.GrandQuantityCap, x.CoinsPerUnit, x.GrandOnly))
            .Concat(Monstrum.Commodities()).ToArray();

        private static readonly Dictionary<string, Commodity> Balance = Commodities.ToDictionary(
            x => x.Merchant + ":" + x.Prefab, StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Commodity[][]> TierLists = Commodities.GroupBy(x => x.Merchant)
            .ToDictionary(group => group.Key, group => Enumerable.Range(1, Progression.MaximumTier)
                .Select(tier => group.Where(x => x.UnlockTier == tier).ToArray()).ToArray());
    }
}
