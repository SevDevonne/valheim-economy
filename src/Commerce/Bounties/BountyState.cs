using System.Collections.Generic;
using System.Linq;
using System;

namespace ValeriusYAMM
{
    public partial class EconomyState
    {
        private RecordIndex<(string Merchant, long Player), CompletedTrade> _completed =
            new RecordIndex<(string Merchant, long Player), CompletedTrade>(entry => (entry.Merchant, entry.Player));
        public CompletedTrade[] CompletedTrades
        {
            get => _completed.Export(entry => entry.Copy());
            set => _completed = RecordIndex<(string Merchant, long Player), CompletedTrade>.Import(value,
                entry => (entry.Merchant, entry.Player), entry => entry.Copy());
        }
        private RecordIndex<(string Merchant, long Player), AssignedContract> _assignments =
            new RecordIndex<(string Merchant, long Player), AssignedContract>(entry => (entry.Merchant, entry.Player));
        public AssignedContract[] AssignedContracts
        {
            get => _assignments.Export(entry => entry.Copy());
            set => _assignments = RecordIndex<(string Merchant, long Player), AssignedContract>.Import(value,
                entry => (entry.Merchant, entry.Player), entry => entry.Copy());
        }
        public long NextGlobalOfferRefreshUtcTicks
        {
            get; set;
        }
        public int ContractCooldownConfigMinutes { get; set; } = -1;

        private void NormalizeBounties()
        {
            _assignments.RemoveAll(x => string.IsNullOrEmpty(x.ContractId));
            _completed.RemoveAll(x => x.CompletedUtcTicks <= 0L);
        }

        internal void ConsumeGrandGuarantee(string merchant) => FindMerchant(merchant).GuaranteeNextGrandCommission = false;

        public long LastTradeUtcTicks(string merchant, long player) =>
            _completed.Find((merchant, player))?.CompletedUtcTicks ?? 0L;

        public long CooldownRemainingTicks(string merchant, long player, long nowUtcTicks, int minutes)
        {
            long last = LastTradeUtcTicks(merchant, player);
            return last <= 0L ? 0L : Math.Max(0L, last + TimeSpan.FromMinutes(Math.Max(0, minutes)).Ticks - nowUtcTicks);
        }

        public void RecordCompletedTrade(string merchant, long player, long nowUtcTicks)
        {
            _completed.Set(new CompletedTrade { Merchant = merchant, Player = player, CompletedUtcTicks = nowUtcTicks });
        }

        // Called on setting change and when loading a save whose recorded setting differs.
        public bool ResetCooldownsForConfig(int newMinutes)
        {
            newMinutes = Math.Max(0, newMinutes);
            if (ContractCooldownConfigMinutes == newMinutes)
            {

                return false;
            }

            _completed.Clear();
            ContractCooldownConfigMinutes = newMinutes;
            return true;
        }

        public AssignedContract Assigned(string merchant, long player)
        {
            return FindAssignment(merchant, player)?.Copy();
        }
        private AssignedContract FindAssignment(string merchant, long player) => _assignments.Find((merchant, player));

        // Returns an eligible assignment, keeping bounties with deposited materials.
        internal AssignedContract ActiveBounty(string merchant, long player, long now, int cooldownMinutes, bool testMode)
        {
            if (!testMode && CooldownRemainingTicks(merchant, player, now, cooldownMinutes) > 0)
            {

                return null;
            }

            AssignedContract assignment = FindAssignment(merchant, player);
            return assignment != null && (assignment.HasDeposits || assignment.ExpiresUtcTicks > now)
                ? assignment.Copy() : null;
        }

        internal void DropUnstarted() => _assignments.RemoveAll(x => !x.HasDeposits);

        internal void AddAssignment(AssignedContract assignment)
        {
            _assignments.Add(assignment.Copy());
        }
        public bool ExpireAssignments(long now)
        {
            return _assignments.RemoveAll(x =>
            {
                if (x.HasDeposits || x.ExpiresUtcTicks <= 0 || x.ExpiresUtcTicks > now)
                {

                    return false;
                }

                RecordExpiredOffer(x, now);
                return true;
            }) > 0;
        }
        public void ClearAssignment(string merchant, long player)
        {
            _assignments.Remove((merchant, player));
        }

