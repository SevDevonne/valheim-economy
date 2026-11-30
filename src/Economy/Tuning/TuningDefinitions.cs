using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;

namespace ValeriusEconomy
{
    internal static partial class Tuning
    {
        internal class CommodityDefinition
        {
            internal MerchantId Merchant
            {
                get;
            }
            internal string Prefab
            {
                get;
            }
            internal int UnlockTier
            {
                get;
            }
            internal int BaseQuantity
            {
                get;
            }
            internal int MaxTierQuantity
            {
                get;
            }
            internal int GrandQuantityCap
            {
                get;
            }
            internal int CoinsPerUnit
            {
                get;
            }
            internal bool GrandOnly
            {
                get;
            }

            internal CommodityDefinition(MerchantId merchant, int tier, XmlElement row)
            {
                Merchant = merchant;
                Prefab = Text(row, "prefab");
                UnlockTier = tier;
                BaseQuantity = Int(row, "baseQuantity");
                MaxTierQuantity = Int(row, "maxTierQuantity");
                GrandQuantityCap = Int(row, "grandQuantityCap");
                CoinsPerUnit = Int(row, "coinsPerUnit");
                GrandOnly = Bool(row, "grandOnly", false);
            }
        }

        internal sealed class ShopDefinition
        {
            internal MerchantId Merchant
            {
                get;
            }
            internal string Prefab
            {
                get;
            }
            internal int UnlockTier
            {
                get;
            }
            internal int BaseUnitPrice
            {
                get;
            }
            internal int BaseStock
            {
                get;
            }
            internal bool Premium
            {
                get;
            }

            internal ShopDefinition(MerchantId merchant, int tier, bool premium, XmlElement row)
            {
                Merchant = merchant;
                Prefab = Text(row, "prefab");
                UnlockTier = tier;
                BaseUnitPrice = Int(row, "price");
                BaseStock = Int(row, "stock");
                Premium = premium;
            }
        }

        internal sealed class MonstrumDefinition : CommodityDefinition
        {
            internal int BaseUnitPrice
            {
                get;
            }
            internal int BaseStock
            {
                get;
            }

            internal MonstrumDefinition(int tier, XmlElement row)
                : base(MerchantId.Beastmaster, tier, row)
            {
                BaseUnitPrice = Int(row, "price");
                BaseStock = Int(row, "stock");
            }
        }

        internal sealed class UpgradeMaterial
        {
            internal string Prefab
            {
                get;
            }
            internal string Name
            {
                get;
            }
            internal int Amount
            {
                get;
            }

            internal UpgradeMaterial(XmlElement row)
            {
                Prefab = Text(row, "prefab");
                Name = Text(row, "name");
                Amount = Int(row, "amount");
            }
        }

        internal sealed class UpgradeDefinition
        {
            internal int FromTier
            {
                get;
            }
            internal IReadOnlyList<UpgradeMaterial> Materials
            {
                get;
            }

            internal UpgradeDefinition(XmlElement row)
            {
                FromTier = Int(row, "fromTier");
                Materials = ReadRows(row, "Material", x => new UpgradeMaterial(x));
            }
        }

        internal sealed class BountyTier
        {
            internal int Tier
            {
                get;
            }
            internal int MinimumReward
            {
                get;
            }
            internal int MaximumReward
            {
                get;
            }
            internal int StandardSlots
            {
                get;
            }
            internal int GrandSlots
            {
                get;
            }

            internal BountyTier(XmlElement row)
            {
                Tier = Int(row, "level");
                MinimumReward = Int(row, "minimum");
                MaximumReward = Int(row, "maximum");
                StandardSlots = Int(row, "standardSlots");
                GrandSlots = Int(row, "grandSlots");
            }
        }

        internal sealed class BiomeDefinition
        {
            internal MerchantId Id
            {
                get;
            }
            internal string Biome
            {
                get;
            }

            internal BiomeDefinition(XmlElement row)
            {
                Id = Tuning.Merchant(row, "id");
                Biome = Text(row, "biome");
            }
        }

        internal sealed class MailboxMaterial
        {
            internal string Prefab
            {
                get;
            }
            internal int Amount
            {
                get;
            }
            internal bool Recover
            {
                get;
            }

            internal MailboxMaterial(XmlElement row)
            {
                Prefab = Text(row, "prefab");
                Amount = Int(row, "amount");
                Recover = Bool(row, "recover");
            }
        }

        internal sealed class ElevationDefinition
        {
            internal string Blueprint
            {
                get;
            }
            internal float Offset
            {
                get;
            }

