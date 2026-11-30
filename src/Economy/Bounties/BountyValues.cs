using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using Random = System.Random;

namespace ValeriusEconomy
{
    internal static partial class BountyCatalog
    {
        internal static ConfigEntry<int> GrandChance;
        internal static ConfigEntry<int> RefreshMinutes;
        private static readonly Random Random = new Random();
        private const int MaximumBountyQuantity = 100000;

        private static readonly HashSet<string> MissingWarnings = new HashSet<string>();

        // Interpolate the quantity from its unlock tier to the maximum tier.
        private static int ScaledQuantity(Commodity entry, int merchantTier)
        {
            int tiersSinceUnlock = Math.Max(0, Math.Min(Progression.MaximumTier, merchantTier) - entry.UnlockTier);
            int tiersToMaximum = Math.Max(1, Progression.MaximumTier - entry.UnlockTier);
            long quantityIncrease = (long)entry.MaxTierQuantity - entry.BaseQuantity;
            int amount = entry.UnlockTier == Progression.MaximumTier ? entry.BaseQuantity :
                entry.BaseQuantity + (int)Math.Round((double)quantityIncrease * tiersSinceUnlock / tiersToMaximum,
                    MidpointRounding.AwayFromZero);
            return Math.Max(1, Math.Min(MaximumBountyQuantity, amount));
        }

        private static int RareQuantity(Commodity entry, int merchantTier, bool grand)
        {
            int standard = ScaledQuantity(entry, merchantTier);
            if (!grand)
                return standard;
            // Rare Grand rewards retain their commodity-specific quantity cap.
            return Math.Max(1, Math.Min(MaximumBountyQuantity, (int)Math.Min((long)entry.GrandQuantityCap,
                Tuning.GrandAmount(standard))));
        }

        private static readonly Lazy<Dictionary<string, int>> BaseValues = new Lazy<Dictionary<string, int>>(() => Commodities
            .GroupBy(x => x.Prefab, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.First().CoinsPerUnit, StringComparer.OrdinalIgnoreCase));

        internal static int BaseUnitValue(string prefab) => BaseValues.Value.TryGetValue(prefab, out int value) ? value : 0;


    }
}
