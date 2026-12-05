using System;
using System.Linq;

namespace ValeriusYAMM
{
    public partial class EconomyState
    {
        public void RecordOwnedContribution(string merchant, long player, int tier, string prefab, int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            var existing = _contributions.Matches((merchant, tier, prefab)).FirstOrDefault(x => x.Player == player);
            if (existing == null)
            {
                _contributions.Add(new OwnedMerchantContribution { Merchant = merchant, Player = player, Tier = tier, Prefab = prefab, Amount = amount });
            }
            else
            {
                existing.Amount += amount;
            }
        }
        internal int AvailableContribution(MerchantState merchant, long player, string prefab, bool includeUnowned)
        {
            return AvailableContribution(merchant, player, prefab, includeUnowned, out _, out _);
        }

        private int AvailableContribution(MerchantState merchant, long player, string prefab, bool includeUnowned,
            out OwnedMerchantContribution owned, out Contribution stock)
        {
            owned = null;
            stock = null;
            if (merchant.Level >= Progression.MaximumTier || merchant.ConstructionEndsUtcTicks != 0L)
            {
                return 0;
            }

            stock = merchant.Contributions.FirstOrDefault(x => x.Prefab == prefab);
            if (stock == null)
            {
                return 0;
            }

            int allOwned = 0;
            foreach (var entry in _contributions.Matches((merchant.Id, merchant.Level, prefab)))
            {
                if (entry.Player == player)
                {
                    owned = entry;
                }

                if (includeUnowned)
                {
                    allOwned = checked(allOwned + entry.Amount);
                }
            }
            int personal = owned?.Amount ?? 0;
            return Math.Min(stock.Amount, personal + (includeUnowned ? Math.Max(0, stock.Amount - allOwned) : 0));
        }

        internal WithdrawalResult Withdraw(MerchantState merchant, long player, string prefab, int quantity, bool includeUnowned)
        {
            int available = AvailableContribution(merchant, player, prefab, includeUnowned, out var owned, out var stock);
            if (quantity <= 0 || quantity > available)
            {

                return default;
            }

            int unowned = includeUnowned ? Math.Max(0, available - (owned?.Amount ?? 0)) : 0;
            int refund = quantity - Math.Min(quantity, unowned);
            stock.Amount -= quantity;
            if (stock.Amount == 0)
            {
                merchant.Contributions.Remove(stock);
            }

            if (refund > 0)
            {
                owned.Amount -= refund;
                if (owned.Amount == 0)
                {
                    _contributions.Remove(owned);
                }
            }
            return new WithdrawalResult(refund);
        }
        public int Contributed(MerchantState merchant, string prefab)
        {
            return ContributionTotal(merchant, prefab);
        }

        internal static int ContributionTotal(MerchantState merchant, string prefab)
        {
            int total = 0;
            foreach (var entry in merchant.Contributions)
            {

                if (entry.Prefab == prefab)
                {
                    total = checked(total + entry.Amount);
                }
            }

            return total;
        }
        public void AddContribution(MerchantState merchant, string prefab, int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            Contribution entry = merchant.Contributions.FirstOrDefault(x => x.Prefab == prefab);
            if (entry == null)
            {
                merchant.Contributions.Add(new Contribution { Prefab = prefab, Amount = amount });
            }
            else
            {

                entry.Amount += amount;
            }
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