        internal void SettleBounty(AssignedContract assignment, BountySpec payout,
            string playerName, bool test, long now)
        {
            if (!test)
            {
                RecordCompletedTrade(assignment.Merchant, assignment.Player, now);
                RecordMarketOutcome(assignment, true);
                RecordSettlement(assignment.Merchant, assignment.Player, playerName, payout.RewardCoins);
            }
            ClearAssignment(assignment.Merchant, assignment.Player);
        }

        internal int[] AdjustDeposit(AssignedContract snapshot, BountySpec contract, int[] amounts, string name, bool test)
        {
            AssignedContract assignment = FindAssignment(snapshot.Merchant, snapshot.Player);
            if (assignment == null || assignment.ContractId != snapshot.ContractId || assignment.AssignedUtcTicks != snapshot.AssignedUtcTicks)
            {

                throw new System.InvalidOperationException("Invalid bounty withdrawal.");
            }

            string merchant = assignment.Merchant;
            long player = assignment.Player;
            var refunds = new int[amounts.Length];
            var leader = test ? null : GetLeader(merchant, player, name);
            for (int i = 0; i < amounts.Length; i++)
            {
                string prefab = contract.Items[i].Prefab;
                if (amounts[i] > 0)
                {
                    assignment.RecordDeposit(prefab, amounts[i], refundable: !test, test: test);
                    leader?.RecordTradedCommodity(prefab, amounts[i]);
                }
                else if (amounts[i] < 0)
                {
                    refunds[i] = assignment.WithdrawDeposit(prefab, -amounts[i], test);
                    if (refunds[i] > 0)
                    {

                        (leader ?? GetLeader(merchant, player, name)).RemoveTradedCommodity(prefab, refunds[i]);
                    }
                }
            }
            return refunds;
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
            copy.Deposits = StateRecords.CopyList(Deposits, entry => entry.Copy());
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
        // Freeze rewards so config changes cannot alter an open offer.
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
            int total = 0;
            foreach (var entry in Deposits)
            {

                if (entry.Prefab == prefab)
                {
                    total = checked(total + entry.Amount);
                }
            }

            return total;
        }
        public void RecordDeposit(string prefab, int amount, bool refundable = false, bool test = false)
        {
            if (amount <= 0)
            {
                return;
            }

            var existing = Deposits.FirstOrDefault(x => x.Prefab == prefab);
            if (existing == null)
            {
                existing = new ContractDeposit { Prefab = prefab };
                Deposits.Add(existing);
            }
            existing.Amount += amount;
            if (refundable)
            {
                existing.RefundableAmount += amount;
            }
            else if (test)
            {
                existing.TestAmount += amount;
            }
        }
        // Old deposits may settle contracts but are not refundable as physical inventory.
        public int WithdrawableDeposit(string prefab, bool test)
        {
            int total = 0;
            foreach (var entry in Deposits)
            {
                if (entry.Prefab != prefab)
                {
                    continue;
                }

                int refundable = Math.Max(0, entry.RefundableAmount) + (test ? Math.Max(0, entry.TestAmount) : 0);
                total = checked(total + Math.Min(Math.Max(0, entry.Amount), refundable));
            }
            return total;
        }
        public int WithdrawDeposit(string prefab, int amount, bool test)
        {
            if (amount <= 0 || amount > WithdrawableDeposit(prefab, test))
            {

                throw new System.InvalidOperationException("Invalid bounty withdrawal.");
            }

            int left = amount, refund = 0;
            foreach (var entry in Deposits.Where(x => x.Prefab == prefab))
            {
                if (left == 0)
                {
                    break;
                }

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
            Deposits.RemoveAll(x => x.Amount <= 0);
            return refund;
        }
        public bool HasDeposits => Deposits.Any(x => x.Amount > 0);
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
}
