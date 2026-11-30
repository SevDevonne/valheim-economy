using System;
using System.Linq;

namespace ValeriusEconomy
{
    public partial class EconomyState
    {
        public bool IsPremiumOffered(string merchant, string prefab) =>
            _stocks.Matches((merchant, prefab)).Any(entry => entry.PremiumOffered);
        private MerchantStockEntry FindStock(string merchant, string prefab) =>
            _stocks.Find((merchant, prefab));

        internal int StockCapacity(string merchant, string prefab, int baseCap)
        {
            var entry = FindStock(merchant, prefab);
            if (entry != null)
                return entry.Capacity > 0 ? entry.Capacity : Math.Max(0, baseCap);
            return DynamicCapacity(prefab, baseCap);
        }

        private int DynamicCapacity(string prefab, int baseCap) => baseCap <= 0 ? 0 :
            PositiveInt(baseCap / MarketFactor(prefab));

        /// <summary>
        /// Reads available stock without creating a stock record.
        /// </summary>
        internal int AvailableStock(string merchant, string prefab, int cap)
        {
            var entry = FindStock(merchant, prefab);
            if (entry == null)
                return DynamicCapacity(prefab, cap);
            int limit = entry.Capacity > 0 ? entry.Capacity : Math.Max(0, cap);
            return Math.Max(0, Math.Min(limit, entry.Remaining));
        }

        /// <summary>
        /// Creates missing stock records and clamps existing quantities to capacity.
        /// </summary>
        public int Stock(string merchant, string prefab, int cap)
        {
            var stock = FindStock(merchant, prefab);
            if (stock == null)
            {
                int capacity = DynamicCapacity(prefab, cap);
                stock = new MerchantStockEntry { Merchant = merchant, Prefab = prefab, Capacity = capacity, Remaining = capacity };
                _stocks.Add(stock);
            }
            int limit = stock.Capacity > 0 ? stock.Capacity : Math.Max(0, cap);
            stock.Remaining = Math.Max(0, Math.Min(limit, stock.Remaining));
            return stock.Remaining;
        }

        public void SetStock(string merchant, string prefab, int amount) =>
            EnsureStock(merchant, prefab).Remaining = Math.Max(0, amount);

        internal void AddStock(MerchantStockEntry entry) => _stocks.Add(entry.Copy());

        private MerchantStockEntry EnsureStock(string merchant, string prefab)
        {
            var entry = FindStock(merchant, prefab);
            if (entry == null)
            {
                entry = new MerchantStockEntry { Merchant = merchant, Prefab = prefab };
                _stocks.Add(entry);
            }
            return entry;
        }

        // Direct purchases only change one stock record and interval spending.
        /// <summary>
        /// Captures one stock record and interval spending for purchase rollback.
        /// </summary>
        internal Action PurchaseCheckpoint(string merchant, string prefab)
        {
            MerchantStockEntry entry = FindStock(merchant, prefab);
            int remaining = entry?.Remaining ?? 0;
            double spent = IntervalCoinsSpent;
            return () =>
            {
                if (entry == null)
                    _stocks.RemoveAll(record => record != null && record.Merchant == merchant && record.Prefab == prefab);
                else
                    entry.Remaining = remaining;
                IntervalCoinsSpent = spent;
            };
        }

        private MerchantStockEntry Restock(BuyListing listing)
        {
            int capacity = DynamicCapacity(listing.Prefab, listing.BaseStock);
            var entry = EnsureStock(listing.Merchant, listing.Prefab);
            entry.Capacity = capacity;
            entry.Remaining = capacity;
            return entry;
        }
        // Called once when an older world save first acquires premium stock. Never refills existing normal listings in the middle of a rotation.
        /// <summary>
        /// Initializes premium offers for older saves without refilling ordinary stock.
        /// </summary>
        public bool EnsurePremiumOffers()
        {
            if (PremiumOfferSerial != 0)
                return false;
            RotatePremiumOffers();
            return true;
        }

        private static readonly int MinimumPremiumOffers = Tuning.Shop.MinimumPremiumOffers;
        private static readonly int MaximumPremiumOffers = Tuning.Shop.MaximumPremiumOffers;

        private void RotatePremiumOffers()
        {
            var premium = MerchantBuyCatalog.All.Where(x => x.Premium).ToArray();
            foreach (var listing in premium)
            {
                var entry = EnsureStock(listing.Merchant, listing.Prefab);
                entry.Remaining = 0;
                entry.PremiumOffered = false;
            }
            var random = new Random(Guid.NewGuid().GetHashCode());
            foreach (var group in premium.GroupBy(x => x.Merchant))
            {
                int tier = Tier(group.Key);
                var candidates = group.Where(x => x.UnlockTier <= tier && x.BaseStock > 0 &&
                    (ObjectDB.instance == null || MerchantBuyCatalog.IsRegistered(x)))
                    .ToList();
                int offers = Math.Min(candidates.Count, random.Next(MinimumPremiumOffers, MaximumPremiumOffers + 1));
                for (int i = 0; i < offers; i++)
                {
                    int selected = random.Next(candidates.Count);
                    var listing = candidates[selected];
                    candidates[selected] = candidates[candidates.Count - 1];
                    candidates.RemoveAt(candidates.Count - 1);
                    Restock(listing).PremiumOffered = true;
                }
            }
            PremiumOfferSerial = PremiumOfferSerial == int.MaxValue ? 1 : PremiumOfferSerial + 1;
        }

        /// <summary>
        /// Refills ordinary listings and rotates the premium selection.
        /// </summary>
        public void RefillBuyStock()
        {
            foreach (var item in MerchantBuyCatalog.All.Where(x => !x.Premium))
                Restock(item);
            RotatePremiumOffers();
        }
    }
}
