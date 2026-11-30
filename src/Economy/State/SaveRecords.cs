using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    [Serializable]
    public class MerchantState
    {
        internal MerchantState Copy()
        {
            var copy = (MerchantState)MemberwiseClone();
            copy.Contributions = Contributions?.Select(entry => entry?.Copy()).ToList();
            return copy;
        }

        public string Id
        {
            get; set;
        }
        public int Level { get; set; } = 1;
        public long ConstructionEndsUtcTicks
        {
            get; set;
        }
        public long ConstructionStartedUtcTicks
        {
            get; set;
        }
        public int ConstructionTargetLevel
        {
            get; set;
        }
        public bool GuaranteeNextGrandCommission
        {
            get; set;
        }
        public List<Contribution> Contributions { get; set; } = new List<Contribution>();
    }
    [Serializable]
    public class Contribution
    {
        internal Contribution Copy() => (Contribution)MemberwiseClone();
        public string Prefab
        {
            get; set;
        }
        public int Amount
        {
            get; set;
        }
    }
    [Serializable]
    public class OwnedMerchantContribution
    {
        internal OwnedMerchantContribution Copy() => (OwnedMerchantContribution)MemberwiseClone();
        public string Merchant
        {
            get; set;
        }
        public string Prefab
        {
            get; set;
        }
        public long Player
        {
            get; set;
        }
        public int Tier
        {
            get; set;
        }
        public int Amount
        {
            get; set;
        }
    }
    [Serializable]
    public class CompletedTrade
    {
        internal CompletedTrade Copy() => (CompletedTrade)MemberwiseClone();
        public string Merchant
        {
            get; set;
        }
        public long Player
        {
            get; set;
        }
        public long Rotation
        {
            get; set;
        } // Legacy save compatibility.
        public long CompletedUtcTicks
        {
            get; set;
        }
    }
    [Serializable]
    public class AssignedContract
    {
        internal AssignedContract Copy()
        {
            var copy = (AssignedContract)MemberwiseClone();
            copy.Deposits = Deposits?.Select(entry => entry?.Copy()).ToList();
            return copy;
        }
        public string Merchant
        {
            get; set;
        }
        public long Player
        {
            get; set;
        }
        public string ContractId
        {
            get; set;
        }
        public string RequirementsSnapshot
        {
            get; set;
        }
        public int RewardSnapshot
        {
            get; set;
        }
        public bool Grand
        {
            get; set;
        }
        public int Tier
        {
            get; set;
        }
        public long AssignedUtcTicks
        {
            get; set;
        }
        public long ExpiresUtcTicks
        {
            get; set;
        }
        public string PreferredPrefab
        {
            get; set;
        }
        // Frozen reward payload: changes to configuration cannot silently change an open offer.
        public string ItemRewardsSnapshot
        {
            get; set;
        }
        public string CommodityValuesSnapshot
        {
            get; set;
        }
        public bool MarketViewed
        {
            get; set;
        }
        // Deposits are private to this player's assigned contract, not communal.
        public List<ContractDeposit> Deposits { get; set; } = new List<ContractDeposit>();
        public int Deposited(string prefab)
        {
            if (Deposits == null)
                return 0;
            int total = 0;
            foreach (var entry in Deposits)
                if (entry != null && entry.Prefab == prefab)
                    total = checked(total + entry.Amount);
            return total;
        }
        public void RecordDeposit(string prefab, int amount, bool refundable = false, bool test = false)
        {
            if (amount <= 0)
                return;
            if (Deposits == null)
                Deposits = new List<ContractDeposit>();
            var existing = Deposits.FirstOrDefault(x => x != null && x.Prefab == prefab);
            if (existing == null)
            {
                existing = new ContractDeposit { Prefab = prefab };
                Deposits.Add(existing);
            }
            existing.Amount += amount;
            if (refundable)
                existing.RefundableAmount += amount;
            else if (test)
                existing.TestAmount += amount;
        }
        // Legacy deposits may settle contracts but are not refundable as physical inventory.
        public int WithdrawableDeposit(string prefab, bool test)
        {
            if (Deposits == null)
                return 0;
            int total = 0;
            foreach (var entry in Deposits)
            {
                if (entry == null || entry.Prefab != prefab)
                    continue;
                int refundable = Math.Max(0, entry.RefundableAmount) + (test ? Math.Max(0, entry.TestAmount) : 0);
                total = checked(total + Math.Min(Math.Max(0, entry.Amount), refundable));
            }
            return total;
        }
        public int WithdrawDeposit(string prefab, int amount, bool test)
        {
            if (amount <= 0 || amount > WithdrawableDeposit(prefab, test))
                throw Errors.Operation(Failure.InvalidBountyWithdrawal);
            int left = amount, refund = 0;
            foreach (var entry in Deposits.Where(x => x != null && x.Prefab == prefab))
            {
                if (left == 0)
                    break;
                int discard = test ? Math.Min(left, Math.Min(Math.Max(0, entry.Amount), Math.Max(0, entry.TestAmount))) : 0;
                entry.TestAmount -= discard;
                entry.Amount -= discard;
                left -= discard;
                int paid = Math.Min(left, Math.Min(Math.Max(0, entry.Amount), Math.Max(0, entry.RefundableAmount)));
                entry.RefundableAmount -= paid;
                entry.Amount -= paid;
                left -= paid;
                refund += paid;
            }
            Deposits.RemoveAll(x => x == null || x.Amount <= 0);
            return refund;
        }
        public bool HasDeposits => Deposits != null && Deposits.Any(x => x != null && x.Amount > 0);
    }
    [Serializable]
    public class ContractDeposit
    {
        internal ContractDeposit Copy() => (ContractDeposit)MemberwiseClone();
        public string Prefab
        {
            get; set;
        }
        public int Amount
        {
            get; set;
        }
        public int RefundableAmount
        {
            get; set;
        }
        public int TestAmount
        {
            get; set;
        }
    }
    [Serializable]
    public class TradedCommodityCounter
    {
        internal TradedCommodityCounter Copy() => (TradedCommodityCounter)MemberwiseClone();
        public string Prefab
        {
            get; set;
        }
        public long Amount
        {
            get; set;
        }
    }
    [Serializable]
    public class MerchantLeaderboardEntry
    {
        internal MerchantLeaderboardEntry Copy()
        {
            var copy = (MerchantLeaderboardEntry)MemberwiseClone();
            copy.TradedCommodities = TradedCommodities?.Select(entry => entry?.Copy()).ToList();
            return copy;
        }
        public string Merchant
        {
            get; set;
        }
        public long Player
        {
            get; set;
        }
        public string PlayerName
        {
            get; set;
        }
        public long CoinsEarned
        {
            get; set;
        }
        public int Trades
        {
            get; set;
        }
        public int UpgradesStarted
        {
            get; set;
        }
        public long TradedItems
        {
            get; set;
        }
        public List<TradedCommodityCounter> TradedCommodities { get; set; } = new List<TradedCommodityCounter>();
        public long TradedCommodityAmount(string prefab)
        {
            if (TradedCommodities == null)
                return 0L;
            long total = 0L;
            foreach (var entry in TradedCommodities)
                if (entry != null && entry.Prefab == prefab)
                    total = checked(total + entry.Amount);
            return total;
        }
        public void RecordTradedCommodity(string prefab, int amount)
        {
            if (amount <= 0 || string.IsNullOrEmpty(prefab))
                return;
            if (TradedCommodities == null)
                TradedCommodities = new List<TradedCommodityCounter>();
            var item = TradedCommodities.FirstOrDefault(x => x != null && x.Prefab == prefab);
            if (item == null)
            {
                item = new TradedCommodityCounter { Prefab = prefab };
                TradedCommodities.Add(item);
            }
            item.Amount += amount;
            TradedItems += amount;
        }
        public void RemoveTradedCommodity(string prefab, int amount)
        {
            if (amount <= 0 || TradedCommodities == null)
                return;
            long removed = 0;
            foreach (var item in TradedCommodities.Where(x => x != null && x.Prefab == prefab))
            {
                long n = Math.Min(Math.Max(0L, item.Amount), amount - removed);
                item.Amount -= n;
                removed += n;
                if (removed >= amount)
                    break;
            }
            TradedItems = Math.Max(0L, TradedItems - removed);
            TradedCommodities.RemoveAll(x => x == null || x.Amount <= 0);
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
        // Persist selection independently of remaining stock (sold-out offers remain visible).
        public bool PremiumOffered
        {
            get; set;
        }
    }
}
