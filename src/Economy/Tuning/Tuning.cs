using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Xml;
using System;

namespace ValeriusYAMM
{
    internal static class Tuning
    {
        internal static CommoditiesSettings Commodities
        {
            get;
        }
        internal static ShopSettings Shop
        {
            get;
        }
        internal static MonstrumSettings Monstrum
        {
            get;
        }
        internal static UpgradesSettings Upgrades
        {
            get;
        }
        internal static BountyRewardsSettings BountyRewards
        {
            get;
        }
        internal static GenerationSettings Generation
        {
            get;
        }
        internal static MailSettings Mail
        {
            get;
        }
        internal static ElevationSettings Elevation
        {
            get;
        }
        internal static EpicLootSettings EpicLoot
        {
            get;
        }
        internal static JewelcraftingSettings Jewelcrafting
        {
            get;
        }
        internal static AppearanceSettings Appearance
        {
            get;
        }
        internal static ProgressionSettings Progression
        {
            get;
        }
        internal static DialogueSettings Dialogue
        {
            get;
        }

        static Tuning()
        {
            Commodities = new CommoditiesSettings(Section(Load("Commodities.xml"), nameof(Commodities)));
            Shop = new ShopSettings(Section(Load("Shop.xml"), nameof(Shop)));
            XmlElement compatibilityData = Load("Compatibility.xml");
            Monstrum = new MonstrumSettings(Section(compatibilityData, nameof(Monstrum)));
            XmlElement upgradesData = Load("Upgrades.xml");
            Upgrades = new UpgradesSettings(Section(upgradesData, nameof(Upgrades)));
            BountyRewards = new BountyRewardsSettings(Section(Load("Bounties.xml"), nameof(BountyRewards)));
            Generation = new GenerationSettings(Section(Load("Generation.xml"), nameof(Generation)));
            Mail = new MailSettings(Section(Load("Mail.xml"), nameof(Mail)));
            XmlElement merchantsData = Load("Merchants.xml");
            Elevation = new ElevationSettings(Section(merchantsData, nameof(Elevation)));
            EpicLoot = new EpicLootSettings(Section(compatibilityData, nameof(EpicLoot)));
            Jewelcrafting = new JewelcraftingSettings(Section(compatibilityData, nameof(Jewelcrafting)));
            Appearance = new AppearanceSettings(Section(merchantsData, nameof(Appearance)));
            Progression = new ProgressionSettings(Section(upgradesData, nameof(Progression)));
            Dialogue = new DialogueSettings(Section(Load("Dialogue.xml"), nameof(Dialogue)));
        }

        private static XmlElement Load(string resource)
        {
            var document = new XmlDocument { XmlResolver = null };
            using (var stream = typeof(Tuning).Assembly.GetManifestResourceStream(resource))
            {
                if (stream == null)
                {

                    throw new InvalidOperationException(string.Format("Missing embedded tuning file {0}.", resource));
                }

                document.Load(stream);
            }
            if (document.DocumentElement == null || document.DocumentElement.Name != "EconomyTuning")
            {

                throw new FormatException(string.Format("{0} must have an EconomyTuning root.", resource));
            }

            return document.DocumentElement;
        }

        private static XmlElement Section(XmlElement root, string name)
        {
            XmlElement[] sections = Children(root, name).ToArray();
            if (sections.Length != 1)
            {

                throw new FormatException($"Tuning: expected exactly one {name} section.");
            }

            return sections[0];
        }
        private static IEnumerable<XmlElement> Children(XmlElement parent, string name) =>
            parent.ChildNodes.OfType<XmlElement>().Where(x => x.Name == name);
        private static IReadOnlyList<T> ReadRows<T>(XmlElement parent, string name, Func<XmlElement, T> read) =>
            Array.AsReadOnly(Children(parent, name).Select(read).ToArray());
        private static IEnumerable<XmlElement> CatalogChildren(XmlElement parent, string name, string additional = null)
        {
            foreach (XmlElement child in parent.ChildNodes.OfType<XmlElement>())
            {
                if (child.Name == name)
                {

                    yield return child;
                }

                else if (child.Name != additional)
                {

                    throw new FormatException(string.Format("Tuning: unexpected element {1} in {0}.", parent.Name, child.Name));
                }
            }
        }

