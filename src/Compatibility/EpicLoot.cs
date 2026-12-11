using System.Collections.ObjectModel;
using System;

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Linq;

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
            var settings = ByTier[safeTier];
            var quantities = grand ? settings.Grand : settings.Standard;
            int[] amounts = { quantities.Dust, quantities.Essence, quantities.Reagent, quantities.Shard, quantities.Runestone };
            string rarity = EpicRarityNames.Suffix(rng.Next(100) < settings.BonusChance ? settings.BonusRarity : settings.Rarity);
            var result = new List<RewardItemSpec>(5);
            for (int i = 0; i < RewardFamilies.Length; i++)
            {

                if (amounts[i] > 0)
                {
                    result.Add(new RewardItemSpec { Prefab = RewardFamilies[i] + rarity, Amount = amounts[i] });
                }
            }

            return result.ToArray();
        }

        // Grand preferred slots earn double credit. Respect minimum recipe costs.
        private static RewardItemSpec[] ScaleEnchantingRewards(RewardItemSpec[] baseline, int units, Random rng)
        {
            if (baseline.Length == 0)
            {

                return System.Array.Empty<RewardItemSpec>();
            }

            units = Math.Max(1, Math.Min(16, units));
            string rarity = baseline[0].Prefab.StartsWith(Dust, StringComparison.Ordinal)
                ? baseline[0].Prefab.Substring(Dust.Length) : "";
            if (string.IsNullOrEmpty(rarity))
            {

                return baseline;
            }

            int runeCount = 0, shardCount = 0;
            for (int i = 0; i < units; ++i)
            {
                if (rng.Next(2) == 0)
                {
                    runeCount++;
                }
                else
                {
                    shardCount++;
                }
            }
            int materialMinimum = EnchantingMaterials * runeCount +
                AugmentingMaterials * shardCount;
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
            {
                result.Add(new RewardItemSpec
                {
                    Prefab = Runestone + rarity,
                    Amount = runeCount
                });
            }

            if (shardCount > 0)
            {

                result.Add(new RewardItemSpec
                {
                    Prefab = Shard + rarity,
                    Amount = shardCount
                });
            }

            return result.ToArray();
        }

        private static int EnchantingMaterials { get; } = 5;
        private static int AugmentingMaterials { get; } = 1;
        private static IReadOnlyDictionary<int, EpicLootTier> ByTier { get; } = new ReadOnlyDictionary<int, EpicLootTier>(new EpicLootTier[]
            {
                // tier, rarity, bonus rarity, bonus chance, standard amounts, grand amounts (null = standard)
                new EpicLootTier(1, EpicRarity.Magic, EpicRarity.Rare, 10, new EpicLootAmounts(4, 2, 1, 0, 0), null),
                new EpicLootTier(2, EpicRarity.Rare, EpicRarity.Epic, 10, new EpicLootAmounts(5, 2, 1, 0, 0), null),
                new EpicLootTier(3, EpicRarity.Epic, EpicRarity.Epic, 0, new EpicLootAmounts(6, 3, 1, 1, 0), null),
                new EpicLootTier(4, EpicRarity.Epic, EpicRarity.Legendary, 10, new EpicLootAmounts(7, 3, 2, 1, 0), new EpicLootAmounts(11, 5, 3, 2, 0)),
                new EpicLootTier(5, EpicRarity.Epic, EpicRarity.Legendary, 30, new EpicLootAmounts(9, 4, 2, 1, 0), new EpicLootAmounts(14, 6, 3, 2, 0)),
                new EpicLootTier(6, EpicRarity.Legendary, EpicRarity.Mythic, 40, new EpicLootAmounts(11, 4, 3, 2, 0), new EpicLootAmounts(17, 6, 5, 3, 0)),
                new EpicLootTier(7, EpicRarity.Mythic, EpicRarity.Ancient, 40, new EpicLootAmounts(13, 5, 3, 2, 1), new EpicLootAmounts(20, 8, 5, 3, 2)),
            }.ToDictionary(x => x.Tier));
        internal sealed class EpicLootAmounts
        {
            internal int Dust { get; }
            internal int Essence { get; }
            internal int Reagent { get; }
            internal int Shard { get; }
            internal int Runestone { get; }

            internal EpicLootAmounts(int dust, int essence, int reagent, int shard, int runestone)
            {
                Dust = dust;
                Essence = essence;
                Reagent = reagent;
                Shard = shard;
                Runestone = runestone;
            }
        }
        internal sealed class EpicLootTier
        {
            internal int Tier { get; }
            internal EpicRarity Rarity { get; }
            internal EpicRarity BonusRarity { get; }
            internal int BonusChance { get; }
            internal EpicLootAmounts Standard { get; }
            internal EpicLootAmounts Grand { get; }

            internal EpicLootTier(int tier, EpicRarity rarity, EpicRarity bonusRarity, int bonusChance,
                EpicLootAmounts standard, EpicLootAmounts grand)
            {
                Tier = tier;
                Rarity = rarity;
                BonusRarity = bonusRarity;
                BonusChance = bonusChance;
                Standard = standard;
                Grand = grand ?? standard;
            }
        }
    }
}

namespace ValeriusYAMM
{
    internal enum EpicRarity
    {
        Magic, Rare, Epic, Legendary, Mythic, Ancient
    }

    internal static class EpicRarityNames
    {
        internal static string Suffix(EpicRarity rarity)
        {
            switch (rarity)
            {
                case EpicRarity.Magic:
                    return "Magic";
                case EpicRarity.Rare:
                    return "Rare";
                case EpicRarity.Epic:
                    return "Epic";
                case EpicRarity.Legendary:
                    return "Legendary";
                case EpicRarity.Mythic:
                    return "Mythic";
                case EpicRarity.Ancient:
                    return "Ancient";
                default:
                    throw new ArgumentOutOfRangeException(nameof(rarity));
            }
        }
    }
}
