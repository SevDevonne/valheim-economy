using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ValeriusYAMM
{
    internal static class Monstrum
    {
        private static readonly Dictionary<string, CompatibilitySettings> Settings =
            new Dictionary<string, CompatibilitySettings>(StringComparer.Ordinal);

        internal static void Bind(BepInEx.Configuration.ConfigFile config)
        {
            foreach (string category in new[] { "Meat", "Hides and Pelts", "Creature Materials", "Trophies" })
                Settings[category] = new CompatibilitySettings(config, "Compatibility - Monstrum", category, 1);
        }

        private static string Category(string prefab)
        {
            if (prefab.StartsWith("Trophy", StringComparison.Ordinal)) return "Trophies";
            if (prefab.Contains("Meat") || prefab.Contains("Steak")) return "Meat";
            if (prefab.Contains("Pelt") || prefab.Contains("Leather")) return "Hides and Pelts";
            return "Creature Materials";
        }

        private static IEnumerable<MonstrumDefinition> Selected(bool shop)
        {
            // Keep the original catalogue at 1.0; additional verified drops are opt-in via count.
            foreach (var group in Items.Where(i => !shop || i.BaseStock > 0).GroupBy(i => Category(i.Prefab)))
            {
                var setting = Settings[group.Key];
                if (setting.Tier == 0) continue;
                var original = group.Where(i => !i.Extra).ToArray();
                int count = CompatibilitySettings.Scale(original.Length, setting.Count, group.Count());
                foreach (var item in group.OrderBy(i => i.Extra).ThenBy(i => i.UnlockTier).Take(count))
                    yield return item;
            }
        }

        private static HashSet<string> SelectedBounties;
        private static Dictionary<string, int> RemoteBounties = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static bool BountyOffered(string prefab) => SelectedBounties.Contains(prefab);
        internal static bool BountyAvailable(string prefab, int localTier, int tier)
        {
            if (ZNet.instance != null && !ZNet.instance.IsServer())
                return RemoteBounties.TryGetValue(prefab, out int serverTier) && serverTier <= tier;
            return BountyOffered(prefab) && localTier <= tier;
        }

        internal static void WriteSnapshot(ZPackage packet)
        {
            var rows = Items.Where(i => BountyOffered(i.Prefab) && Compatibility.Registered(i.Prefab)).ToArray();
            packet.Write(rows.Length);
            foreach (var item in rows)
            {
                packet.Write(item.Prefab);
                packet.Write(Math.Max(item.UnlockTier, Settings[Category(item.Prefab)].Tier));
            }
        }

        internal static Dictionary<string, int> ReadSnapshot(ZPackage packet)
        {
            int count = packet.ReadInt();
            if (count < 0 || count > Items.Count)
                throw new System.IO.InvalidDataException("Invalid compatibility catalogue size.");
            var rows = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                string prefab = packet.ReadString();
                int tier = packet.ReadInt();
                if (!Items.Any(item => item.Prefab == prefab) || tier < 1 || tier > Progression.MaximumTier ||
                    rows.ContainsKey(prefab))
                    throw new System.IO.InvalidDataException("Invalid compatibility catalogue entry.");
                rows.Add(prefab, tier);
            }
            return rows;
        }

        internal static void ApplySnapshot(Dictionary<string, int> rows) => RemoteBounties = rows;
        internal static void ResetSnapshot() => RemoteBounties.Clear();
        internal static BountyCatalog.Commodity[] Commodities()
        {
            SelectedBounties = new HashSet<string>(Selected(false).Select(i => i.Prefab), StringComparer.Ordinal);
            return Items.Select(item =>
            {
                var setting = Settings[Category(item.Prefab)];
                return new BountyCatalog.Commodity(MerchantIdentity.Name(item.Merchant), item.Prefab,
                    Math.Max(item.UnlockTier, setting.Tier), item.BaseQuantity, item.MaxTierQuantity,
                    item.GrandQuantityCap, item.CoinsPerUnit, item.GrandOnly, optional: true);
            }).ToArray();
        }

        internal static double Weight(string prefab) =>
            Settings.TryGetValue(Category(prefab), out var setting) ? setting.Weight : 1d;

        internal static double Quantity(string prefab) =>
            Settings.TryGetValue(Category(prefab), out var setting) ? setting.Quantity : 1d;

        internal static BuyListing[] Listings()
        {
            var offered = new HashSet<string>(Selected(true).Select(i => i.Prefab), StringComparer.Ordinal);
            // Retain every potential row for client-side application of the authoritative snapshot.
            return Items.Where(i => i.BaseStock > 0).Select(item =>
            {
                var setting = Settings[Category(item.Prefab)];
                int stock = offered.Contains(item.Prefab)
                    ? CompatibilitySettings.Scale(item.BaseStock, setting.Quantity, ShopLimits.MaximumBaseStock) : 0;
                return MerchantBuyCatalog.Listing(MerchantIdentity.Name(item.Merchant), item.Prefab,
                    Math.Max(item.UnlockTier, setting.Tier), item.BaseUnitPrice, stock, optional: true);
            }).ToArray();
        }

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
                // Additional documented drops; enabled by raising Item Count above 1.
                new MonstrumDefinition("RazorbackLeather_TW", 2, 10, 20, 40, 22, false, 180, 10, true),
                new MonstrumDefinition("RazorbackTusk_TW", 2, 5, 10, 20, 40, false, 250, 8, true),
                new MonstrumDefinition("TrophyRazorback_TW", 2, 1, 2, 2, 700, true, 0, 0, true),
                new MonstrumDefinition("TrophyCrawler_TW", 3, 1, 2, 2, 1000, true, 0, 0, true),
                new MonstrumDefinition("TrophyObsidianGolem_TW", 4, 1, 2, 2, 1300, true, 0, 0, true),
                new MonstrumDefinition("LoxBone_TW", 5, 3, 5, 10, 70, false, 500, 5, true),
                new MonstrumDefinition("DNBearPelt_TW", 7, 3, 6, 12, 100, false, 500, 5, true),
                new MonstrumDefinition("TrophyBearDeepNorth_TW", 7, 1, 1, 1, 2000, true, 0, 0, true),
            });
        internal sealed class MonstrumDefinition : BountyTuning.CommodityDefinition
        {
            internal int BaseUnitPrice { get; }
            internal int BaseStock { get; }
            internal bool Extra { get; }

            internal MonstrumDefinition(string prefab, int unlockTier, int baseQuantity, int maxTierQuantity,
                int grandQuantityCap, int coinsPerUnit, bool grandOnly, int baseUnitPrice, int baseStock, bool extra = false)
                : base(MerchantId.Beastmaster, prefab, unlockTier, baseQuantity, maxTierQuantity, grandQuantityCap, coinsPerUnit, grandOnly)
            {
                BaseUnitPrice = baseUnitPrice;
                BaseStock = baseStock;
                Extra = extra;
            }
        }
    }
}
