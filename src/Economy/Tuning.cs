using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;

namespace ValeriusEconomy
{
    internal static partial class Tuning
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
        internal static MarketSettings Market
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
            XmlElement commoditiesData = Load("Commodities.xml");
            Commodities = new CommoditiesSettings(Section(commoditiesData, nameof(Commodities)));
            XmlElement shopData = Load("Shop.xml");
            Shop = new ShopSettings(Section(shopData, nameof(Shop)));
            XmlElement compatibilityData = Load("Compatibility.xml");
            Monstrum = new MonstrumSettings(Section(compatibilityData, nameof(Monstrum)));
            XmlElement upgradesData = Load("Upgrades.xml");
            Upgrades = new UpgradesSettings(Section(upgradesData, nameof(Upgrades)));
            XmlElement bountiesData = Load("Bounties.xml");
            BountyRewards = new BountyRewardsSettings(Section(bountiesData, nameof(BountyRewards)));
            XmlElement marketData = Load("Market.xml");
            Market = new MarketSettings(Section(marketData, nameof(Market)));
            XmlElement generationData = Load("Generation.xml");
            Generation = new GenerationSettings(Section(generationData, nameof(Generation)));
            XmlElement mailData = Load("Mail.xml");
            Mail = new MailSettings(Section(mailData, nameof(Mail)));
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
                    throw Errors.Operation(Failure.TuningMissing, resource);
                document.Load(stream);
            }
            if (document.DocumentElement == null || document.DocumentElement.Name != "EconomyTuning")
                throw Errors.Format(Failure.InvalidTuningRoot, resource);
            return document.DocumentElement;
        }

        private static XmlElement Section(XmlElement root, string name)
        {
            XmlElement[] sections = Children(root, name).ToArray();
            if (sections.Length != 1)
                throw Errors.Format(Failure.InvalidTuningSection, name);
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
                    yield return child;
                else if (child.Name != additional)
                    throw Errors.Format(Failure.UnexpectedTuningElement, parent.Name, child.Name);
            }
        }

        private static IEnumerable<T> TierItems<T>(XmlElement parent, Func<int, XmlElement, T> read)
        {
            foreach (XmlElement tier in CatalogChildren(parent, "Tier"))
            {
                int level = Int(tier, "level");
                foreach (XmlElement item in CatalogChildren(tier, "Item"))
                    yield return read(level, item);
            }
        }

        private static string Text(XmlElement row, string name)
        {
            if (!row.HasAttribute(name))
                throw Errors.Format(Failure.MissingTuningAttribute, row.Name, name);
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
                throw Errors.Format(Failure.InvalidGrandMultipliers);
            if (!Upgrades.Stages.Select(x => x.FromTier).OrderBy(x => x).SequenceEqual(Enumerable.Range(1, maximumTier - 1)))
                throw Errors.Format(Failure.InvalidUpgradeStages);
            var tiers = Enumerable.Range(1, maximumTier);
            if (!BountyRewards.ByTier.Keys.OrderBy(x => x).SequenceEqual(tiers) ||
                !EpicLoot.ByTier.Keys.OrderBy(x => x).SequenceEqual(tiers) ||
                !Jewelcrafting.ByTier.Keys.OrderBy(x => x).SequenceEqual(tiers))
                throw Errors.Format(Failure.InvalidRewardTiers);
            foreach (var tier in BountyRewards.Tiers)
                if (tier.MinimumReward < 0 || tier.MaximumReward == int.MaxValue ||
                    tier.MaximumReward < (long)tier.MinimumReward + BountyRewards.BudgetPadding ||
                    tier.StandardSlots < 2 || tier.StandardSlots > 6 || tier.GrandSlots < 2 || tier.GrandSlots > 6)
                    throw Errors.Format(Failure.InvalidBountyLimits, tier.Tier);
            if (Shop.MinimumPremiumOffers < 0 || Shop.MaximumPremiumOffers < Shop.MinimumPremiumOffers || Shop.MaximumPremiumOffers == int.MaxValue)
                throw Errors.Format(Failure.InvalidPremiumRange);
            var merchants = MerchantIdentity.Names().OrderBy(x => x, StringComparer.Ordinal);
            if (!Generation.Merchants.Select(x => MerchantIdentity.Name(x.Id)).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(merchants) ||
                !Appearance.Merchants.Select(x => MerchantIdentity.Name(x.Id)).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(merchants))
                throw Errors.Format(Failure.InvalidMerchantDefinitions);
            if (Mail.MinimumPostage <= 0 || Mail.PostagePerKilometre < 0 || Mail.DeliveryMinutes < 0)
                throw Errors.Format(Failure.InvalidMailSettings);
            if (Commodities.Items.Any(item => item.UnlockTier < 1 || item.UnlockTier > maximumTier ||
                item.BaseQuantity <= 0 || item.MaxTierQuantity <= 0 || item.GrandQuantityCap <= 0 || item.CoinsPerUnit <= 0) ||
                Shop.Items.Any(item => item.UnlockTier < 1 || item.UnlockTier > maximumTier ||
                !ShopLimits.Valid(item.BaseUnitPrice, item.BaseStock)))
                throw Errors.Format(Failure.InvalidCatalogValues);
            if (Monstrum.Items.Any(item => item.UnlockTier < 1 || item.UnlockTier > maximumTier ||
                item.BaseQuantity <= 0 || item.MaxTierQuantity <= 0 || item.GrandQuantityCap <= 0 ||
                item.CoinsPerUnit <= 0 || item.BaseStock < 0 || item.BaseStock > ShopLimits.MaximumBaseStock ||
                item.BaseUnitPrice < 0 || item.BaseUnitPrice > ShopLimits.MaximumUnitPrice ||
                (item.BaseStock > 0 && !ShopLimits.Valid(item.BaseUnitPrice, item.BaseStock))))
                throw Errors.Format(Failure.InvalidMonstrumValues);
            if (Market.ReferenceValue <= 1 || Market.RecoveryHours <= 0 || Market.InflationActivity <= 0 ||
                double.IsNaN(Market.ReferenceValue) || double.IsInfinity(Market.ReferenceValue))
                throw Errors.Format(Failure.InvalidMarketValues);
            if (Upgrades.Stages.Any(stage => stage.Materials.Count == 0 ||
                !Unique(stage.Materials.Select(item => item.Prefab)) ||
                stage.Materials.Any(item => item.Amount <= 0 || item.Amount > TransferLimits.MaximumItemAmount)))
                throw Errors.Format(Failure.InvalidTuningValues, nameof(Upgrades));
            if (Commodities.Items.Concat(Monstrum.Items).Any(item => string.IsNullOrWhiteSpace(item.Prefab)) ||
                !Unique(Commodities.Items.Concat(Monstrum.Items).Select(item => MerchantIdentity.Name(item.Merchant) + ":" + item.Prefab)))
                throw Errors.Format(Failure.InvalidTuningValues, nameof(Commodities));
            if (Shop.Items.Any(item => string.IsNullOrWhiteSpace(item.Prefab)) ||
                !Unique(Shop.Items.Select(item => MerchantIdentity.Name(item.Merchant) + ":" + item.Prefab)
                .Concat(Monstrum.Items.Where(item => item.BaseStock > 0).Select(item => MerchantIdentity.Name(item.Merchant) + ":" + item.Prefab))))
                throw Errors.Format(Failure.InvalidTuningValues, nameof(Shop));
            if (Mail.Materials.Count == 0 || !Unique(Mail.Materials.Select(item => item.Prefab)) || Mail.Materials.Any(item => item.Amount <= 0))
                throw Errors.Format(Failure.InvalidTuningValues, nameof(Mail));
            if (!Unique(Elevation.Stalls.Select(item => item.Blueprint)) || Elevation.Stalls.Any(item => !Finite(item.Offset)))
                throw Errors.Format(Failure.InvalidTuningValues, nameof(Elevation));
            if (Generation.Quantity <= 0 || Generation.PlatformRadius <= 0 || Generation.MinimumDistance < 0 ||
                Generation.MaximumDistance < Generation.MinimumDistance || Generation.MaximumDistance <= 0 ||
                Generation.MinimumSpacing < 0 || Generation.MaximumTerrainDelta < 0 || Generation.BlendPadding < 0 ||
                !new double[] { Generation.PlatformRadius, Generation.MinimumDistance, Generation.MaximumDistance, Generation.MinimumSpacing,
                    Generation.MaximumTerrainDelta, Generation.BlendPadding, Generation.MinimumAltitude }.All(Finite))
                throw Errors.Format(Failure.InvalidTuningValues, nameof(Generation));
            if (!new[] { Market.MinimumElasticity, Market.ReferenceValue, Market.InitialLowValue, Market.InitialStep,
                    Market.StreakStep, Market.RecoveryHours, Market.InflationStep, Market.InflationActivity }.All(Finite) ||
                Market.MinimumElasticity < 0 || Market.InitialLowValue < 0 || Market.InitialStep < 0 || Market.StreakStep < 0 || Market.InflationStep < 0)
                throw Errors.Format(Failure.InvalidTuningValues, nameof(Market));
            Progression.Check(maximumTier);
            if (!Finite(BountyRewards.PreferredWeight) || BountyRewards.PreferredWeight <= 0 ||
                BountyRewards.BulkValueLimit <= 0 || BountyRewards.RareValueThreshold <= 0 ||
                BountyRewards.VeryRareValueThreshold < BountyRewards.RareValueThreshold ||
                BountyRewards.RareQuantityMultiplier <= 0 || BountyRewards.VeryRareQuantityMultiplier <= 0 || BountyRewards.BudgetPadding < 0)
                throw Errors.Format(Failure.InvalidTuningValues, nameof(BountyRewards));
            if (EpicLoot.Tiers.Any(x => x.BonusChance < 0 || x.BonusChance > 100) ||
                Jewelcrafting.Tiers.Any(x => x.Standard < 0 || x.Grand < 0))
                throw Errors.Format(Failure.InvalidOptionalRewards);
        }
    }
}
