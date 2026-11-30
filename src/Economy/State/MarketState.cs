using System;
using System.Linq;

namespace ValeriusEconomy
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
        public int Streak
        {
            get; set;
        }
        public long LastOutcomeUtcTicks
        {
            get; set;
        }
        public long UpdatedUtcTicks
        {
            get; set;
        }
    }

    public partial class EconomyState
    {
        private static readonly double MinimumElasticity = Tuning.Market.MinimumElasticity;
        private static readonly double ReferenceLog = Math.Log(Tuning.Market.ReferenceValue);
        private static readonly double InitialLowValue = Tuning.Market.InitialLowValue;
        private static readonly double InitialStep = Tuning.Market.InitialStep;
        private static readonly double StreakStep = Tuning.Market.StreakStep;
        private static readonly double RecoveryHours = Tuning.Market.RecoveryHours;
        private static readonly double InflationStep = Tuning.Market.InflationStep;
        private static readonly double InflationActivity = Tuning.Market.InflationActivity;

        private RecordIndex<string, CommodityMarketEntry> _market =
            new RecordIndex<string, CommodityMarketEntry>(entry => entry.Prefab, StringComparer.OrdinalIgnoreCase);
        public CommodityMarketEntry[] CommodityMarket
        {
            get => _market.Export(entry => entry.Copy());
            set => _market = RecordIndex<string, CommodityMarketEntry>.Import(value,
                entry => entry.Prefab, entry => entry.Copy(), StringComparer.OrdinalIgnoreCase);
        }
        public double InflationLog
        {
            get; set;
        }
        public double IntervalCoinsEarned
        {
            get; set;
        }
        public double IntervalCoinsSpent
        {
            get; set;
        }

        private CommodityMarketEntry MarketEntry(string prefab) => _market.Find(prefab);

        internal static double Elasticity(int baseValue) => MinimumElasticity + (1 - MinimumElasticity) *
            Math.Log(Math.Max(1, baseValue)) / ReferenceLog;

        private static double Factor(double logarithm) => Math.Exp(Math.Max(-700, Math.Min(700, logarithm)));

        internal double MarketFactor(string prefab) => Factor(MarketEntry(prefab)?.LogMultiplier ?? 0);

        internal double MarketValue(string prefab, int baseValue) =>
            (baseValue == 1 ? InitialLowValue : baseValue) * MarketFactor(prefab);

        internal static int PositiveInt(double value, int maximum = int.MaxValue) =>
            (int)Math.Max(1, Math.Min(maximum, Math.Round(value, MidpointRounding.AwayFromZero)));

        internal double ShopFactor(string prefab, int level) =>
            Factor((MarketEntry(prefab)?.LogMultiplier ?? 0) + (Tuning.Progression.HasThrivingEconomy(level) ? InflationLog : 0));

        private static void Recover(CommodityMarketEntry entry, long now)
        {
            if (entry.UpdatedUtcTicks <= 0)
                entry.UpdatedUtcTicks = now;
            if (now <= entry.UpdatedUtcTicks)
                return;
            double elapsed = TimeSpan.FromTicks(now - entry.UpdatedUtcTicks).TotalHours;
            entry.LogMultiplier *= Math.Pow(0.5, elapsed / RecoveryHours);
            if (entry.LastOutcomeUtcTicks > 0 && now - entry.LastOutcomeUtcTicks >= TimeSpan.FromHours(RecoveryHours).Ticks)
                entry.Streak = 0;
            entry.UpdatedUtcTicks = now;
        }

        internal void RecordMarketOutcome(AssignedContract assignment, bool success, long now)
        {
            var contract = BountyCatalog.FromAssignment(assignment);
            if (contract?.Items == null)
                return;
            foreach (string prefab in contract.Items.Select(x => x.Prefab).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                int value = BountyCatalog.BaseUnitValue(prefab);
                if (value <= 0)
                    continue;
                var entry = MarketEntry(prefab);
                if (entry == null)
                {
                    entry = new CommodityMarketEntry { Prefab = prefab, UpdatedUtcTicks = now };
                    _market.Add(entry);
                }
                Recover(entry, now);
                int direction = success ? -1 : 1;
                int previous = Math.Sign(entry.Streak) == direction ? Math.Abs(entry.Streak) : 0;
                int streak = previous == int.MaxValue ? previous : previous + 1;
                entry.Streak = direction * streak;
                entry.LogMultiplier += direction * Elasticity(value) * (InitialStep + StreakStep * (streak - 1d));
                entry.LastOutcomeUtcTicks = now;
            }
            if (success)
                IntervalCoinsEarned += Math.Max(0, contract.RewardCoins);
        }

        internal void RecordCoinSpend(int amount)
        {
            if (amount > 0)
                IntervalCoinsSpent += amount;
        }

        private void RecordUpgradeSpend(MerchantState merchant, bool test = false)
        {
            // Admin test upgrades must not change the market.
            if (test)
                return;
            foreach (var entry in _contributions.Matches((merchant.Id, merchant.Level, Prefabs.Coins)))
                RecordCoinSpend(entry.Amount);
        }

        internal void RefreshMarket(long now)
        {
            foreach (var entry in _market.Records)
                Recover(entry, now);
            if (_merchants.Any(x => x != null && Tuning.Progression.HasThrivingEconomy(x.Level)))
                InflationLog += InflationStep * (IntervalCoinsEarned - IntervalCoinsSpent) /
                    (InflationActivity + IntervalCoinsEarned + IntervalCoinsSpent);
            IntervalCoinsEarned = IntervalCoinsSpent = 0;
        }

        internal void NormalizeMarket()
        {
            _market.RemoveAll(x => x == null || string.IsNullOrEmpty(x.Prefab) ||
                double.IsNaN(x.LogMultiplier) || double.IsInfinity(x.LogMultiplier) || x.Streak == int.MinValue);
            if (double.IsNaN(InflationLog) || double.IsInfinity(InflationLog))
                InflationLog = 0;
            if (double.IsNaN(IntervalCoinsEarned) || double.IsInfinity(IntervalCoinsEarned) || IntervalCoinsEarned < 0)
                IntervalCoinsEarned = 0;
            if (double.IsNaN(IntervalCoinsSpent) || double.IsInfinity(IntervalCoinsSpent) || IntervalCoinsSpent < 0)
                IntervalCoinsSpent = 0;
        }

        internal void RecordExpiredOffer(AssignedContract offer, long now)
        {
            if (offer != null && offer.MarketViewed && !offer.HasDeposits && offer.ExpiresUtcTicks > 0 && offer.ExpiresUtcTicks <= now &&
                !BountyCatalog.HasUnavailableOptionalContent(offer))
                RecordMarketOutcome(offer, false, now);
        }

        internal bool MarkMarketViewed(string merchant, long player, string contractId, long now)
        {
            var offer = FindAssignment(merchant, player);
            if (offer == null || offer.MarketViewed || offer.ContractId != contractId || offer.ExpiresUtcTicks <= now)
                return false;
            offer.MarketViewed = true;
            return true;
        }
    }
}
