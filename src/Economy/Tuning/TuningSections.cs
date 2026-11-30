using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;

namespace ValeriusEconomy
{
    internal static partial class Tuning
    {
        internal sealed class CommoditiesSettings
        {
            internal IReadOnlyList<CommodityDefinition> Items
            {
                get;
            }

            internal CommoditiesSettings(XmlElement row)
            {
                Items = Array.AsReadOnly(CatalogChildren(row, "Merchant").SelectMany(group =>
                {
                    MerchantId merchant = Merchant(group, "id");
                    return TierItems(group, (tier, item) => new CommodityDefinition(merchant, tier, item));
                }).ToArray());
            }
        }

        internal sealed class ShopSettings
        {
            internal int MinimumPremiumOffers
            {
                get;
            }
            internal int MaximumPremiumOffers
            {
                get;
            }
            internal IReadOnlyList<ShopDefinition> Items
            {
                get;
            }
            internal IReadOnlyList<string> OrdinaryExclusions
            {
                get;
            }

            internal ShopSettings(XmlElement row)
            {
                MinimumPremiumOffers = Int(row, "minimumPremiumOffers");
                MaximumPremiumOffers = Int(row, "maximumPremiumOffers");
                Items = Array.AsReadOnly(CatalogChildren(row, "Merchant", "OrdinaryExclusion").SelectMany(group =>
                {
                    MerchantId merchant = Merchant(group, "id");
                    bool premium = Bool(group, "premium", false);
                    return TierItems(group, (tier, item) => new ShopDefinition(merchant, tier, premium, item));
                }).ToArray());
                OrdinaryExclusions = Array.AsReadOnly(Items.Where(item => item.Premium).Select(item => item.Prefab)
                    .Concat(Children(row, "OrdinaryExclusion").Select(item => Text(item, "prefab")))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            }
        }

        internal sealed class MonstrumSettings
        {
            internal IReadOnlyList<MonstrumDefinition> Items
            {
                get;
            }

            internal MonstrumSettings(XmlElement row)
            {
                Items = Array.AsReadOnly(TierItems(row, (tier, item) => new MonstrumDefinition(tier, item)).ToArray());
            }
        }

        internal sealed class UpgradesSettings
        {
            internal IReadOnlyList<UpgradeDefinition> Stages
            {
                get;
            }

            internal UpgradesSettings(XmlElement row)
            {
                Stages = ReadRows(row, "Stage", x => new UpgradeDefinition(x));
            }
        }

        internal sealed class BountyRewardsSettings
        {
            internal int GrandNumerator
            {
                get;
            }
            internal int GrandDenominator
            {
                get;
            }
            internal double PreferredWeight
            {
                get;
            }
            internal int BulkValueLimit
            {
                get;
            }
            internal int RareValueThreshold
            {
                get;
            }
            internal int VeryRareValueThreshold
            {
                get;
            }
            internal int RareQuantityMultiplier
            {
                get;
            }
            internal int VeryRareQuantityMultiplier
            {
                get;
            }
            internal int BudgetPadding
            {
                get;
            }
            internal IReadOnlyList<BountyTier> Tiers
            {
                get;
            }
            internal IReadOnlyDictionary<int, BountyTier> ByTier
            {
                get;
            }

            internal BountyRewardsSettings(XmlElement row)
            {
                GrandNumerator = Int(row, "grandNumerator");
                GrandDenominator = Int(row, "grandDenominator");
                PreferredWeight = Double(row, "preferredWeight");
                BulkValueLimit = Int(row, "bulkValueLimit");
                RareValueThreshold = Int(row, "rareValueThreshold");
                VeryRareValueThreshold = Int(row, "veryRareValueThreshold");
                RareQuantityMultiplier = Int(row, "rareQuantityMultiplier");
                VeryRareQuantityMultiplier = Int(row, "veryRareQuantityMultiplier");
                BudgetPadding = Int(row, "budgetMinimumPadding");
                Tiers = ReadRows(row, "Tier", x => new BountyTier(x));
                ByTier = new System.Collections.ObjectModel.ReadOnlyDictionary<int, BountyTier>(Tiers.ToDictionary(x => x.Tier));
            }
        }