        private static IEnumerable<T> TierItems<T>(XmlElement parent, Func<int, XmlElement, T> read)
        {
            foreach (XmlElement tier in CatalogChildren(parent, "Tier"))
            {
                int level = Int(tier, "level");
                foreach (XmlElement item in CatalogChildren(tier, "Item"))
                {

                    yield return read(level, item);
                }
            }
        }

        private static string Text(XmlElement row, string name)
        {
            if (!row.HasAttribute(name))
            {

                throw new FormatException(string.Format("Tuning: missing {0}.{1}", row.Name, name));
            }

            return row.GetAttribute(name);
        }
        private static int Int(XmlElement row, string name) => XmlConvert.ToInt32(Text(row, name));
        private static float Float(XmlElement row, string name) => XmlConvert.ToSingle(Text(row, name));
        private static double Double(XmlElement row, string name) => XmlConvert.ToDouble(Text(row, name));
        private static bool Bool(XmlElement row, string name) => XmlConvert.ToBoolean(Text(row, name));
        private static bool Bool(XmlElement row, string name, bool defaultValue) =>
            row.HasAttribute(name) ? Bool(row, name) : defaultValue;
        private static string Text(XmlElement row, XmlElement defaults, string name) =>
            row.HasAttribute(name) ? Text(row, name) : Text(defaults, name);
        private static MerchantId Merchant(XmlElement row, string name) => MerchantIdentity.Parse(Text(row, name));

        internal static long GrandAmount(long amount) =>
            (amount * BountyRewards.GrandNumerator + BountyRewards.GrandDenominator - 1) / BountyRewards.GrandDenominator;

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static bool Unique(IEnumerable<string> names)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return names.All(name => !string.IsNullOrWhiteSpace(name) && seen.Add(name));
        }

