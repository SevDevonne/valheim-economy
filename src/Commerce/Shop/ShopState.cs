using System.Collections.Generic;
using System;
using System.Linq;

namespace ValeriusYAMM
{
    public partial class EconomyState
    {
        private RecordIndex<(string Merchant, string Prefab), MerchantStockEntry> _stocks =
            new RecordIndex<(string Merchant, string Prefab), MerchantStockEntry>(entry => (entry.Merchant, entry.Prefab));
        public MerchantStockEntry[] MerchantStocks
        {
            get => _stocks.Export(entry => entry.Copy());
            set => _stocks = RecordIndex<(string Merchant, string Prefab), MerchantStockEntry>.Import(value,
                entry => (entry.Merchant, entry.Prefab), entry => entry.Copy());
        }
        public int PremiumOfferSerial
        {
            get; set;
        }

        public bool IsPremiumOffered(string merchant, string prefab) =>
            FindStock(merchant, prefab)?.PremiumOffered == true;
        private MerchantStockEntry FindStock(string merchant, string prefab) =>
            _stocks.Find((merchant, prefab));

        internal int StockCapacity(string merchant, string prefab, int baseCap)
        {
            var entry = FindStock(merchant, prefab);
            if (entry != null)
            {

                return BoundedCapacity(merchant, prefab, baseCap, entry);
            }

            return DynamicCapacity(merchant, prefab, baseCap);
        }

        private double StockMultiplierLimit(string merchant, string prefab) =>
            !MarketEnabled(merchant) ? 1d : MerchantBuyCatalog.Find(merchant, prefab)?.Premium == true
                ? MarketTuning.MaximumPremiumStockMultiplier : 4d;

        private int MaximumStockCapacity(string merchant, string prefab, int baseCap) => baseCap <= 0 ? 0 :
            PositiveInt(baseCap * MarketTuning.ShopStockFactor * StockMultiplierLimit(merchant, prefab));

        private int DynamicCapacity(string merchant, string prefab, int baseCap) => baseCap <= 0 ? 0 :
            PositiveInt(Math.Min(baseCap * MarketTuning.ShopStockFactor * AdaptiveShopScale(merchant, prefab), MaximumStockCapacity(merchant, prefab, baseCap)));

        private int BoundedCapacity(string merchant, string prefab, int baseCap, MerchantStockEntry entry) =>
            Math.Min(entry.Capacity > 0 ? entry.Capacity : Math.Max(0, baseCap), MaximumStockCapacity(merchant, prefab, baseCap));

        internal bool NormalizeStockLimits(bool resetMarketCapacity = false)
        {
            bool changed = false;
            foreach (var entry in _stocks.Records)
            {
                var listing = MerchantBuyCatalog.Find(entry.Merchant, entry.Prefab);
                if (listing == null)
                {
                    continue;
                }

                int capacity = BoundedCapacity(entry.Merchant, entry.Prefab, listing.BaseStock, entry);
                if (resetMarketCapacity)
                {
                    capacity = Math.Min(capacity, DynamicCapacity(entry.Merchant, entry.Prefab, listing.BaseStock));
                }

                int remaining = Math.Max(0, Math.Min(capacity, entry.Remaining));
                if (capacity != entry.Capacity || remaining != entry.Remaining)
                {
                    entry.Capacity = capacity;
                    entry.Remaining = remaining;
                    changed = true;
                }
            }
            return changed;
        }

        internal int AvailableStock(string merchant, string prefab, int cap)
        {
            var entry = FindStock(merchant, prefab);
            if (entry == null)
            {

                return DynamicCapacity(merchant, prefab, cap);
            }

            int limit = BoundedCapacity(merchant, prefab, cap, entry);
            return Math.Max(0, Math.Min(limit, entry.Remaining));
        }

        public int Stock(string merchant, string prefab, int cap)
        {
            var stock = FindStock(merchant, prefab);
            if (stock == null)
            {
                int capacity = DynamicCapacity(merchant, prefab, cap);
                stock = new MerchantStockEntry { Merchant = merchant, Prefab = prefab, Capacity = capacity, Remaining = capacity };
                _stocks.Add(stock);
            }
            int limit = BoundedCapacity(merchant, prefab, cap, stock);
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

        internal Action PurchaseCheckpoint(string merchant, string prefab)
        {
            MerchantStockEntry entry = FindStock(merchant, prefab);
            int remaining = entry?.Remaining ?? 0;
            Action restoreMarket = MarketSaleCheckpoint(prefab);
            return () =>
            {
                if (entry == null)
                {
                    _stocks.Remove((merchant, prefab));
                }
                else
                {
                    entry.Remaining = remaining;
                }

                restoreMarket();
            };
        }

        private MerchantStockEntry Restock(BuyListing listing)
        {
            int capacity = DynamicCapacity(listing.Merchant, listing.Prefab, listing.BaseStock);
            var entry = EnsureStock(listing.Merchant, listing.Prefab);
            entry.Capacity = capacity;
            entry.Remaining = capacity;
            return entry;
        }
        // Initializes premium offers without refilling ordinary stock.
        public bool EnsurePremiumOffers()
        {
            if (PremiumOfferSerial != 0)
            {

                return false;
            }

            RotatePremiumOffers();
            return true;
        }

        private static readonly int MinimumPremiumOffers = ShopTuning.MinimumPremiumOffers;
        private static readonly int MaximumPremiumOffers = ShopTuning.MaximumPremiumOffers;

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

        public void RefillBuyStock()
        {
            foreach (var item in MerchantBuyCatalog.All.Where(x => !x.Premium))
            {
                Restock(item);
            }

            RotatePremiumOffers();
        }
    }

    [Serializable]
    public class MerchantStockEntry
    {
        internal MerchantStockEntry Copy() => (MerchantStockEntry)MemberwiseClone();
        public string Merchant
        {
            get; set;
        }
        public string Prefab
        {
            get; set;
        }
        public int Remaining
        {
            get; set;
        }
        public int Capacity
        {
            get; set;
        }
        // Keep sold-out offers visible by saving selection separately from stock.
        public bool PremiumOffered
        {
            get; set;
        }
    }
}