        internal sealed class MarketSettings
        {
            internal double MinimumElasticity
            {
                get;
            }
            internal double ReferenceValue
            {
                get;
            }
            internal double InitialLowValue
            {
                get;
            }
            internal double InitialStep
            {
                get;
            }
            internal double StreakStep
            {
                get;
            }
            internal double RecoveryHours
            {
                get;
            }
            internal double InflationStep
            {
                get;
            }
            internal double InflationActivity
            {
                get;
            }

            internal MarketSettings(XmlElement row)
            {
                MinimumElasticity = Double(row, "minimumElasticity");
                ReferenceValue = Double(row, "referenceValue");
                InitialLowValue = Double(row, "initialLowValue");
                InitialStep = Double(row, "initialStep");
                StreakStep = Double(row, "streakStep");
                RecoveryHours = Double(row, "recoveryHours");
                InflationStep = Double(row, "inflationStep");
                InflationActivity = Double(row, "inflationActivity");
            }
        }

        internal sealed class GenerationSettings
        {
            internal int Quantity
            {
                get;
            }
            internal float MinimumDistance
            {
                get;
            }
            internal float MaximumDistance
            {
                get;
            }
            internal float MinimumSpacing
            {
                get;
            }
            internal float MaximumTerrainDelta
            {
                get;
            }
            internal float MinimumAltitude
            {
                get;
            }
            internal float PlatformRadius
            {
                get;
            }
            internal float BlendPadding
            {
                get;
            }
            internal bool SmoothTerrain
            {
                get;
            }
            internal IReadOnlyList<BiomeDefinition> Merchants
            {
                get;
            }

            internal GenerationSettings(XmlElement row)
            {
                Quantity = Int(row, "quantity");
                MinimumDistance = Float(row, "minDistance");
                MaximumDistance = Float(row, "maxDistance");
                MinimumSpacing = Float(row, "minSpacing");
                MaximumTerrainDelta = Float(row, "maxTerrainDelta");
                MinimumAltitude = Float(row, "minAltitude");
                PlatformRadius = Float(row, "platformRadius");
                BlendPadding = Float(row, "blendPadding");
                SmoothTerrain = Bool(row, "smoothTerrain");
                Merchants = ReadRows(row, "Merchant", x => new BiomeDefinition(x));
            }
        }

        internal sealed class MailSettings
        {
            internal int DeliveryMinutes
            {
                get;
            }
            internal int PostagePerKilometre
            {
                get;
            }
            internal int MinimumPostage
            {
                get;
            }
            internal IReadOnlyList<MailboxMaterial> Materials
            {
                get;
            }

            internal MailSettings(XmlElement row)
            {
                DeliveryMinutes = Int(row, "deliveryMinutes");
                PostagePerKilometre = Int(row, "postagePerKilometre");
                MinimumPostage = Int(row, "minimumPostage");
                Materials = ReadRows(row, "Material", x => new MailboxMaterial(x));
            }
        }

        internal sealed class ElevationSettings
        {
            internal IReadOnlyList<ElevationDefinition> Stalls
            {
                get;
            }

            internal ElevationSettings(XmlElement row)
            {
                Stalls = ReadRows(row, "Stall", x => new ElevationDefinition(x));
            }
        }

        internal sealed class EpicLootSettings
        {
            internal int EnchantingMaterials
            {
                get;
            }
            internal int AugmentingMaterials
            {
                get;
            }
            internal IReadOnlyList<EpicLootTier> Tiers
            {
                get;
            }
            internal IReadOnlyDictionary<int, EpicLootTier> ByTier
            {
                get;
            }

            internal EpicLootSettings(XmlElement row)
            {
                EnchantingMaterials = Int(row, "enchantingMaterials");
                AugmentingMaterials = Int(row, "augmentingMaterials");
                Tiers = ReadRows(row, "Tier", x => new EpicLootTier(x));
                ByTier = new System.Collections.ObjectModel.ReadOnlyDictionary<int, EpicLootTier>(Tiers.ToDictionary(x => x.Tier));
            }
        }

        internal sealed class JewelcraftingSettings
        {
            internal IReadOnlyList<GemTier> Tiers
            {
                get;
            }
            internal IReadOnlyDictionary<int, GemTier> ByTier
            {
                get;
            }
            internal IReadOnlyList<string> Gems
            {
                get;
            }

