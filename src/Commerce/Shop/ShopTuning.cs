using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ValeriusYAMM
{
    internal static class ShopTuning
    {
        internal static int MinimumPremiumOffers { get; } = 1;
        internal static int MaximumPremiumOffers { get; } = 2;
        internal static IReadOnlyList<ShopDefinition> Items { get; } = Array.AsReadOnly(new ShopDefinition[]
            {
                // merchant, prefab, tier, unit price, base stock, premium
                // Woodland
                // Tier 1
                new ShopDefinition(MerchantId.Woodland, "Feathers", 1, 41, 30, false),
                new ShopDefinition(MerchantId.Woodland, "BirchSeeds", 1, 153, 12, false),
                new ShopDefinition(MerchantId.Woodland, "Acorn", 1, 207, 9, false),
                new ShopDefinition(MerchantId.Woodland, "PineCone", 1, 72, 24, false),
                new ShopDefinition(MerchantId.Woodland, "FirCone", 1, 70, 21, false),
                new ShopDefinition(MerchantId.Woodland, "QueenBee", 1, 1400, 2, false),
                new ShopDefinition(MerchantId.Woodland, "GreydwarfEye", 1, 41, 30, false),
                // Tier 2
                new ShopDefinition(MerchantId.Woodland, "Guck", 2, 99, 15, false),
                new ShopDefinition(MerchantId.Woodland, "Root", 2, 175, 9, false),
                new ShopDefinition(MerchantId.Woodland, "Ooze", 2, 80, 15, false),
                new ShopDefinition(MerchantId.Woodland, "Bloodbag", 2, 81, 15, false),
                new ShopDefinition(MerchantId.Woodland, "IvySeeds", 2, 38, 25, false),
                // Tier 3
                new ShopDefinition(MerchantId.Woodland, "YmirRemains", 3, 360, 3, false),
                new ShopDefinition(MerchantId.Woodland, "Thunderstone", 3, 180, 3, false),
                new ShopDefinition(MerchantId.Woodland, "FreezeGland", 3, 180, 10, false),
                // Tier 4
                new ShopDefinition(MerchantId.Woodland, "Needle", 4, 320, 7, false),
                new ShopDefinition(MerchantId.Woodland, "SerpentScale", 4, 414, 5, false),
                new ShopDefinition(MerchantId.Woodland, "Sap", 4, 320, 7, false),
                new ShopDefinition(MerchantId.Woodland, "Softtissue", 4, 320, 7, false),
                // Tier 5
                new ShopDefinition(MerchantId.Woodland, "ProustitePowder", 5, 500, 6, false),
                new ShopDefinition(MerchantId.Woodland, "CharcoalResin", 5, 500, 6, false),
                // Tier 6
                new ShopDefinition(MerchantId.Woodland, "LongClaws", 6, 720, 5, false),
                new ShopDefinition(MerchantId.Woodland, "DeadPulp", 6, 720, 5, false),
                // Agricultural
                // Tier 1
                new ShopDefinition(MerchantId.Agricultural, "Dandelion", 1, 14, 55, false),
                new ShopDefinition(MerchantId.Agricultural, "CarrotSeeds", 1, 18, 40, false),
                new ShopDefinition(MerchantId.Agricultural, "Raspberry", 1, 8, 80, false),
                new ShopDefinition(MerchantId.Agricultural, "Blueberries", 1, 10, 80, false),
                // Tier 2
                new ShopDefinition(MerchantId.Agricultural, "TurnipSeeds", 2, 26, 30, false),
                new ShopDefinition(MerchantId.Agricultural, "Thistle", 2, 22, 35, false),
                // Tier 3
                new ShopDefinition(MerchantId.Agricultural, "OnionSeeds", 3, 34, 30, false),
                // Tier 4
                new ShopDefinition(MerchantId.Agricultural, "Barley", 4, 16, 55, false),
                new ShopDefinition(MerchantId.Agricultural, "Flax", 4, 16, 55, false),
                new ShopDefinition(MerchantId.Agricultural, "MushroomMagecap", 4, 24, 25, false),
                new ShopDefinition(MerchantId.Agricultural, "MushroomJotunPuffs", 4, 24, 25, false),
                // Tier 5
                new ShopDefinition(MerchantId.Agricultural, "Fiddleheadfern", 5, 38, 20, false),
                new ShopDefinition(MerchantId.Agricultural, "MushroomSmokePuff", 5, 28, 20, false),
                new ShopDefinition(MerchantId.Agricultural, "Lingonberry", 5, 30, 25, false),
                // Tier 6
                new ShopDefinition(MerchantId.Agricultural, "KaleSeeds", 6, 45, 18, false),
                new ShopDefinition(MerchantId.Agricultural, "PoteitrSeeds", 6, 55, 18, false),
                new ShopDefinition(MerchantId.Agricultural, "OatSeeds", 6, 45, 18, false),
                // Mountaineer
                // Tier 1
                new ShopDefinition(MerchantId.Mountaineer, "TrophyBoar", 1, 450, 5, false),
                new ShopDefinition(MerchantId.Mountaineer, "TrophyDeer", 1, 302, 7, false),
                new ShopDefinition(MerchantId.Mountaineer, "Flint", 1, 59, 30, false),
                // Tier 2
                new ShopDefinition(MerchantId.Mountaineer, "TrophyBjorn", 2, 6750, 1, false),
                new ShopDefinition(MerchantId.Mountaineer, "MeadTasty", 2, 80, 15, false),
                new ShopDefinition(MerchantId.Mountaineer, "MeadHealthMinor", 2, 80, 15, false),
                new ShopDefinition(MerchantId.Mountaineer, "MeadStaminaMinor", 2, 80, 15, false),
                new ShopDefinition(MerchantId.Mountaineer, "TrophySurtling", 2, 2334, 1, false),
                new ShopDefinition(MerchantId.Mountaineer, "TrophyAbomination", 2, 4942, 1, false),
                // Tier 3
                new ShopDefinition(MerchantId.Mountaineer, "TrophyHatchling", 3, 2349, 1, false),
                new ShopDefinition(MerchantId.Mountaineer, "LinenThread", 3, 180, 10, false),
                new ShopDefinition(MerchantId.Mountaineer, "TrophySerpent", 3, 6462, 1, false),
                new ShopDefinition(MerchantId.Mountaineer, "JuteRed", 3, 248, 8, false),
                new ShopDefinition(MerchantId.Mountaineer, "WrithanRoots", 3, 300, 5, false),
                // Tier 4
                new ShopDefinition(MerchantId.Mountaineer, "TrophySeekerBrute", 4, 6000, 1, false),
                new ShopDefinition(MerchantId.Mountaineer, "TrophySeeker", 4, 2625, 1, false),
                new ShopDefinition(MerchantId.Mountaineer, "Mandible", 4, 338, 6, false),
                new ShopDefinition(MerchantId.Mountaineer, "JuteBlue", 4, 320, 7, false),
                // Tier 5
                new ShopDefinition(MerchantId.Mountaineer, "AskBladder", 5, 500, 6, false),
                new ShopDefinition(MerchantId.Mountaineer, "MorgenSinew", 5, 900, 3, false),
                new ShopDefinition(MerchantId.Mountaineer, "Ice", 5, 500, 6, false),
                // Tier 6
                new ShopDefinition(MerchantId.Mountaineer, "NornThread", 6, 720, 5, false),
                // Industrial
                // Tier 1
                new ShopDefinition(MerchantId.Industrial, "Stone", 1, 20, 30, false),
                new ShopDefinition(MerchantId.Industrial, "Flint", 1, 20, 100, false),
                new ShopDefinition(MerchantId.Industrial, "Coal", 1, 20, 30, false),
                // Tier 2
                new ShopDefinition(MerchantId.Industrial, "CopperOre", 2, 80, 15, false),
                new ShopDefinition(MerchantId.Industrial, "TinOre", 2, 80, 15, false),
                new ShopDefinition(MerchantId.Industrial, "Chain", 2, 675, 3, false),
                // Tier 3
                new ShopDefinition(MerchantId.Industrial, "SurtlingCore", 3, 540, 4, false),
                new ShopDefinition(MerchantId.Industrial, "Tar", 3, 35, 500, false),
                // Tier 4
                new ShopDefinition(MerchantId.Industrial, "BlackMarble", 4, 40, 1000, false),
                // Tier 5
                new ShopDefinition(MerchantId.Industrial, "PetrifiedTissue", 5, 500, 6, false),
                // Beastmaster
                // Tier 1
                new ShopDefinition(MerchantId.Beastmaster, "DeerHide", 1, 63, 30, false),
                new ShopDefinition(MerchantId.Beastmaster, "LeatherScraps", 1, 27, 30, false),
                new ShopDefinition(MerchantId.Beastmaster, "BjornHide", 1, 122, 16, false),
                // Tier 2
                new ShopDefinition(MerchantId.Beastmaster, "TrophyLeech", 2, 225, 1, false),
                new ShopDefinition(MerchantId.Beastmaster, "TrollHide", 2, 80, 15, false),
                // Tier 3
                new ShopDefinition(MerchantId.Beastmaster, "WolfPelt", 3, 180, 10, false),
                new ShopDefinition(MerchantId.Beastmaster, "WolfFang", 3, 180, 10, false),
                new ShopDefinition(MerchantId.Beastmaster, "WolfHairBundle", 3, 191, 8, false),
                new ShopDefinition(MerchantId.Beastmaster, "WolfClaw", 3, 183, 9, false),
                new ShopDefinition(MerchantId.Beastmaster, "LoxPelt", 3, 180, 10, false),
                // Tier 4
                new ShopDefinition(MerchantId.Beastmaster, "HareMeat", 4, 320, 7, false),
                new ShopDefinition(MerchantId.Beastmaster, "RoyalJelly", 4, 320, 7, false),
                new ShopDefinition(MerchantId.Beastmaster, "VoltureEgg", 4, 324, 5, false),
                new ShopDefinition(MerchantId.Beastmaster, "VoltureMeat", 4, 320, 7, false),
                // Tier 5
                new ShopDefinition(MerchantId.Beastmaster, "MooseMeat", 5, 500, 6, false),
                new ShopDefinition(MerchantId.Beastmaster, "MooseHide", 5, 500, 6, false),
                new ShopDefinition(MerchantId.Beastmaster, "MooseSinew", 5, 500, 6, false),
                // Woodland (premium)
                // Tier 2
                new ShopDefinition(MerchantId.Woodland, "FineWood", 2, 25, 100, true),
                // Tier 3
                new ShopDefinition(MerchantId.Woodland, "ElderBark", 3, 110, 70, true),
                // Tier 4
                new ShopDefinition(MerchantId.Woodland, "YggdrasilWood", 4, 130, 70, true),
                // Beastmaster (premium)
                // Tier 2
                new ShopDefinition(MerchantId.Beastmaster, "SerpentMeat", 2, 350, 12, true),
                // Tier 3
                new ShopDefinition(MerchantId.Beastmaster, "TrophyGjall", 3, 9000, 1, true),
                // Tier 4
                new ShopDefinition(MerchantId.Beastmaster, "TrophyBonemawSerpent", 4, 12000, 1, true),
                // Tier 5
                new ShopDefinition(MerchantId.Beastmaster, "TrophyMorgen", 5, 13000, 1, true),
                // Mountaineer (premium)
                // Tier 3
                new ShopDefinition(MerchantId.Mountaineer, "DragonEgg", 3, 3000, 2, true),
                new ShopDefinition(MerchantId.Mountaineer, "Crystal", 3, 120, 30, true),
                new ShopDefinition(MerchantId.Mountaineer, "Silver", 3, 300, 16, true),
                // Tier 4
                new ShopDefinition(MerchantId.Mountaineer, "GemstoneBlue", 4, 7500, 1, true),
                // Industrial (premium)
                // Tier 2
                new ShopDefinition(MerchantId.Industrial, "Iron", 2, 250, 25, true),
                // Tier 3
                new ShopDefinition(MerchantId.Industrial, "BlackCore", 3, 2500, 3, true),
                // Tier 4
                new ShopDefinition(MerchantId.Industrial, "FlametalNew", 4, 900, 10, true),
                // Tier 5
                new ShopDefinition(MerchantId.Industrial, "Gold", 5, 1100, 8, true),
                new ShopDefinition(MerchantId.Industrial, "MoltenCore", 5, 9000, 2, true),
                // Tier 7
                new ShopDefinition(MerchantId.Industrial, "BloodGold", 7, 1000, 8, true),
            });
        internal static IReadOnlyList<string> OrdinaryExclusions { get; } = Array.AsReadOnly(Items.Where(item => item.Premium).Select(item => item.Prefab)
                .Concat(new string[] { "IronScrap", "FlametalOreNew", "SilverOre" })
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        internal sealed class ShopDefinition
        {
            internal MerchantId Merchant { get; }
            internal string Prefab { get; }
            internal int UnlockTier { get; }
            internal int BaseUnitPrice { get; }
            internal int BaseStock { get; }
            internal bool Premium { get; }

            internal ShopDefinition(MerchantId merchant, string prefab, int unlockTier, int baseUnitPrice, int baseStock, bool premium)
            {
                Merchant = merchant;
                Prefab = prefab;
                UnlockTier = unlockTier;
                BaseUnitPrice = baseUnitPrice;
                BaseStock = baseStock;
                Premium = premium;
            }
        }
    }
}
