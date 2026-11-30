using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    internal static class EpicLoot
    {
        private const string Dust = "Dust";
        private const string Essence = "Essence";
        private const string Reagent = "Reagent";
        private const string Shard = "Shard";
        private const string Runestone = "Runestone";
        private static readonly string[] MaterialFamilies = { Dust, Essence, Reagent };
        private static readonly string[] RewardFamilies = { Dust, Essence, Reagent, Shard, Runestone };
        private static readonly string[] DustPrefabs = ((EpicRarity[])Enum.GetValues(typeof(EpicRarity)))
            .Select(rarity => Dust + EpicRarityNames.Suffix(rarity)).ToArray();

        internal static bool Present => DustPrefabs.Any(Compatibility.Registered);

        internal static RewardItemSpec[] Rewards(int tier, bool grand, int units, Random rng) =>
            Compatibility.Available(ScaleEnchantingRewards(MakeBaseRewards(tier, grand, rng), units, rng));

        private static RewardItemSpec[] MakeBaseRewards(int tier, bool grand, Random rng)
        {
            int safeTier = Math.Max(1, Math.Min(Progression.MaximumTier, tier));
            var settings = Tuning.EpicLoot.ByTier[safeTier];
            var quantities = grand ? settings.Grand : settings.Standard;
            int[] amounts = { quantities.Dust, quantities.Essence, quantities.Reagent, quantities.Shard, quantities.Runestone };
            string rarity = EpicRarityNames.Suffix(rng.Next(100) < settings.BonusChance ? settings.BonusRarity : settings.Rarity);
            var result = new List<RewardItemSpec>(5);
            for (int i = 0; i < RewardFamilies.Length; i++)
                if (amounts[i] > 0)
                    result.Add(new RewardItemSpec { Prefab = RewardFamilies[i] + rarity, Amount = amounts[i] });
            return result.ToArray();
        }

        // Standard slots grant one enchanting/augmenting credit, the Grand preferred slot two; floor materials at recipe costs (5 each for enchanting, 1 for augmenting).
        private static RewardItemSpec[] ScaleEnchantingRewards(RewardItemSpec[] baseline, int units, Random rng)
        {
            if (baseline == null || baseline.Length == 0)
                return new RewardItemSpec[0];
            units = Math.Max(1, Math.Min(16, units));
            string rarity = baseline[0].Prefab.StartsWith(Dust, StringComparison.Ordinal)
                ? baseline[0].Prefab.Substring(Dust.Length) : "";
            if (string.IsNullOrEmpty(rarity))
                return baseline;
            int runeCount = 0, shardCount = 0;
            for (int i = 0; i < units; ++i)
            {
                if (rng.Next(2) == 0)
                    runeCount++;
                else
                    shardCount++;
            }
            int materialMinimum = Tuning.EpicLoot.EnchantingMaterials * runeCount +
                Tuning.EpicLoot.AugmentingMaterials * shardCount;
            var result = new List<RewardItemSpec>(5);
            foreach (string family in MaterialFamilies)
            {
                RewardItemSpec old = baseline.FirstOrDefault(r => r.Prefab == family + rarity);
                int scaled = old == null ? 0 : (int)Math.Min(int.MaxValue, (long)old.Amount * units);
                result.Add(new RewardItemSpec
                {
                    Prefab = family + rarity,
                    Amount = Math.Max(scaled, materialMinimum)
                });
            }
            if (runeCount > 0)
                result.Add(new RewardItemSpec
                {
                    Prefab = Runestone + rarity,
                    Amount = runeCount
                });
            if (shardCount > 0)
                result.Add(new RewardItemSpec
                {
                    Prefab = Shard + rarity,
                    Amount = shardCount
                });
            return result.ToArray();
        }
    }
}
