using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;
using System.Collections.Generic;

namespace ValeriusYAMM
{
    // Send host tuning so client price quotes match.
    [Serializable, XmlType(TypeName = "MarketSettings"), XmlRoot("MarketSettings")]
    public sealed class MarketTuning
    {
        [XmlAttribute("enabled")] public bool Enabled { get; set; } = true;
        [XmlAttribute("initialLowValue")] public double InitialLowValue { get; set; } = 1.25d;
        [XmlAttribute("initialStep")] public double InitialStep { get; set; } = 0.08d;
        [XmlAttribute("streakStep")] public double StreakStep { get; set; } = 0.04d;
        [XmlAttribute("recoveryHours")] public double RecoveryHours { get; set; } = 48d;
        [XmlAttribute("minimumMultiplier")] public double MinimumMultiplier { get; set; } = 0.25d;
        [XmlAttribute("maximumMultiplier")] public double MaximumMultiplier { get; set; } = 4d;
        [XmlAttribute("minimumUnitValue")] public double MinimumUnitValue { get; set; } = 1d;
        [XmlAttribute("maximumPremiumStockMultiplier")] public double MaximumPremiumStockMultiplier { get; set; } = 2d;
        [XmlAttribute("sensitivityLow")] public double SensitivityLow { get; set; } = 0d;
        [XmlAttribute("sensitivityMid")] public double SensitivityMid { get; set; } = 1.25d;
        [XmlAttribute("sensitivityHigh")] public double SensitivityHigh { get; set; } = 2.5d;
        [XmlAttribute("contractPressure")] public double ContractPressure { get; set; } = 0.25d;
        [XmlAttribute("capacityExpansion")] public double CapacityExpansion { get; set; } = 0.04d;
        [XmlAttribute("bountyCapacityResponse")] public double BountyCapacityResponse { get; set; } = 2.5d;
        [XmlAttribute("shopPriceFactor")] public double ShopPriceFactor { get; set; } = 1d;
        [XmlAttribute("bountyPayoutFactor")] public double BountyPayoutFactor { get; set; } = 1d;
        [XmlAttribute("bountySizeFactor")] public double BountySizeFactor { get; set; } = 1d;
        [XmlAttribute("shopStockFactor")] public double ShopStockFactor { get; set; } = 1.15d;
        [XmlArray("ItemSensitivityOverrides"), XmlArrayItem("Item")]
        public MarketSensitivityOverride[] Overrides { get; set; } = Array.Empty<MarketSensitivityOverride>();

        internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static void Check(double value, double min, double max, string name)
        {
            if (!Finite(value) || value < min || value > max)
            {

                throw new FormatException("Invalid market setting: " + name);
            }
        }
        internal void Validate()
        {
            Check(SensitivityLow, 0d, 1000000d, "sensitivityLow");
            Check(SensitivityMid, 0d, 1000000d, "sensitivityMid");
            Check(SensitivityHigh, 0d, 1000000d, "sensitivityHigh");
            Check(ContractPressure, 0d, 2d, "contractPressure");
            Check(CapacityExpansion, .01d, 4d, "capacityExpansion");
            Check(BountyCapacityResponse, 0d, 5d, "bountyCapacityResponse");
            Check(InitialStep, 0d, 100d, "initialStep");
            Check(StreakStep, 0d, 100d, "streakStep");
            Check(InitialLowValue, 1d, 1e9d, "initialLowValue");
            Check(RecoveryHours, .000001d, 1e9d, "recoveryHours");
            Check(MinimumMultiplier, 1e-9d, 1d, "minimumMultiplier");
            Check(MaximumMultiplier, 1d, 1e9d, "maximumMultiplier");
            Check(MinimumUnitValue, 1d, 1e9d, "minimumUnitValue");
            Check(MaximumPremiumStockMultiplier, 1d, 1e9d, "maximumPremiumStockMultiplier");
            Check(ShopPriceFactor, .25d, 4d, "shopPriceFactor");
            Check(BountyPayoutFactor, .25d, 4d, "bountyPayoutFactor");
            Check(BountySizeFactor, .25d, 4d, "bountySizeFactor");
            Check(ShopStockFactor, .25d, 4d, "shopStockFactor");
            if (SensitivityLow > SensitivityMid || SensitivityMid > SensitivityHigh ||
                MinimumUnitValue / Math.Min(InitialLowValue, 2d) > MaximumMultiplier)
            {

                throw new FormatException("Inconsistent market limits or sensitivity anchors.");
            }

            if (Overrides == null)
            {
                Overrides = Array.Empty<MarketSensitivityOverride>();
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in Overrides)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Prefab) || !names.Add(item.Prefab))
                {

                    throw new FormatException("Invalid or duplicate sensitivity override.");
                }

