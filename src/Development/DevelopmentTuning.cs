using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ValeriusYAMM
{
    internal static class DevelopmentTuning
    {

        internal static IReadOnlyList<UpgradeDefinition> UpgradeStages { get; } = Array.AsReadOnly(new UpgradeDefinition[]
            {
                new UpgradeDefinition(1, new UpgradeMaterial[]
                {
                    new UpgradeMaterial("Wood", "Wood", 1200),
                    new UpgradeMaterial("Resin", "Resin", 480),
                    new UpgradeMaterial("BoneFragments", "Bone Fragments", 400),
                    new UpgradeMaterial("Coins", "Coins", 3000),
                }),
                new UpgradeDefinition(2, new UpgradeMaterial[]
                {
                    new UpgradeMaterial("RoundLog", "Core Wood", 1600),
                    new UpgradeMaterial("ElderBark", "Ancient Bark", 1000),
                    new UpgradeMaterial("Stone", "Stone", 2400),
                    new UpgradeMaterial("Coins", "Coins", 8000),
                }),
                new UpgradeDefinition(3, new UpgradeMaterial[]
                {
                    new UpgradeMaterial("YggdrasilWood", "Yggdrasil Wood", 1800),
                    new UpgradeMaterial("FineWood", "Fine Wood", 1400),
                    new UpgradeMaterial("BlackMarble", "Black Marble", 1120),
                    new UpgradeMaterial("Coins", "Coins", 18000),
                }),
                new UpgradeDefinition(4, new UpgradeMaterial[]
                {
                    new UpgradeMaterial("Blackwood", "Ashwood", 2400),
                    new UpgradeMaterial("FineWood", "Fine Wood", 2000),
                    new UpgradeMaterial("Grausten", "Grausten", 3200),
                    new UpgradeMaterial("Coins", "Coins", 40000),
                }),
                new UpgradeDefinition(5, new UpgradeMaterial[]
                {
                    new UpgradeMaterial("Frostwood", "Timberwood", 2800),
                    new UpgradeMaterial("Tar", "Tar", 1400),
                    new UpgradeMaterial("Grausten", "Grausten", 4000),
                    new UpgradeMaterial("BlackMarble", "Black Marble", 2600),
                    new UpgradeMaterial("Coins", "Coins", 75000),
                }),
                new UpgradeDefinition(6, new UpgradeMaterial[]
                {
                    new UpgradeMaterial("YggdrasilWood", "Yggdrasil Wood", 2400),
                    new UpgradeMaterial("Blackwood", "Ashwood", 2800),
                    new UpgradeMaterial("Frostwood", "Timberwood", 3600),
                    new UpgradeMaterial("BlackMarble", "Black Marble", 3600),
                    new UpgradeMaterial("Grausten", "Grausten", 5600),
                    new UpgradeMaterial("Tar", "Tar", 1800),
                    new UpgradeMaterial("JuteRed", "Red Jute", 720),
                    new UpgradeMaterial("JuteBlue", "Blue Jute", 720),
                    new UpgradeMaterial("LinenThread", "Linen Thread", 9600),
                    new UpgradeMaterial("SulfurStone", "Sulfur", 1200),
                    new UpgradeMaterial("Silver", "Silver", 600),
                    new UpgradeMaterial("LoxPelt", "Lox Pelt", 480),
                    new UpgradeMaterial("MooseHide", "Moose Hide", 480),
                    new UpgradeMaterial("Coins", "Coins", 135000),
                }),
            });
        internal sealed class UpgradeMaterial
        {
            internal string Prefab { get; }
            internal string Name { get; }
            internal int Amount { get; }

            internal UpgradeMaterial(string prefab, string name, int amount)
            {
                Prefab = prefab;
                Name = name;
                Amount = amount;
            }
        }
        internal sealed class UpgradeDefinition
        {
            internal int FromTier { get; }
            internal IReadOnlyList<UpgradeMaterial> Materials { get; }

            internal UpgradeDefinition(int fromTier, UpgradeMaterial[] materials)
            {
                FromTier = fromTier;
                Materials = Array.AsReadOnly(materials);
            }
        }
        internal static int GrandTier { get; } = 4;
        internal static int ShopkeeperTier { get; } = 5;
        internal static int ThrivingEconomyTier { get; } = 6;
        internal static int MailTier { get; } = 7;
        internal static IReadOnlyList<GateDefinition> Gates { get; } = Array.AsReadOnly(new GateDefinition[]
            {
                new GateDefinition(2, "defeated_gdking", "The Elder", "TrophyTheElder"),
                new GateDefinition(3, "defeated_dragon", "Moder", "TrophyDragonQueen"),
                new GateDefinition(4, "defeated_queen", "The Queen", "TrophySeekerQueen"),
                new GateDefinition(5, "defeated_fader", "Fader", "TrophyFader"),
                new GateDefinition(6, "defeated_frozenking_p3", "Kall", ""),
                new GateDefinition(7, "defeated_frozenking_p3", "Kall", ""),
            });
        private static readonly Dictionary<int, int> _discounts = new Dictionary<int, int>
        {
            [1] = 0,
            [2] = 5,
            [3] = 10,
            [4] = 15,
            [5] = 20,
            [6] = 20,
            [7] = 20,
        };

        internal static int PurchaseDiscount(int tier)
        {
            int level = Math.Max(1, Math.Min(_discounts.Count, tier));
            return _discounts[level];
        }

        internal static bool HasGrandBounties(int tier) => tier >= GrandTier;
        internal static bool HasShopkeepers(int tier) => tier >= ShopkeeperTier;
        internal static bool HasThrivingEconomy(int tier) => tier >= ThrivingEconomyTier;
        internal static bool HasRemoteTrading(int tier) => tier >= MailTier;
        internal sealed class GateDefinition
        {
            internal int Tier { get; }
            internal string Key { get; }
            internal string Boss { get; }
            internal string Trophy { get; }

            internal GateDefinition(int tier, string key, string boss, string trophy)
            {
                Tier = tier;
                Key = key;
                Boss = boss;
                Trophy = trophy;
            }
        }
    }
}
