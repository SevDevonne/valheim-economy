using System;

namespace ValeriusEconomy
{
    public partial class EconomyState
    {
        // Legacy rotation-based records have CompletedUtcTicks = 0 and impose no cooldown.
        public long LastTradeUtcTicks(string merchant, long player)
        {
            long latest = long.MinValue;
            bool found = false;
            foreach (var entry in _completed.Matches((merchant, player)))
            {
                latest = Math.Max(latest, entry.CompletedUtcTicks);
                found = true;
            }
            return found ? latest : 0L;
        }

        /// <summary>
        /// Returns the remaining per-player, per-merchant cooldown in UTC ticks.
        /// </summary>
        public long CooldownRemainingTicks(string merchant, long player, long nowUtcTicks, int minutes)
        {
            long last = LastTradeUtcTicks(merchant, player);
            return last <= 0L ? 0L : Math.Max(0L, last + TimeSpan.FromMinutes(Math.Max(0, minutes)).Ticks - nowUtcTicks);
        }

        public void RecordCompletedTrade(string merchant, long player, long nowUtcTicks)
        {
            _assignments.RemoveAll(x => x == null || string.IsNullOrEmpty(x.ContractId));
            _completed.RemoveAll(x => x != null && x.Merchant == merchant && x.Player == player);
            _completed.Add(new CompletedTrade { Merchant = merchant, Player = player, CompletedUtcTicks = nowUtcTicks });
        }

        // Called on setting change and when loading a save whose recorded setting differs.
        public bool ResetCooldownsForConfig(int newMinutes)
        {
            newMinutes = Math.Max(0, newMinutes);
            if (ContractCooldownConfigMinutes == newMinutes)
                return false;
            _completed.Clear();
            ContractCooldownConfigMinutes = newMinutes;
            return true;
        }

        /// <summary>
        /// Returns a detached assignment for the specified player and merchant.
        /// </summary>
        public AssignedContract Assigned(string merchant, long player)
        {
            return FindAssignment(merchant, player)?.Copy();
        }
        private AssignedContract FindAssignment(string merchant, long player) => _assignments.Find((merchant, player));

        /// <summary>
        /// Returns an eligible assignment, retaining bounties with deposited materials.
        /// </summary>
        internal AssignedContract ActiveBounty(string merchant, long player, long now, int cooldownMinutes, bool testMode)
        {
            if (!testMode && CooldownRemainingTicks(merchant, player, now, cooldownMinutes) > 0)
                return null;
            AssignedContract assignment = FindAssignment(merchant, player);
            return assignment != null && (assignment.HasDeposits || assignment.ExpiresUtcTicks > now)
                ? assignment.Copy() : null;
        }

        internal void DropUnstarted() => _assignments.RemoveAll(x => x == null || !x.HasDeposits);

        internal void AddAssignment(AssignedContract assignment)
        {
            _assignments.Add(assignment.Copy());
        }
        /// <summary>
        /// Removes expired, unstarted bounties and records their market outcomes.
        /// </summary>
        public bool ExpireAssignments(long now)
        {
            return _assignments.RemoveAll(x =>
            {
                if (x == null)
                    return true;
                if (x.HasDeposits || x.ExpiresUtcTicks <= 0 || x.ExpiresUtcTicks > now)
                    return false;
                RecordExpiredOffer(x, now);
                return true;
            }) > 0;
        }
        public void ClearAssignment(string merchant, long player)
        {
            _assignments.RemoveAll(x => x != null && x.Merchant == merchant && x.Player == player);
        }

        /// <summary>
        /// Clears the assignment and records real settlement statistics when not testing.
        /// </summary>
        internal void SettleBounty(AssignedContract assignment, BountySpec payout,
            string playerName, bool test, long now)
        {
            if (!test)
            {
                RecordCompletedTrade(assignment.Merchant, assignment.Player, now);
                RecordMarketOutcome(assignment, true, now);
                RecordSettlement(assignment.Merchant, assignment.Player, playerName, payout.RewardCoins);
            }
            ClearAssignment(assignment.Merchant, assignment.Player);
        }

        /// <summary>
        /// Applies signed material adjustments and returns the refundable quantities.
        /// </summary>
        internal int[] AdjustDeposit(AssignedContract snapshot, BountySpec contract, int[] amounts, string name, bool test)
        {
            AssignedContract assignment = FindAssignment(snapshot.Merchant, snapshot.Player);
            if (assignment == null || assignment.ContractId != snapshot.ContractId || assignment.AssignedUtcTicks != snapshot.AssignedUtcTicks)
                throw Errors.Operation(Failure.InvalidBountyWithdrawal);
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
                        GetLeader(merchant, player, name).RemoveTradedCommodity(prefab, refunds[i]);
                }
            }
            return refunds;
        }
    }
}
