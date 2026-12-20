using System;
using System.Linq;
using System.Collections.Generic;

namespace ValeriusYAMM
{
    [Serializable]
    public sealed class CommodityMarketEntry
    {
        internal CommodityMarketEntry Copy() => (CommodityMarketEntry)MemberwiseClone();
        public string Prefab
        {
            get; set;
        }
        public double LogMultiplier
        {
            get; set;
        }
        public double PressureStreak
        {
            get; set;
        }
        public double BountyScale { get; set; } = 1;
        public double ShopScale { get; set; } = 1;
        public double Completed
        {
            get; set;
        }
        public double Expired
        {
            get; set;
        }
        public double Sold
        {
            get; set;
        }
        public double NormalSalesRate
        {
            get; set;
        }
    }

    public partial class EconomyState
    {
        private RecordIndex<string, CommodityMarketEntry> _market =
            new RecordIndex<string, CommodityMarketEntry>(entry => entry.Prefab, StringComparer.OrdinalIgnoreCase);
        public CommodityMarketEntry[] CommodityMarket
        {
            get => _market.Export(entry => entry.Copy());
            set => _market = RecordIndex<string, CommodityMarketEntry>.Import(value,
                entry => entry.Prefab, entry => entry.Copy(), StringComparer.OrdinalIgnoreCase);
        }
        public MarketTuning MarketTuning { get; set; } = new MarketTuning();
        public long MarketUpdatedUtcTicks
        {
            get; set;
        }

        internal bool MarketEnabled(int tier) => MarketTuning.Enabled && DevelopmentTuning.HasThrivingEconomy(tier);
        internal bool MarketEnabled(string merchant) => MarketEnabled(Tier(merchant));

        private CommodityMarketEntry MarketEntry(string prefab) => _market.Find(prefab);
        private CommodityMarketEntry EnsureMarketEntry(string prefab)
        {
            var entry = MarketEntry(prefab);
            if (entry != null)
            {
                return entry;
            }

            entry = new CommodityMarketEntry { Prefab = prefab };
            _market.Add(entry);
            return entry;
        }
        private static double Clamp(double x, double lo, double hi) => Math.Max(lo, Math.Min(hi, x));
        private static double Factor(double x) => Math.Exp(Clamp(x, -700, 700));
        private static double Decay(double dt, double halfLife) => Math.Pow(.5, dt / halfLife);
        private static double Weight(double dt, double halfLife) => 1 - Decay(dt, halfLife);
        private static double Valid(double x, double fallback = 0) => global::ValeriusYAMM.MarketTuning.Finite(x) ? x : fallback;
        private static double Scale(double x) => Clamp(double.IsNaN(x) ? 1 : x, 1e-9, 1e9);
        private double InitialMarketValue(int baseValue) => baseValue == 1 ? MarketTuning.InitialLowValue : baseValue;
        private static int MarketBaseValue(string prefab)
        {
            int value = BountyCatalog.BaseUnitValue(prefab);
            if (value > 0)
            {

                return value;
            }

            return MerchantBuyCatalog.CommodityBasePrice(prefab);
        }
        internal double MinimumMarketFactor(string prefab)
        {
            int value = MarketBaseValue(prefab);
            return value > 0 ? Math.Max(MarketTuning.MinimumMultiplier, MarketTuning.MinimumUnitValue / InitialMarketValue(value)) : MarketTuning.MinimumMultiplier;
        }
        private double ClampMarketLog(string prefab, double log) => Clamp(log, Math.Log(MinimumMarketFactor(prefab)), Math.Log(MarketTuning.MaximumMultiplier));
        internal double MarketFactor(string prefab, int tier) => MarketEnabled(tier)
            ? Factor(ClampMarketLog(prefab, MarketEntry(prefab)?.LogMultiplier ?? 0)) : 1;
        internal double MarketValue(string prefab, int baseValue, int tier) => MarketEnabled(tier)
            ? Math.Max(MarketTuning.MinimumUnitValue, InitialMarketValue(baseValue) * MarketFactor(prefab, tier)) : baseValue;
        internal static int PositiveInt(double value, int maximum = int.MaxValue) =>
            (int)Math.Max(1, Math.Min(maximum, Math.Round(value, MidpointRounding.AwayFromZero)));
        internal int ShopUnitPrice(BuyListing listing, int level)
        {
            double basis = (double)listing.BaseUnitPrice * (100 - DevelopmentTuning.PurchaseDiscount(level)) / 100.0 * MarketTuning.ShopPriceFactor;
            if (!MarketEnabled(level))
            {

                return PositiveInt(Math.Ceiling(basis));
            }

            int start = PositiveInt(Math.Ceiling(basis * Clamp(1, MinimumMarketFactor(listing.Prefab), MarketTuning.MaximumMultiplier)));
            double low = Math.Min(start, Math.Ceiling(start * MarketTuning.MinimumMultiplier));
            double high = Math.Max(start, Math.Floor(start * MarketTuning.MaximumMultiplier));
            return PositiveInt(Clamp(Math.Ceiling(basis * MarketFactor(listing.Prefab, level)), Math.Max(1, low), Math.Min(int.MaxValue, high)));
        }
        internal double BountyQuantityFactor(string prefab, int tier, int value) => MarketTuning.BountySizeFactor *
            (MarketEnabled(tier) ? value / InitialMarketValue(value) * (MarketEntry(prefab)?.BountyScale ?? 1) : 1);

