using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    public partial class EconomyState
    {
        public int OwnedAmount(string merchant, long player, int tier, string prefab)
        {
            int total = 0;
            foreach (var entry in _contributions.Matches((merchant, tier, prefab)))
                if (entry.Player == player)
                    total = checked(total + entry.Amount);
            return total;
        }
        public void RecordOwnedContribution(string merchant, long player, int tier, string prefab, int amount)
        {
            if (amount <= 0)
                return;
            var existing = _contributions.Matches((merchant, tier, prefab)).FirstOrDefault(x => x.Player == player);
            if (existing == null)
                _contributions.Add(new OwnedMerchantContribution { Merchant = merchant, Player = player, Tier = tier, Prefab = prefab, Amount = amount });
            else
                existing.Amount += amount;
        }
        public bool WithdrawOwnedContribution(MerchantState merchant, long player, int tier, string prefab, int amount)
        {
            merchant = FindMerchant(merchant.Id);
            if (amount <= 0 || merchant.Level != tier || merchant.ConstructionEndsUtcTicks != 0L ||
                OwnedAmount(merchant.Id, player, tier, prefab) < amount || ContributionTotal(merchant, prefab) < amount)
                return false;
            var stock = merchant.Contributions.First(x => x != null && x.Prefab == prefab && x.Amount >= amount);
            var owned = _contributions.Matches((merchant.Id, tier, prefab)).First(x => x.Player == player && x.Amount >= amount);
            stock.Amount -= amount;
            owned.Amount -= amount;
            merchant.Contributions.RemoveAll(x => x == null || x.Amount <= 0);
            _contributions.RemoveAll(x => x == null || x.Amount <= 0);
            return true;
        }
        public int WithdrawableAmount(MerchantState merchant, long player, string prefab, bool includeUnowned)
        {
            return AvailableContribution(FindMerchant(merchant.Id), player, prefab, includeUnowned);
        }

        private int AvailableContribution(MerchantState merchant, long player, string prefab, bool includeUnowned)
        {
            if (merchant.Level >= Progression.MaximumTier || merchant.ConstructionEndsUtcTicks != 0L)
                return 0;
            int pooled = ContributionTotal(merchant, prefab);
            int owned = OwnedAmount(merchant.Id, player, merchant.Level, prefab);
            if (!includeUnowned)
                return Math.Min(pooled, owned);
            int allOwned = _contributions.Matches((merchant.Id, merchant.Level, prefab)).Sum(x => x.Amount);
            return Math.Min(pooled, owned + Math.Max(0, pooled - allOwned));
        }
        public bool WithdrawContribution(MerchantState merchant, long player, string prefab, int amount,
            bool includeUnowned, out int refundable)
        {
            var result = Withdraw(merchant, player, prefab, amount, includeUnowned);
            refundable = result.RefundQuantity;
            return result.Success;
        }

        internal WithdrawalResult Withdraw(MerchantState merchant, long player, string prefab, int quantity, bool includeUnowned)
        {
            merchant = FindMerchant(merchant.Id);
            int available = AvailableContribution(merchant, player, prefab, includeUnowned);
            if (quantity <= 0 || quantity > available)
                return default;
            int owned = OwnedAmount(merchant.Id, player, merchant.Level, prefab);
            int unowned = includeUnowned ? Math.Max(0, available - owned) : 0;
            int discard = Math.Min(quantity, unowned);
            int refund = quantity - discard;
            if (refund > 0 && !WithdrawOwnedContribution(merchant, player, merchant.Level, prefab, refund))
                return default;
            if (discard > 0)
            {
                var stock = merchant.Contributions.First(x => x != null && x.Prefab == prefab);
                stock.Amount -= discard;
                merchant.Contributions.RemoveAll(x => x == null || x.Amount <= 0);
            }
            return new WithdrawalResult(refund);
        }
        public int Contributed(MerchantState merchant, string prefab)
        {
            return ContributionTotal(FindMerchant(merchant.Id), prefab);
        }

        private static int ContributionTotal(MerchantState merchant, string prefab)
        {
            if (merchant.Contributions == null)
                return 0;
            int total = 0;
            foreach (var entry in merchant.Contributions)
                if (entry != null && entry.Prefab == prefab)
                    total = checked(total + entry.Amount);
            return total;
        }
        public void AddContribution(MerchantState merchant, string prefab, int amount)
        {
            merchant = FindMerchant(merchant.Id);
            if (amount <= 0)
                return;
            if (merchant.Contributions == null)
                merchant.Contributions = new List<Contribution>();
            Contribution entry = merchant.Contributions.FirstOrDefault(x => x != null && x.Prefab == prefab);
            if (entry == null)
                merchant.Contributions.Add(new Contribution { Prefab = prefab, Amount = amount });
            else
                entry.Amount += amount;
        }
    }

    internal readonly struct WithdrawalResult
    {
        internal bool Success
        {
            get;
        }
        internal int RefundQuantity
        {
            get;
        }

        internal WithdrawalResult(int quantity)
        {
            Success = true;
            RefundQuantity = quantity;
        }
    }
}
