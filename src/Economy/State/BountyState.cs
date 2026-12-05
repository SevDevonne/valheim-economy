using System;

namespace ValeriusYAMM
{
    public partial class EconomyState
    {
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
}