        internal double AdaptiveShopScale(string merchant, string prefab) => MarketEnabled(merchant)
            ? MarketEntry(prefab)?.ShopScale ?? 1 : 1;

        internal void RecordMarketOutcome(AssignedContract assignment, bool success)
        {
            if (!MarketEnabled(assignment.Tier) || !MarketEnabled(assignment.Merchant))
            {
                return;
            }

            var contract = BountyCatalog.FromAssignment(assignment);
            if (contract?.Items == null)
            {
                return;
            }

            foreach (string prefab in contract.Items.Select(x => x.Prefab).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (BountyCatalog.BaseUnitValue(prefab) <= 0)
                {
                    continue;
                }

                var entry = EnsureMarketEntry(prefab);
                if (success)
                {
                    entry.Completed++;
                }
                else
                {
                    entry.Expired++;
                }
            }
        }
        // Count committed sales only, never reservations or rejected/unaffordable requests.
        internal void RecordShopSale(string merchant, string prefab, int amount)
        {
            if (amount > 0 && MarketEnabled(merchant))
            {
                EnsureMarketEntry(prefab).Sold += amount;
            }
        }
        internal Action MarketSaleCheckpoint(string prefab)
        {
            var previous = MarketEntry(prefab)?.Copy();
            return () =>
            {
                _market.Remove(prefab);
                if (previous != null)
                {
                    _market.Add(previous);
                }
            };
        }
        internal void InitializeMarketClock(long now, int refreshMinutes)
        {
            if (MarketUpdatedUtcTicks <= 0 || MarketUpdatedUtcTicks > now)
            {
                long previous = NextGlobalOfferRefreshUtcTicks - TimeSpan.FromMinutes(refreshMinutes).Ticks;
                MarketUpdatedUtcTicks = NextGlobalOfferRefreshUtcTicks > 0 && previous > 0 ? Math.Min(now, previous) : now;
            }
        }
        internal bool InstallMarketTuning(MarketTuning settings)
        {
            settings.Validate();
            bool reset = MarketTuning.Enabled != settings.Enabled;
            MarketTuning = settings;
            if (reset || !settings.Enabled)
            {
                _market.Clear();
                MarketUpdatedUtcTicks = 0;
            }
            return reset;
        }

