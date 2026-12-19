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
        private static readonly string[] DustPrefabs = ((EpicRarity[])Enum.GetValues(typeof(EpicRarity)))
            .Select(rarity => Dust + EpicRarityNames.Suffix(rarity)).ToArray();

        internal static bool Present => DustPrefabs.Any(Compatibility.Registered);

        private static readonly Dictionary<EpicRarity, CompatibilitySettings> Settings =
            new Dictionary<EpicRarity, CompatibilitySettings>();
        private static readonly int[] DefaultTiers = { 1, 1, 2, 4, 6, 7 };

        internal static void Bind(BepInEx.Configuration.ConfigFile config)
        {
            foreach (EpicRarity rarity in Enum.GetValues(typeof(EpicRarity)))
                Settings[rarity] = new CompatibilitySettings(config, "Compatibility - Epic Loot",
                    rarity.ToString(), DefaultTiers[(int)rarity]);
        }

        internal static RewardItemSpec[] Rewards(int tier, bool grand, int units, Random rng)
        {
            var baseline = ByTier[Math.Max(1, Math.Min(Progression.MaximumTier, tier))];
            // Retain the existing primary/bonus bias. Other unlocked rarities have a small base weight.
            var candidates = Settings.Where(p => p.Value.Available(tier) && HasMaterials(p.Key))
                .Select(p => new
                {
                    Rarity = p.Key,
                    Weight = p.Value.Weight * (
                        (p.Key == baseline.Rarity ? 100 - baseline.BonusChance : 0) +
                        (p.Key == baseline.BonusRarity ? baseline.BonusChance : 0) +
                        (p.Key != baseline.Rarity && p.Key != baseline.BonusRarity ? 1 : 0))
                }).Where(p => p.Weight > 0).OrderBy(p => p.Rarity).ToArray();
            if (candidates.Length == 0) return Array.Empty<RewardItemSpec>();
            double roll = rng.NextDouble() * candidates.Sum(p => p.Weight);
            var choice = candidates.Last().Rarity;
            foreach (var candidate in candidates)
            {
                roll -= candidate.Weight;
                if (roll < 0) { choice = candidate.Rarity; break; }
            }

            var setting = Settings[choice];
            var amounts = grand ? baseline.Grand : baseline.Standard;
            string suffix = EpicRarityNames.Suffix(choice);
            units = Math.Max(1, Math.Min(16, units));
            bool rune = Compatibility.Registered(Runestone + suffix);
            bool shard = Compatibility.Registered(Shard + suffix);
            int runes = 0, shards = 0;
            for (int i = 0; i < units; i++)
            {
                if (rune && (!shard || rng.Next(2) == 0)) runes++;
                else shards++;
            }

            // A usable bundle requires all three base materials and at least one catalyst.
            int baseCount = 3 + (runes > 0 ? 1 : 0) + (shards > 0 ? 1 : 0);
            int target = Math.Max(4, CompatibilitySettings.Scale(baseCount, setting.Count, rune && shard ? 5 : 4));
            if (target == 4 && runes > 0 && shards > 0)
            {
                if (rng.Next(2) == 0) { runes += shards; shards = 0; }
                else { shards += runes; runes = 0; }
            }
            else if (target == 5 && rune && shard)
            {
                if (runes == 0) { runes = 1; shards = Math.Max(1, shards - 1); }
                if (shards == 0) { shards = 1; runes = Math.Max(1, runes - 1); }
            }

            runes = CompatibilitySettings.Scale(runes, setting.Quantity, TransferLimits.MaximumItemAmount);
            shards = CompatibilitySettings.Scale(shards, setting.Quantity, TransferLimits.MaximumItemAmount);
            int materialMinimum = EnchantingMaterials * runes + AugmentingMaterials * shards;
            int[] baseAmounts = { amounts.Dust, amounts.Essence, amounts.Reagent };
            var result = new List<RewardItemSpec>(5);
            for (int i = 0; i < MaterialFamilies.Length; i++)
                result.Add(new RewardItemSpec { Prefab = MaterialFamilies[i] + suffix,
                    Amount = Math.Max(materialMinimum, CompatibilitySettings.Scale(baseAmounts[i] * units,
                        setting.Quantity, TransferLimits.MaximumItemAmount)) });
            if (runes > 0) result.Add(new RewardItemSpec { Prefab = Runestone + suffix, Amount = runes });
            if (shards > 0) result.Add(new RewardItemSpec { Prefab = Shard + suffix, Amount = shards });
            return result.ToArray();
        }

        private static bool HasMaterials(EpicRarity rarity)
        {
            string suffix = EpicRarityNames.Suffix(rarity);
            return MaterialFamilies.All(f => Compatibility.Registered(f + suffix)) &&
                (Compatibility.Registered(Runestone + suffix) || Compatibility.Registered(Shard + suffix));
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