            internal ElevationDefinition(XmlElement row)
            {
                Blueprint = Text(row, "blueprint");
                Offset = Float(row, "offset");
            }
        }

        internal sealed class EpicLootAmounts
        {
            internal int Dust
            {
                get;
            }
            internal int Essence
            {
                get;
            }
            internal int Reagent
            {
                get;
            }
            internal int Shard
            {
                get;
            }
            internal int Runestone
            {
                get;
            }

            internal EpicLootAmounts(XmlElement row)
            {
                Dust = Int(row, "dust");
                Essence = Int(row, "essence");
                Reagent = Int(row, "reagent");
                Shard = Int(row, "shard");
                Runestone = Int(row, "runestone");
            }
        }

        internal sealed class EpicLootTier
        {
            internal int Tier
            {
                get;
            }
            internal EpicRarity Rarity
            {
                get;
            }
            internal EpicRarity BonusRarity
            {
                get;
            }
            internal int BonusChance
            {
                get;
            }
            internal EpicLootAmounts Standard
            {
                get;
            }
            internal EpicLootAmounts Grand
            {
                get;
            }

            internal EpicLootTier(XmlElement row)
            {
                Tier = Int(row, "level");
                Rarity = EpicRarityNames.Parse(Text(row, "rarity"));
                BonusRarity = EpicRarityNames.Parse(Text(row, "bonusRarity"));
                BonusChance = Int(row, "bonusChance");
                Standard = new EpicLootAmounts(Children(row, "Standard").Single());
                XmlElement grand = Children(row, "Grand").SingleOrDefault();
                Grand = grand == null ? Standard : new EpicLootAmounts(grand);
            }
        }

        internal sealed class GemTier
        {
            internal int Tier
            {
                get;
            }
            internal int Standard
            {
                get;
            }
            internal int Grand
            {
                get;
            }

            internal GemTier(XmlElement row)
            {
                Tier = Int(row, "level");
                Standard = Int(row, "standard");
                Grand = Int(row, "grand");
            }
        }

        internal sealed class AppearanceDefinition
        {
            internal MerchantId Id
            {
                get;
            }
            internal string Chest
            {
                get;
            }
            internal string Legs
            {
                get;
            }
            internal string Helmet
            {
                get;
            }
            internal string Cape
            {
                get;
            }
            internal string RightHand
            {
                get;
            }
            internal string LeftHand
            {
                get;
            }
            internal bool Idle
            {
                get;
            }
            internal bool FemaleOnly
            {
                get;
            }
            internal int Model
            {
                get;
            }
            internal bool Randomize
            {
                get;
            }
            internal string Hair
            {
                get;
            }
            internal string Beard
            {
                get;
            }
            internal float Facing
            {
                get;
            }
            internal float HeightOffset
            {
                get;
            }

            internal AppearanceDefinition(XmlElement row, XmlElement defaults)
            {
                Id = Tuning.Merchant(row, "id");
                Chest = Text(row, "chest");
                Legs = Text(row, "legs");
                Helmet = Text(row, "helmet");
                Cape = Text(row, "cape");
                RightHand = Text(row, "rightHand");
                LeftHand = Text(row, "leftHand");
                Idle = Bool(row, "idle");
                FemaleOnly = Bool(row, "femaleOnly");
                Model = Int(row, "model");
                Randomize = XmlConvert.ToBoolean(Text(row, defaults, "randomize"));
                Hair = Text(row, defaults, "hair");
                Beard = Text(row, defaults, "beard");
                Facing = XmlConvert.ToSingle(Text(row, defaults, "facing"));
                HeightOffset = XmlConvert.ToSingle(Text(row, defaults, "heightOffset"));
            }
        }

        internal sealed class ColorDefinition
        {
            internal float Red
            {
                get;
            }
            internal float Green
            {
                get;
            }
            internal float Blue
            {
                get;
            }

            internal ColorDefinition(XmlElement row)
            {
                Red = Float(row, "r");
                Green = Float(row, "g");
                Blue = Float(row, "b");
            }
        }

        internal sealed class GateDefinition
        {
            internal int Tier
            {
                get;
            }
            internal string Key
            {
                get;
            }
            internal string Boss
            {
                get;
            }
            internal string Trophy
            {
                get;
            }

            internal GateDefinition(XmlElement row)
            {
                Tier = Int(row, "tier");
                Key = Text(row, "key");
                Boss = Text(row, "boss");
                Trophy = Text(row, "trophy");
            }
        }
    }
}
