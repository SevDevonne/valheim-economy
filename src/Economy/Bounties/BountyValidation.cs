using System;
using System.Linq;

namespace ValeriusEconomy
{
    internal enum TradeStatus
    {
        Incomplete, Settling, Waiting, Cooldown, MissingItem, MissingReward, Postage, Ready
    }

    internal readonly struct TradeCheck
    {
        internal readonly TradeStatus Status;
        internal readonly long RemainingCooldownTicks;
        internal readonly string Prefab;
        internal bool Ready => Status == TradeStatus.Ready;

        internal TradeCheck(TradeStatus status, long remainingCooldownTicks = 0, string prefab = null)
        {
            Status = status;
            RemainingCooldownTicks = remainingCooldownTicks;
            Prefab = prefab;
        }
    }
    internal static class BountyValidation
    {
        /// <summary>
        /// Checks that the deposited materials satisfy the confirmed bounty.
        /// </summary>
        internal static bool HasExactPayment(AssignedContract assignment, BountySpec contract, int[] amounts)
        {
            if (assignment == null || contract?.Items == null || amounts == null ||
                contract.Items.Length == 0 || amounts.Length != contract.Items.Length)
                return false;
            for (int i = 0; i < amounts.Length; i++)
            {
                var item = contract.Items[i];
                if (item == null || amounts[i] != Math.Max(0, item.Amount - assignment.Deposited(item.Prefab)))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Checks signed adjustments against the assignment and its material limits.
        /// </summary>
        internal static bool CanAdjustDeposit(AssignedContract assignment, BountySpec contract, int[] amounts, bool test)
        {
            if (assignment == null || contract?.Items == null || amounts == null ||
                amounts.Length != contract.Items.Length || !amounts.Any(amount => amount != 0))
                return false;
            if (contract.Items.Any(item => item == null) ||
                contract.Items.Select(item => item.Prefab).Distinct(StringComparer.Ordinal).Count() != contract.Items.Length)
                return false;
            for (int i = 0; i < amounts.Length; i++)
            {
                var item = contract.Items[i];
                if (amounts[i] < -TransferLimits.MaximumItemAmount || amounts[i] > TransferLimits.MaximumItemAmount ||
                    amounts[i] < -assignment.WithdrawableDeposit(item.Prefab, test) ||
                    amounts[i] > Math.Max(0, item.Amount - assignment.Deposited(item.Prefab)))
                    return false;
            }
            return true;
        }

    }
}