        internal static void Check(int maximumTier)
        {
            if (BountyRewards.GrandDenominator <= 0 || BountyRewards.GrandNumerator <= 0)
            {

                throw new FormatException("Tuning: Grand reward multipliers must be positive.");
            }

            if (!Upgrades.Stages.Select(x => x.FromTier).OrderBy(x => x).SequenceEqual(Enumerable.Range(1, maximumTier - 1)))
            {

                throw new FormatException("Tuning: invalid upgrade stages.");
            }

            var tiers = Enumerable.Range(1, maximumTier);
            if (!BountyRewards.ByTier.Keys.OrderBy(x => x).SequenceEqual(tiers) ||
                !EpicLoot.ByTier.Keys.OrderBy(x => x).SequenceEqual(tiers) ||
                !Jewelcrafting.ByTier.Keys.OrderBy(x => x).SequenceEqual(tiers))
            {

                throw new FormatException("Tuning: missing or invalid reward tiers.");
            }

            foreach (var tier in BountyRewards.ByTier.Values)
            {

                if (tier.MinimumReward < 0 || tier.MaximumReward == int.MaxValue ||
                    tier.MaximumReward < (long)tier.MinimumReward + BountyRewards.BudgetPadding ||
                    tier.StandardSlots < 2 || tier.StandardSlots > 6 || tier.GrandSlots < 2 || tier.GrandSlots > 6)
                {

                    throw new FormatException(string.Format("Tuning: invalid bounty limits for tier {0}", tier.Tier));
                }
            }

            if (Shop.MinimumPremiumOffers < 0 || Shop.MaximumPremiumOffers < Shop.MinimumPremiumOffers || Shop.MaximumPremiumOffers == int.MaxValue)
            {

                throw new FormatException("Tuning: invalid premium offer range.");
            }

            var merchants = MerchantIdentity.Names().OrderBy(x => x, StringComparer.Ordinal);
            if (!Generation.Merchants.Select(x => MerchantIdentity.Name(x.Id)).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(merchants) ||
                !Appearance.Merchants.Select(x => MerchantIdentity.Name(x.Id)).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(merchants))
            {

                throw new FormatException("Tuning: invalid merchant definitions.");
            }

            if (Mail.MinimumPostage <= 0 || Mail.PostagePerKilometre < 0 || Mail.DeliveryMinutes < 0)
            {

                throw new FormatException("Tuning: invalid mail costs or delivery time.");
            }

            if (Commodities.Items.Concat(Monstrum.Items).Any(item => item.UnlockTier < 1 || item.UnlockTier > maximumTier ||
                item.BaseQuantity <= 0 || item.MaxTierQuantity <= 0 || item.GrandQuantityCap <= 0 || item.CoinsPerUnit <= 0) ||
                Shop.Items.Any(item => item.UnlockTier < 1 || item.UnlockTier > maximumTier ||
                !ShopLimits.Valid(item.BaseUnitPrice, item.BaseStock)))
            {

                throw new FormatException("Tuning: invalid commodity or shop values.");
            }

            if (Monstrum.Items.Any(item => item.BaseStock < 0 || item.BaseStock > ShopLimits.MaximumBaseStock ||
                item.BaseUnitPrice < 0 || item.BaseUnitPrice > ShopLimits.MaximumUnitPrice ||
                (item.BaseStock > 0 && !ShopLimits.Valid(item.BaseUnitPrice, item.BaseStock))))
            {

                throw new FormatException("Tuning: invalid Monstrum values.");
            }

            if (Upgrades.Stages.Any(stage => stage.Materials.Count == 0 ||
                !Unique(stage.Materials.Select(item => item.Prefab)) ||
                stage.Materials.Any(item => item.Amount <= 0 || item.Amount > TransferLimits.MaximumItemAmount)))
            {

                throw new FormatException("Tuning: invalid Upgrades settings.");
            }

            if (!Unique(Commodities.Items.Concat(Monstrum.Items).Select(item =>
                string.IsNullOrWhiteSpace(item.Prefab) ? null : MerchantIdentity.Name(item.Merchant) + ":" + item.Prefab)))
            {

                throw new FormatException("Tuning: invalid Commodities settings.");
            }

            if (Shop.Items.Any(item => string.IsNullOrWhiteSpace(item.Prefab)) ||
                !Unique(Shop.Items.Select(item => MerchantIdentity.Name(item.Merchant) + ":" + item.Prefab)
                .Concat(Monstrum.Items.Where(item => item.BaseStock > 0).Select(item => MerchantIdentity.Name(item.Merchant) + ":" + item.Prefab))))
            {

                throw new FormatException("Tuning: invalid Shop settings.");
            }

            if (Mail.Materials.Count == 0 || !Unique(Mail.Materials.Select(item => item.Prefab)) || Mail.Materials.Any(item => item.Amount <= 0))
            {

                throw new FormatException("Tuning: invalid Mail settings.");
            }

            if (!Unique(Elevation.Stalls.Select(item => item.Blueprint)) || Elevation.Stalls.Any(item => !Finite(item.Offset)))
            {

                throw new FormatException("Tuning: invalid Elevation settings.");
            }

            if (Generation.Quantity <= 0 || Generation.PlatformRadius <= 0 || Generation.MinimumDistance < 0 ||
                Generation.MaximumDistance < Generation.MinimumDistance || Generation.MaximumDistance <= 0 ||
                Generation.MinimumSpacing < 0 || Generation.MaximumTerrainDelta < 0 || Generation.BlendPadding < 0 ||
                !new double[] { Generation.PlatformRadius, Generation.MinimumDistance, Generation.MaximumDistance, Generation.MinimumSpacing,
                    Generation.MaximumTerrainDelta, Generation.BlendPadding, Generation.MinimumAltitude }.All(Finite))
            {

                throw new FormatException("Tuning: invalid Generation settings.");
            }

            Progression.Check(maximumTier);
            if (!Finite(BountyRewards.PreferredWeight) || BountyRewards.PreferredWeight <= 0 ||
                BountyRewards.BulkValueLimit <= 0 || BountyRewards.RareValueThreshold <= 0 ||
                BountyRewards.VeryRareValueThreshold < BountyRewards.RareValueThreshold ||
                BountyRewards.RareQuantityMultiplier <= 0 || BountyRewards.VeryRareQuantityMultiplier <= 0 || BountyRewards.BudgetPadding < 0)
            {

                throw new FormatException("Tuning: invalid BountyRewards settings.");
            }

            if (EpicLoot.ByTier.Values.Any(x => x.BonusChance < 0 || x.BonusChance > 100) ||
                Jewelcrafting.ByTier.Values.Any(x => x.Standard < 0 || x.Grand < 0))
            {

                throw new FormatException("Tuning: invalid optional reward settings.");
            }
        }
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
                ByTier = new ReadOnlyDictionary<int, BountyTier>(Children(row, "Tier").Select(x => new BountyTier(x)).ToDictionary(x => x.Tier));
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
            internal IReadOnlyDictionary<int, EpicLootTier> ByTier
            {
                get;
            }

