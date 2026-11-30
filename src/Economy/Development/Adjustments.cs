using System;
using System.Linq;

namespace ValeriusEconomy
{
    internal static class UpgradeContributions
    {
        /// <summary>
        /// Checks upgrade material adjustments against current development and ownership.
        /// </summary>
        internal static bool Validate(EconomyState state, MerchantState merchant, long player, int tier,
            string[] names, int[] amounts, bool test)
        {
            if (merchant == null || merchant.Level != tier || tier < 1 || tier >= Progression.MaximumTier ||
                merchant.ConstructionEndsUtcTicks != 0L || names == null || amounts == null ||
                names.Length != amounts.Length || names.Length == 0 || names.Length > TransferLimits.MaximumItemTypes ||
                !amounts.Any(n => n != 0))
                return false;
            var expected = MerchantUpgradeCatalog.AdjustmentItems(state, merchant.Id, player, tier, test);
            if (!names.SequenceEqual(expected.Select(x => x.Prefab)))
                return false;
            for (int i = 0; i < names.Length; i++)
            {
                int n = amounts[i];
                if (n < -TransferLimits.MaximumItemAmount || n > TransferLimits.MaximumItemAmount)
                    return false;
                if (n > MerchantUpgradeCatalog.RemainingAmount(state, merchant, names[i]) ||
                    n < -state.WithdrawableAmount(merchant, player, names[i], test))
                    return false;
            }
            return true;
        }

        internal static bool ValidateWithdrawal(EconomyState state, MerchantState merchant, long player, int tier,
            string[] names, int[] amounts, bool test)
        {
            if (merchant.Level != tier || tier < 1 || tier >= Progression.MaximumTier ||
                merchant.ConstructionEndsUtcTicks != 0 || names.Length != amounts.Length ||
                !amounts.Any(amount => amount < 0))
                return false;
            var expected = MerchantUpgradeCatalog.WithdrawalItems(state, merchant.Id, player, tier, test);
            if (!names.SequenceEqual(expected.Select(item => item.Prefab)))
                return false;
            for (int i = 0; i < names.Length; i++)
                if (amounts[i] > 0 || -(long)amounts[i] > state.WithdrawableAmount(merchant, player, names[i], test))
                    return false;
            return true;
        }

        // Called on the main thread immediately after full validation. Each prefab occurs once.
        /// <summary>
        /// Applies validated material adjustments to merchant development.
        /// </summary>
        internal static int[] Apply(EconomyState state, MerchantState merchant, long player,
            string[] names, int[] amounts, bool test)
        {
            var refunds = new int[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int n = amounts[i];
                if (n < 0)
                {
                    WithdrawalResult result = state.Withdraw(merchant, player, names[i], -n, test);
                    if (!result.Success)
                        throw Errors.Operation(Failure.WithdrawalFailed, names[i]);
                    refunds[i] = result.RefundQuantity;
                }
                else if (n > 0)
                {
                    state.AddContribution(merchant, names[i], n);
                    if (!test)
                        state.RecordOwnedContribution(merchant.Id, player, merchant.Level, names[i], n);
                }
            }
            return refunds;
        }
    }
}
