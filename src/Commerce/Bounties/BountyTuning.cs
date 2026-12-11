using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ValeriusYAMM
{
    internal static class BountyTuning
    {

        internal static long GrandAmount(long amount) =>
            (amount * GrandNumerator + GrandDenominator - 1) / GrandDenominator;

        internal static IReadOnlyList<CommodityDefinition> Commodities { get; } = Array.AsReadOnly(new CommodityDefinition[]
            {
                // merchant, prefab, tier, base quantity, max-tier quantity, grand cap, coins/unit, grand only
                // Woodland
                // Tier 1
                new CommodityDefinition(MerchantId.Woodland, "Raspberry", 1, 50, 450, 900, 1, false),
                new CommodityDefinition(MerchantId.Woodland, "Blueberries", 1, 45, 405, 810, 2, false),
                new CommodityDefinition(MerchantId.Woodland, "Resin", 1, 29, 50, 100, 8, false),
                new CommodityDefinition(MerchantId.Woodland, "Dandelion", 1, 65, 250, 500, 2, false),
                new CommodityDefinition(MerchantId.Woodland, "Mushroom", 1, 60, 250, 500, 2, false),
                new CommodityDefinition(MerchantId.Woodland, "MushroomYellow", 1, 55, 220, 440, 3, false),
                new CommodityDefinition(MerchantId.Woodland, "Honey", 1, 50, 300, 600, 2, false),
                new CommodityDefinition(MerchantId.Woodland, "Feathers", 1, 26, 45, 90, 9, false),
                // Tier 2
                new CommodityDefinition(MerchantId.Woodland, "Thistle", 2, 65, 230, 460, 3, false),
                new CommodityDefinition(MerchantId.Woodland, "GreydwarfEye", 2, 26, 42, 84, 9, false),
                new CommodityDefinition(MerchantId.Woodland, "Guck", 2, 11, 18, 36, 22, false),
                new CommodityDefinition(MerchantId.Woodland, "Ooze", 2, 16, 26, 52, 15, false),
                new CommodityDefinition(MerchantId.Woodland, "ElderBark", 2, 40, 119, 238, 7, false),
                // Tier 3
                new CommodityDefinition(MerchantId.Woodland, "FreezeGland", 3, 10, 15, 30, 23, false),
                new CommodityDefinition(MerchantId.Woodland, "Crystal", 3, 11, 16, 32, 22, false),
                new CommodityDefinition(MerchantId.Woodland, "BirchSeeds", 3, 12, 27, 54, 34, false),
                // Tier 4
                new CommodityDefinition(MerchantId.Woodland, "Cloudberry", 4, 65, 190, 380, 3, false),
                new CommodityDefinition(MerchantId.Woodland, "LinenThread", 4, 35, 70, 140, 6, false),
                new CommodityDefinition(MerchantId.Woodland, "RoyalJelly", 4, 5, 7, 14, 48, false),
                // Tier 5
                new CommodityDefinition(MerchantId.Woodland, "MushroomMagecap", 5, 65, 190, 380, 3, false),
                new CommodityDefinition(MerchantId.Woodland, "MushroomJotunPuffs", 5, 65, 190, 380, 3, false),
                new CommodityDefinition(MerchantId.Woodland, "Fiddleheadfern", 5, 55, 150, 300, 3, false),
                // Tier 6
                new CommodityDefinition(MerchantId.Woodland, "MushroomSmokePuff", 6, 70, 150, 300, 3, false),
                new CommodityDefinition(MerchantId.Woodland, "CharcoalResin", 6, 9, 10, 20, 27, false),
                new CommodityDefinition(MerchantId.Woodland, "TimberwoodCone", 6, 12, 15, 30, 37, false),
                // Tier 7
                new CommodityDefinition(MerchantId.Woodland, "DeadPulp", 7, 8, 8, 16, 30, false),
                new CommodityDefinition(MerchantId.Woodland, "Ice", 7, 18, 18, 36, 13, false),
                new CommodityDefinition(MerchantId.Woodland, "LuminousLarva", 7, 3, 3, 6, 80, false),
                // Agricultural
                // Tier 1
                new CommodityDefinition(MerchantId.Agricultural, "BeechSeeds", 1, 15, 60, 120, 18, false),
                new CommodityDefinition(MerchantId.Agricultural, "Acorn", 1, 12, 48, 96, 46, false),
                new CommodityDefinition(MerchantId.Agricultural, "Mushroom", 1, 60, 250, 500, 2, false),
                new CommodityDefinition(MerchantId.Agricultural, "MushroomYellow", 1, 55, 220, 440, 3, false),
                new CommodityDefinition(MerchantId.Agricultural, "Raspberry", 1, 50, 450, 900, 1, false),
                new CommodityDefinition(MerchantId.Agricultural, "Blueberries", 1, 45, 405, 810, 2, false),
                // Tier 2
                new CommodityDefinition(MerchantId.Agricultural, "Carrot", 2, 75, 300, 600, 2, false),
                new CommodityDefinition(MerchantId.Agricultural, "CarrotSeeds", 2, 60, 220, 440, 3, false),
                new CommodityDefinition(MerchantId.Agricultural, "PineCone", 2, 15, 44, 88, 16, false),
                // Tier 3
                new CommodityDefinition(MerchantId.Agricultural, "Turnip", 3, 70, 250, 500, 2, false),
                new CommodityDefinition(MerchantId.Agricultural, "TurnipSeeds", 3, 60, 190, 380, 3, false),
                new CommodityDefinition(MerchantId.Agricultural, "Onion", 3, 70, 250, 500, 2, false),
                new CommodityDefinition(MerchantId.Agricultural, "OnionSeeds", 3, 60, 190, 380, 3, false),
                // Tier 4
                new CommodityDefinition(MerchantId.Agricultural, "Barley", 4, 110, 400, 800, 2, false),
                new CommodityDefinition(MerchantId.Agricultural, "Flax", 4, 110, 400, 800, 2, false),
                new CommodityDefinition(MerchantId.Agricultural, "MushroomMagecap", 4, 65, 190, 380, 3, false),
                new CommodityDefinition(MerchantId.Agricultural, "MushroomJotunPuffs", 4, 65, 190, 380, 3, false),
                // Tier 5
                new CommodityDefinition(MerchantId.Agricultural, "Fiddleheadfern", 5, 55, 150, 300, 3, false),
                new CommodityDefinition(MerchantId.Agricultural, "Vineberry", 5, 70, 170, 340, 3, false),
                new CommodityDefinition(MerchantId.Agricultural, "MushroomSmokePuff", 5, 70, 150, 300, 3, false),
                new CommodityDefinition(MerchantId.Agricultural, "Lingonberry", 5, 60, 175, 350, 3, false),
                // Tier 6
                new CommodityDefinition(MerchantId.Agricultural, "Kale", 6, 65, 130, 260, 2, false),
                new CommodityDefinition(MerchantId.Agricultural, "KaleSeeds", 6, 60, 120, 240, 3, false),
                new CommodityDefinition(MerchantId.Agricultural, "Poteitr", 6, 65, 130, 260, 2, false),
                new CommodityDefinition(MerchantId.Agricultural, "PoteitrSeeds", 6, 60, 120, 240, 3, false),
                // Tier 7
                new CommodityDefinition(MerchantId.Agricultural, "BarleyFlour", 7, 50, 50, 100, 4, false),
                new CommodityDefinition(MerchantId.Agricultural, "OatFlour", 7, 40, 40, 80, 6, false),
                new CommodityDefinition(MerchantId.Agricultural, "Oat", 7, 90, 90, 180, 2, false),
                new CommodityDefinition(MerchantId.Agricultural, "OatSeeds", 7, 65, 65, 130, 3, false),
                // Industrial
                // Tier 1
                new CommodityDefinition(MerchantId.Industrial, "Wood", 1, 120, 480, 960, 2, false),
                new CommodityDefinition(MerchantId.Industrial, "Stone", 1, 65, 100, 200, 3, false),
                new CommodityDefinition(MerchantId.Industrial, "Flint", 1, 18, 31, 62, 13, false),
                new CommodityDefinition(MerchantId.Industrial, "Resin", 1, 29, 50, 100, 8, false),
                new CommodityDefinition(MerchantId.Industrial, "RoundLog", 1, 60, 240, 480, 4, false),
                new CommodityDefinition(MerchantId.Industrial, "CopperOre", 1, 14, 24, 48, 17, false),
                new CommodityDefinition(MerchantId.Industrial, "TinOre", 1, 19, 33, 66, 13, false),
                new CommodityDefinition(MerchantId.Industrial, "Coal", 1, 50, 250, 500, 4, false),
                new CommodityDefinition(MerchantId.Industrial, "FineWood", 1, 40, 160, 320, 7, false),
                new CommodityDefinition(MerchantId.Industrial, "IronScrap", 1, 13, 22, 44, 18, false),
                // Tier 2
                new CommodityDefinition(MerchantId.Industrial, "Copper", 2, 11, 18, 36, 22, false),
                new CommodityDefinition(MerchantId.Industrial, "Tin", 2, 15, 24, 48, 16, false),
                new CommodityDefinition(MerchantId.Industrial, "Bronze", 2, 6, 10, 20, 38, false),
                new CommodityDefinition(MerchantId.Industrial, "BronzeNails", 2, 110, 393, 786, 2, false),
                // Tier 3
                new CommodityDefinition(MerchantId.Industrial, "Iron", 3, 10, 15, 30, 25, false),
                new CommodityDefinition(MerchantId.Industrial, "SilverOre", 3, 11, 16, 32, 22, false),
                new CommodityDefinition(MerchantId.Industrial, "Silver", 3, 8, 12, 24, 29, false),
                new CommodityDefinition(MerchantId.Industrial, "Obsidian", 3, 21, 31, 62, 11, false),
                new CommodityDefinition(MerchantId.Industrial, "BlackMetalScrap", 3, 18, 27, 54, 13, false),
                new CommodityDefinition(MerchantId.Industrial, "IronNails", 3, 130, 342, 684, 2, false),
                // Tier 4
                new CommodityDefinition(MerchantId.Industrial, "BlackMetal", 4, 14, 19, 38, 18, false),
                new CommodityDefinition(MerchantId.Industrial, "Carapace", 4, 16, 22, 44, 15, false),
                new CommodityDefinition(MerchantId.Industrial, "SurtlingCore", 4, 2, 3, 6, 120, false),
                // Tier 5
                new CommodityDefinition(MerchantId.Industrial, "FlametalOreNew", 5, 7, 9, 18, 35, false),
                new CommodityDefinition(MerchantId.Industrial, "FlametalNew", 5, 5, 6, 12, 44, false),
                new CommodityDefinition(MerchantId.Industrial, "Sulfur", 5, 6, 7, 14, 38, false),
                new CommodityDefinition(MerchantId.Industrial, "Ashwood", 5, 35, 53, 106, 8, false),
                new CommodityDefinition(MerchantId.Industrial, "Grausten", 5, 37, 46, 92, 6, false),
                // Tier 6
                new CommodityDefinition(MerchantId.Industrial, "Ice", 6, 18, 20, 40, 13, false),
                new CommodityDefinition(MerchantId.Industrial, "Timberwood", 6, 35, 43, 86, 8, false),
                new CommodityDefinition(MerchantId.Industrial, "Tar", 6, 8, 9, 18, 30, false),
                // Tier 7
                new CommodityDefinition(MerchantId.Industrial, "BloodGold", 7, 5, 5, 10, 48, false),
                new CommodityDefinition(MerchantId.Industrial, "PetrifiedTissue", 7, 10, 10, 20, 25, false),
                new CommodityDefinition(MerchantId.Industrial, "LiquidFrost", 7, 3, 3, 6, 75, false),
                new CommodityDefinition(MerchantId.Industrial, "FrostCore", 7, 1, 1, 2, 300, false),
                // Mountaineer
                // Tier 1
                new CommodityDefinition(MerchantId.Mountaineer, "Resin", 1, 29, 50, 100, 8, false),
                new CommodityDefinition(MerchantId.Mountaineer, "Wood", 1, 120, 480, 960, 2, false),
                new CommodityDefinition(MerchantId.Mountaineer, "NeckTail", 1, 14, 24, 48, 17, false),
                new CommodityDefinition(MerchantId.Mountaineer, "Flint", 1, 18, 31, 62, 13, false),
                new CommodityDefinition(MerchantId.Mountaineer, "Stone", 1, 65, 100, 200, 3, false),
                // Tier 2
                new CommodityDefinition(MerchantId.Mountaineer, "Coal", 2, 50, 179, 358, 4, false),
                new CommodityDefinition(MerchantId.Mountaineer, "BoneFragments", 2, 25, 40, 80, 10, false),
                new CommodityDefinition(MerchantId.Mountaineer, "TrophyGreydwarf", 2, 1, 2, 2, 200, false),
                new CommodityDefinition(MerchantId.Mountaineer, "TrophyGreydwarfShaman", 2, 1, 2, 2, 706, false),
                new CommodityDefinition(MerchantId.Mountaineer, "TrophyGreydwarfBrute", 2, 1, 2, 2, 706, false),
                new CommodityDefinition(MerchantId.Mountaineer, "TrophyForestTroll", 2, 1, 2, 2, 600, false),
                // Tier 3
                new CommodityDefinition(MerchantId.Mountaineer, "Entrails", 3, 17, 25, 50, 14, false),
                new CommodityDefinition(MerchantId.Mountaineer, "Chain", 3, 2, 3, 6, 150, false),
                new CommodityDefinition(MerchantId.Mountaineer, "TrophyHatchling", 3, 1, 2, 2, 522, false),
                new CommodityDefinition(MerchantId.Mountaineer, "WolfPelt", 3, 25, 61, 122, 10, false),
                new CommodityDefinition(MerchantId.Mountaineer, "JuteRed", 3, 4, 6, 12, 55, false),
                // Tier 4
                new CommodityDefinition(MerchantId.Mountaineer, "Needle", 4, 19, 26, 52, 13, false),
                new CommodityDefinition(MerchantId.Mountaineer, "TrophyGoblin", 4, 1, 2, 2, 444, false),
                new CommodityDefinition(MerchantId.Mountaineer, "Tar", 4, 8, 11, 22, 30, false),
                new CommodityDefinition(MerchantId.Mountaineer, "JuteBlue", 4, 5, 7, 14, 48, false),
                // Tier 5
                new CommodityDefinition(MerchantId.Mountaineer, "TrophyDvergr", 5, 1, 1, 1, 2182, true),
                new CommodityDefinition(MerchantId.Mountaineer, "HareMeat", 5, 11, 14, 28, 22, false),
                new CommodityDefinition(MerchantId.Mountaineer, "MorgenHeart", 5, 1, 1, 2, 200, false),
                new CommodityDefinition(MerchantId.Mountaineer, "MorgenSinew", 5, 1, 1, 2, 200, false),
                // Tier 6
                new CommodityDefinition(MerchantId.Mountaineer, "CharredBone", 6, 19, 21, 42, 13, false),
                new CommodityDefinition(MerchantId.Mountaineer, "SealBlubber", 6, 10, 11, 22, 25, false),
                new CommodityDefinition(MerchantId.Mountaineer, "TrophyElaking", 6, 1, 1, 1, 1714, true),
                // Tier 7
                new CommodityDefinition(MerchantId.Mountaineer, "TrophyKriegen", 7, 1, 1, 1, 3000, true),
                new CommodityDefinition(MerchantId.Mountaineer, "TrophyHexen", 7, 1, 1, 1, 3000, true),
                new CommodityDefinition(MerchantId.Mountaineer, "ElakingHairBundle", 7, 2, 2, 4, 150, false),
                // Beastmaster
                // Tier 1
                new CommodityDefinition(MerchantId.Beastmaster, "LeatherScraps", 1, 45, 203, 406, 6, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyBoar", 1, 3, 5, 5, 100, false),
                new CommodityDefinition(MerchantId.Beastmaster, "DeerHide", 1, 17, 29, 58, 14, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyDeer", 1, 3, 5, 5, 67, false),
                new CommodityDefinition(MerchantId.Beastmaster, "DeerMeat", 1, 22, 38, 76, 11, false),
                new CommodityDefinition(MerchantId.Beastmaster, "RawMeat", 1, 35, 158, 316, 6, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyNeck", 1, 1, 2, 2, 343, false),
                // Tier 2
                new CommodityDefinition(MerchantId.Beastmaster, "BjornHide", 2, 9, 14, 28, 27, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyBjorn", 2, 1, 1, 1, 1500, true),
                new CommodityDefinition(MerchantId.Beastmaster, "BjornMeat", 2, 9, 14, 28, 27, false),
                new CommodityDefinition(MerchantId.Beastmaster, "BjornPaw", 2, 4, 6, 12, 67, false),
                new CommodityDefinition(MerchantId.Beastmaster, "Bloodbag", 2, 13, 21, 42, 18, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyLeech", 2, 1, 2, 2, 706, false),
                // Tier 3
                new CommodityDefinition(MerchantId.Beastmaster, "WolfPelt", 3, 25, 61, 122, 10, false),
                new CommodityDefinition(MerchantId.Beastmaster, "WolfFang", 3, 15, 36, 72, 17, false),
                new CommodityDefinition(MerchantId.Beastmaster, "WolfMeat", 3, 25, 61, 122, 10, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyWolf", 3, 1, 2, 2, 667, false),
                new CommodityDefinition(MerchantId.Beastmaster, "LoxPelt", 3, 15, 36, 72, 15, false),
                new CommodityDefinition(MerchantId.Beastmaster, "LoxMeat", 3, 20, 49, 98, 12, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyLox", 3, 1, 1, 1, 1333, true),
                new CommodityDefinition(MerchantId.Beastmaster, "SerpentScale", 3, 3, 4, 8, 92, false),
                // Tier 4
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyHare", 4, 1, 1, 1, 1200, true),
                new CommodityDefinition(MerchantId.Beastmaster, "HareMeat", 4, 11, 15, 30, 22, false),
                new CommodityDefinition(MerchantId.Beastmaster, "ScaleHide", 4, 7, 10, 20, 34, false),
                new CommodityDefinition(MerchantId.Beastmaster, "Mandible", 4, 3, 4, 8, 75, false),
                // Tier 5
                new CommodityDefinition(MerchantId.Beastmaster, "AskHide", 5, 20, 31, 62, 14, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyAsksvin", 5, 1, 1, 1, 545, false),
                new CommodityDefinition(MerchantId.Beastmaster, "VoltureMeat", 5, 16, 20, 40, 15, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyVolture", 5, 1, 1, 1, 545, false),
                new CommodityDefinition(MerchantId.Beastmaster, "BonemawSerpentTooth", 5, 2, 2, 4, 120, false),
                // Tier 6
                new CommodityDefinition(MerchantId.Beastmaster, "SealHide", 6, 8, 9, 18, 30, false),
                new CommodityDefinition(MerchantId.Beastmaster, "SealBlubber", 6, 10, 11, 22, 25, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophySeal", 6, 1, 1, 1, 1333, true),
                // Tier 7
                new CommodityDefinition(MerchantId.Beastmaster, "MooseHide", 7, 9, 9, 18, 27, false),
                new CommodityDefinition(MerchantId.Beastmaster, "TrophyMoose", 7, 1, 1, 1, 1846, true),
                new CommodityDefinition(MerchantId.Beastmaster, "MooseSinew", 7, 4, 4, 8, 67, false),
                new CommodityDefinition(MerchantId.Beastmaster, "MooseMeat", 7, 12, 12, 24, 20, false),
            });
        internal class CommodityDefinition
        {
            internal MerchantId Merchant { get; }
            internal string Prefab { get; }
            internal int UnlockTier { get; }
            internal int BaseQuantity { get; }
            internal int MaxTierQuantity { get; }
            internal int GrandQuantityCap { get; }
            internal int CoinsPerUnit { get; }
            internal bool GrandOnly { get; }

            internal CommodityDefinition(MerchantId merchant, string prefab, int unlockTier, int baseQuantity, int maxTierQuantity,
                int grandQuantityCap, int coinsPerUnit, bool grandOnly)
            {
                Merchant = merchant;
                Prefab = prefab;
                UnlockTier = unlockTier;
                BaseQuantity = baseQuantity;
                MaxTierQuantity = maxTierQuantity;
                GrandQuantityCap = grandQuantityCap;
                CoinsPerUnit = coinsPerUnit;
                GrandOnly = grandOnly;
            }
        }
        internal static int GrandNumerator { get; } = 3;
        internal static int GrandDenominator { get; } = 2;
        internal static double PreferredWeight { get; } = 2d;
        internal static int BulkValueLimit { get; } = 10;
        internal static int RareValueThreshold { get; } = 100;
        internal static int VeryRareValueThreshold { get; } = 250;
        internal static int RareQuantityMultiplier { get; } = 4;
        internal static int VeryRareQuantityMultiplier { get; } = 2;
        internal static int BudgetPadding { get; } = 12;
        internal static IReadOnlyDictionary<int, BountyTier> ByTier { get; } = new ReadOnlyDictionary<int, BountyTier>(new BountyTier[]
            {
                // tier, minimum reward, maximum reward, standard slots, grand slots
                new BountyTier(1, 500, 800, 3, 4),
                new BountyTier(2, 900, 1300, 3, 4),
                new BountyTier(3, 1500, 2000, 4, 4),
                new BountyTier(4, 2200, 3000, 4, 4),
                new BountyTier(5, 3000, 4000, 4, 5),
                new BountyTier(6, 4000, 5000, 5, 6),
                new BountyTier(7, 6000, 8000, 5, 6),
            }.ToDictionary(x => x.Tier));
        internal sealed class BountyTier
        {
            internal int Tier { get; }
            internal int MinimumReward { get; }
            internal int MaximumReward { get; }
            internal int StandardSlots { get; }
            internal int GrandSlots { get; }

            internal BountyTier(int tier, int minimumReward, int maximumReward, int standardSlots, int grandSlots)
            {
                Tier = tier;
                MinimumReward = minimumReward;
                MaximumReward = maximumReward;
                StandardSlots = standardSlots;
                GrandSlots = grandSlots;
            }
        }
    }
}