            internal EpicLootSettings(XmlElement row)
            {
                EnchantingMaterials = Int(row, "enchantingMaterials");
                AugmentingMaterials = Int(row, "augmentingMaterials");
                ByTier = new ReadOnlyDictionary<int, EpicLootTier>(Children(row, "Tier").Select(x => new EpicLootTier(x)).ToDictionary(x => x.Tier));
            }
        }

        internal sealed class JewelcraftingSettings
        {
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
                ByTier = new ReadOnlyDictionary<int, GemTier>(Children(row, "Tier").Select(x => new GemTier(x)).ToDictionary(x => x.Tier));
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
                    if (text.Length == 0 || text.Any(string.IsNullOrWhiteSpace))
                    {

                        throw new FormatException("Tuning: invalid Dialogue settings.");
                    }

                    lines.Add(merchant, Array.AsReadOnly(text));
                }
                if (lines.Count != MerchantIdentity.Names().Length)
                {

                    throw new FormatException("Tuning: invalid Dialogue settings.");
                }

                Lines = new ReadOnlyDictionary<MerchantId, IReadOnlyList<string>>(lines);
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
            internal int ThrivingEconomyTier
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
                ThrivingEconomyTier = Int(row, "thrivingEconomyTier");
                MailTier = Int(row, "mailTier");
                Gates = ReadRows(row, "Gate", x => new GateDefinition(x));
                foreach (XmlElement tier in CatalogChildren(row, "Tier", "Gate"))
                {
                    _discounts.Add(Int(tier, "level"), Int(tier, "discount"));
                }
            }

            internal int PurchaseDiscount(int tier)
            {
                int level = Math.Max(1, Math.Min(_discounts.Count, tier));
                return _discounts[level];
            }

            internal bool HasGrandBounties(int tier) => tier >= GrandTier;
            internal bool HasThrivingEconomy(int tier) => tier >= ThrivingEconomyTier;
            internal bool HasRemoteTrading(int tier) => tier >= MailTier;

            internal void Check(int maximumTier)
            {
                if (!_discounts.Keys.OrderBy(tier => tier).SequenceEqual(Enumerable.Range(1, maximumTier)) ||
                    _discounts.Values.Any(discount => discount < 0 || discount >= 100) ||
                    GrandTier < 1 || GrandTier > maximumTier || ThrivingEconomyTier < 1 || ThrivingEconomyTier > maximumTier ||
                    MailTier < 1 || MailTier > maximumTier)
                {

                    throw new FormatException("Tuning: invalid Progression settings.");
                }
            }
        }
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