        internal void RefreshMarket(long now)
        {
            var k = MarketTuning;
            double dt = Math.Max(1d / 3600, TimeSpan.FromTicks(Math.Max(0, now - MarketUpdatedUtcTicks)).TotalHours);
            MarketUpdatedUtcTicks = now;
            if (!k.Enabled)
            {
                return;
            }
            // Only merchants with Thriving Economy contribute to the shared market.
            var shopGroups = MerchantBuyCatalog.All.Where(x => MarketEnabled(x.Merchant) && x.UnlockTier <= Tier(x.Merchant) && MerchantBuyCatalog.IsRegistered(x))
                .GroupBy(x => x.Prefab, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.ToArray(), StringComparer.OrdinalIgnoreCase);
            foreach (var prefab in shopGroups.Keys)
            {
                EnsureMarketEntry(prefab);
            }

            var bountyPrefabs = new HashSet<string>(BountyCatalog.MarketPrefabs(this), StringComparer.OrdinalIgnoreCase);
            foreach (var prefab in bountyPrefabs)
            {
                EnsureMarketEntry(prefab);
            }

            foreach (var x in _market.Records)
            {
                double exposure = x.Completed + x.Expired;
                bool bounty = bountyPrefabs.Contains(x.Prefab);
                bool shop = shopGroups.TryGetValue(x.Prefab, out var rows);
                double offered = 0, offeredBase = 0;
                if (shop)
                {

                    foreach (var row in rows)
                    {
                        if (row.Premium && !IsPremiumOffered(row.Merchant, row.Prefab))
                        {
                            continue;
                        }

                        offered += StockCapacity(row.Merchant, row.Prefab, row.BaseStock);
                        offeredBase += row.BaseStock * k.ShopStockFactor;
                    }
                }

                double bountyPressure = bounty && exposure > 0 ? (x.Expired - x.Completed) / exposure * k.ContractPressure : 0;
                double shopPressure = shop && offered > 0 && x.Sold > 0 ? (x.Sold - x.NormalSalesRate * dt) / Math.Max(1, offered) : 0;
                x.NormalSalesRate += Weight(dt, k.RecoveryHours) * (x.Sold / dt - x.NormalSalesRate);
                double change = (bountyPressure + shopPressure) / Math.Max(1, (bounty ? 1 : 0) + (shop ? 1 : 0));
                // Use the bounded market signal directly, with a bounded repetition bonus.
                change = Clamp(change, -dt, dt);
                int sign = Math.Sign(change);
                double prior = sign == Math.Sign(x.PressureStreak) ? Math.Abs(x.PressureStreak) : 0;
                double impulse = change * (k.InitialStep + k.StreakStep * Math.Min(1, prior));
                x.LogMultiplier = ClampMarketLog(x.Prefab, x.LogMultiplier * Decay(dt, k.RecoveryHours) + k.Sensitivity(x.Prefab, MarketBaseValue(x.Prefab)) * impulse);
                x.PressureStreak = sign * Math.Min(1, prior + Math.Abs(change));
                double m = Factor(x.LogMultiplier);
                Func<double, double, double> adapt = (old, goal) => Scale(old + (goal - old) * Weight(dt, Math.Max(.01, k.RecoveryHours * (goal >= old ? k.CapacityExpansion : 1))));
                double bountyGoal = Scale(Math.Pow(Math.Max(1e-6, 1 / m), k.BountyCapacityResponse));
                // Runtime cannot observe unfulfilled purchase requests. Use committed sales
                // relative to the base capacity of listings actually offered this interval.
                double demandGoal = offeredBase > 0 ? x.Sold / (.75 * offeredBase) : 1;
                x.BountyScale = adapt(x.BountyScale, bountyGoal);
                x.ShopScale = adapt(x.ShopScale, Clamp(Math.Max(1, demandGoal), 1, 4));
                x.Completed = x.Expired = x.Sold = 0;
            }
        }

        internal void NormalizeMarket()
        {
            _market.RemoveAll(x => string.IsNullOrEmpty(x.Prefab));
            foreach (var x in _market.Records)
            {
                x.LogMultiplier = ClampMarketLog(x.Prefab, Valid(x.LogMultiplier));
                x.PressureStreak = Valid(x.PressureStreak);
                x.BountyScale = Scale(x.BountyScale);
                x.ShopScale = Clamp(Valid(x.ShopScale, 1), 1, 4);
                x.Completed = Math.Max(0, Valid(x.Completed));
                x.Expired = Math.Max(0, Valid(x.Expired));
                x.Sold = Math.Max(0, Valid(x.Sold));
                x.NormalSalesRate = Math.Max(0, Valid(x.NormalSalesRate));
            }
        }

        internal void RecordExpiredOffer(AssignedContract offer, long now)
        {
            if (offer != null && offer.MarketViewed && !offer.HasDeposits && offer.ExpiresUtcTicks > 0 && offer.ExpiresUtcTicks <= now && !BountyCatalog.HasUnavailableOptionalContent(offer))
            {
                RecordMarketOutcome(offer, false);
            }
        }
        internal bool MarkMarketViewed(string merchant, long player, string contractId, long now)
        {
            var offer = FindAssignment(merchant, player);
            if (offer == null || offer.MarketViewed || offer.ContractId != contractId || offer.ExpiresUtcTicks <= now)
            {

                return false;
            }

            offer.MarketViewed = true;
            return true;
        }
    }
}