                Check(item.Sensitivity, 0, 1000000, item.Prefab);
            }
        }
        internal double Sensitivity(string prefab, int value)
        {
            var item = Overrides.FirstOrDefault(x => string.Equals(x.Prefab, prefab, StringComparison.OrdinalIgnoreCase));
            if (item != null)
            {

                return item.Sensitivity;
            }
            // Use original catalogue buckets even when tuning anchors change.

            double s = .005 + .995 * Math.Log(Math.Max(1, value)) / Math.Log(3000);
            return s < .2 ? SensitivityLow : s < .4 ? (SensitivityLow + SensitivityMid) / 2 :
                s < .6 ? SensitivityMid : s < .8 ? (SensitivityMid + SensitivityHigh) / 2 : SensitivityHigh;
        }
        internal static MarketTuning Load(string root)
        {
            string path = Path.Combine(root, "Market.xml");
            if (!File.Exists(path))
            {

                return new MarketTuning();
            }

            var doc = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 1000000 }))
            {
                doc.Load(reader);
            }

            var element = doc.DocumentElement;
            if (element == null || element.Name != "EconomyTuning")
            {
                throw new FormatException("Expected EconomyTuning: " + path);
            }

            var markets = element.SelectNodes("Market");
            if (markets.Count != 1)
            {
                throw new FormatException("Expected exactly one Market element.");
            }

            var market = (XmlElement)markets[0];
            double Read(string name)
            {
                if (!market.HasAttribute(name))
                {

                    throw new FormatException("Missing market setting: " + name);
                }

                double value = XmlConvert.ToDouble(market.GetAttribute(name));
                market.RemoveAttribute(name);
                return value;
            }
            var settings = new MarketTuning
            {
                Enabled = !market.HasAttribute("enabled") || XmlConvert.ToBoolean(market.GetAttribute("enabled")),
                InitialLowValue = Read("initialLowValue"),
                InitialStep = Read("initialStep"),
                StreakStep = Read("streakStep"),
                RecoveryHours = Read("recoveryHours"),
                MinimumMultiplier = Read("minimumMultiplier"),
                MaximumMultiplier = Read("maximumMultiplier"),
                MinimumUnitValue = Read("minimumUnitValue"),
                MaximumPremiumStockMultiplier = Read("maximumPremiumStockMultiplier"),
                SensitivityLow = Read("sensitivityLow"),
                SensitivityMid = Read("sensitivityMid"),
                SensitivityHigh = Read("sensitivityHigh"),
                ContractPressure = Read("contractPressure"),
                CapacityExpansion = Read("capacityExpansion"),
                BountyCapacityResponse = Read("bountyCapacityResponse"),
                ShopPriceFactor = Read("shopPriceFactor"),
                BountyPayoutFactor = Read("bountyPayoutFactor"),
                BountySizeFactor = Read("bountySizeFactor"),
                ShopStockFactor = Read("shopStockFactor"),
            };
            market.RemoveAttribute("enabled");
            if (market.Attributes.Count != 0)
            {

                throw new FormatException("Unknown market setting: " + market.Attributes[0].Name);
            }

            var overrides = element.SelectNodes("ItemSensitivityOverrides");
            if (overrides.Count != 1 || element.ChildNodes.OfType<XmlElement>().Count() != 2)
            {

                throw new FormatException("Expected one ItemSensitivityOverrides element.");
            }

            settings.Overrides = ((XmlElement)overrides[0]).ChildNodes.OfType<XmlElement>().Select(x =>
            {
                if (x.Name != "Item" || !x.HasAttribute("prefab") || !x.HasAttribute("sensitivity") || x.Attributes.Count != 2)
                {

                    throw new FormatException("Invalid sensitivity override.");
                }

                return new MarketSensitivityOverride { Prefab = x.GetAttribute("prefab"), Sensitivity = XmlConvert.ToDouble(x.GetAttribute("sensitivity")) };
            }).ToArray();
            return settings;
        }
    }
    [Serializable]
    public sealed class MarketSensitivityOverride
    {
        [XmlAttribute("prefab")]
        public string Prefab
        {
            get; set;
        }
        [XmlAttribute("sensitivity")]
        public double Sensitivity
        {
            get; set;
        }
    }
}