            internal JewelcraftingSettings(XmlElement row)
            {
                Tiers = ReadRows(row, "Tier", x => new GemTier(x));
                ByTier = new System.Collections.ObjectModel.ReadOnlyDictionary<int, GemTier>(Tiers.ToDictionary(x => x.Tier));
                Gems = ReadRows(row, "Gem", x => Text(x, "prefab"));
            }
        }

        internal sealed class AppearanceSettings
        {
            internal int Revision
            {
                get;
            }
            internal IReadOnlyList<AppearanceDefinition> Merchants
            {
                get;
            }
            internal IReadOnlyList<ColorDefinition> HairColors
            {
                get;
            }

            internal AppearanceSettings(XmlElement row)
            {
                Revision = Int(row, "revision");
                Merchants = ReadRows(row, "Merchant", x => new AppearanceDefinition(x, row));
                HairColors = ReadRows(row, "HairColor", x => new ColorDefinition(x));
            }
        }

        internal sealed class DialogueSettings
        {
            internal IReadOnlyDictionary<MerchantId, IReadOnlyList<string>> Lines
            {
                get;
            }

            internal DialogueSettings(XmlElement row)
            {
                var lines = new Dictionary<MerchantId, IReadOnlyList<string>>();
                foreach (XmlElement entry in CatalogChildren(row, "Merchant"))
                {
                    MerchantId merchant = Merchant(entry, "id");
                    var text = CatalogChildren(entry, "Line").Select(line => line.InnerText.Trim()).ToArray();
                    if (lines.ContainsKey(merchant) || text.Length == 0 || text.Any(string.IsNullOrWhiteSpace))
                        throw Errors.Format(Failure.InvalidTuningValues, nameof(Dialogue));
                    lines.Add(merchant, Array.AsReadOnly(text));
                }
                if (lines.Count != MerchantIdentity.Names().Length)
                    throw Errors.Format(Failure.InvalidTuningValues, nameof(Dialogue));
                Lines = new System.Collections.ObjectModel.ReadOnlyDictionary<MerchantId, IReadOnlyList<string>>(lines);
            }
        }

        internal sealed class ProgressionSettings
        {
            internal IReadOnlyList<GateDefinition> Gates
            {
                get;
            }
            internal int GrandTier
            {
                get;
            }
            internal int InflationTier
            {
                get;
            }
            internal int MailTier
            {
                get;
            }
            private readonly Dictionary<int, int> _discounts = new Dictionary<int, int>();

            internal ProgressionSettings(XmlElement row)
            {
                GrandTier = Int(row, "grandTier");
                InflationTier = Int(row, "inflationTier");
                MailTier = Int(row, "mailTier");
                Gates = ReadRows(row, "Gate", x => new GateDefinition(x));
                foreach (XmlElement tier in CatalogChildren(row, "Tier", "Gate"))
                {
                    int level = Int(tier, "level");
                    if (_discounts.ContainsKey(level))
                        throw Errors.Format(Failure.InvalidTuningValues, nameof(Progression));
                    _discounts.Add(level, Int(tier, "discount"));
                }
            }

            internal int PurchaseDiscount(int tier)
            {
                int level = Math.Max(1, Math.Min(_discounts.Count, tier));
                return _discounts[level];
            }

            internal bool HasGrandBounties(int tier) => tier >= GrandTier;
            internal bool HasThrivingEconomy(int tier) => tier >= InflationTier;
            internal bool HasRemoteTrading(int tier) => tier >= MailTier;

            internal void Check(int maximumTier)
            {
                if (!_discounts.Keys.OrderBy(tier => tier).SequenceEqual(Enumerable.Range(1, maximumTier)) ||
                    _discounts.Values.Any(discount => discount < 0 || discount >= 100) ||
                    GrandTier < 1 || GrandTier > maximumTier || InflationTier < 1 || InflationTier > maximumTier ||
                    MailTier < 1 || MailTier > maximumTier)
                    throw Errors.Format(Failure.InvalidTuningValues, nameof(Progression));
            }
        }
    }
}
