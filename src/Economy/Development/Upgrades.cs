using System.Linq;
using System.Collections.Generic;
using System;

namespace ValeriusYAMM
{
    internal sealed class MerchantUpgradeResource
    {
        internal readonly string Prefab;
        internal readonly string Name;
        internal readonly int Amount;
        internal MerchantUpgradeResource(string prefab, string name, int amount)
        {
            Prefab = prefab;
            Name = name;
            Amount = amount;
        }
    }

    internal static partial class MerchantUpgradeCatalog
    {
        private static readonly MerchantUpgradeResource[][] Stages = Tuning.Upgrades.Stages
            .OrderBy(x => x.FromTier)
            .Select(x => x.Materials.Select(m => new MerchantUpgradeResource(
                m.Prefab, m.Name, m.Amount)).ToArray()).ToArray();

        internal static MerchantUpgradeResource[] ForLevel(int currentTier) =>
            currentTier == Progression.MaximumTier
                ? Array.Empty<MerchantUpgradeResource>() : Stages[currentTier - 1];

        private static readonly Dictionary<string, MerchantUpgradeResource>[] Requirements = Stages
            .Select(stage => stage.ToDictionary(resource => resource.Prefab, StringComparer.Ordinal)).ToArray();

        internal static int RequiredAmount(int tier, string prefab) =>
            tier < Progression.MaximumTier && Requirements[tier - 1].TryGetValue(prefab, out var resource)
                ? resource.Amount : 0;

        internal static int RemainingAmount(EconomyState state, MerchantState merchant, string prefab)
        {
            int required = RequiredAmount(merchant.Level, prefab);
            return required == 0 ? 0 : Math.Max(0, required - state.Contributed(merchant, prefab));
        }

        internal static bool HasRequiredMaterials(EconomyState state, MerchantState merchant) =>
            merchant.Level < Progression.MaximumTier && ForLevel(merchant.Level).All(resource => state.Contributed(merchant, resource.Prefab) >= resource.Amount);

        internal static MerchantUpgradeResource[] AdjustmentItems(EconomyState state, MerchantState merchant, long player, int tier, bool test)
        {
            var required = ForLevel(tier);
            var extra = merchant.Contributions.Select(x => x.Prefab).Distinct(StringComparer.Ordinal)
                .Where(prefab => RequiredAmount(tier, prefab) == 0 &&
                    state.AvailableContribution(merchant, player, prefab, test) > 0)
                .OrderBy(prefab => prefab, StringComparer.Ordinal)
                .Select(prefab => new MerchantUpgradeResource(prefab, prefab, 0));
            return required.Concat(extra).ToArray();
        }
    }

    internal static class UpgradeContributions
    {
        internal static bool Validate(EconomyState state, MerchantState merchant, long player, int tier,
            string[] names, int[] amounts, bool test)
        {
            if (merchant == null || merchant.Level != tier || tier < 1 || tier >= Progression.MaximumTier ||
                merchant.ConstructionEndsUtcTicks != 0L || names == null || amounts == null ||
                names.Length != amounts.Length || names.Length == 0 || names.Length > TransferLimits.MaximumItemTypes ||
                !amounts.Any(n => n != 0))
            {
                return false;
            }

            var expected = MerchantUpgradeCatalog.AdjustmentItems(state, merchant, player, tier, test);
            if (!names.SequenceEqual(expected.Select(x => x.Prefab)))
            {

                return false;
            }

            for (int i = 0; i < names.Length; i++)
            {
                int n = amounts[i];
                if (n < -TransferLimits.MaximumItemAmount || n > TransferLimits.MaximumItemAmount)
                {
                    return false;
                }

                if ((n > 0 && n > Math.Max(0, expected[i].Amount - state.Contributed(merchant, names[i]))) ||
                    (n < 0 && -n > state.AvailableContribution(merchant, player, names[i], test)))
                {

                    return false;
                }
            }
            return true;
        }

        // Runs on the main thread after validation, with no duplicate prefabs.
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
                    {

                        throw new System.InvalidOperationException(string.Format("Validated withdrawal failed: {0}", names[i]));
                    }

                    refunds[i] = result.RefundQuantity;
                }
                else if (n > 0)
                {
                    state.AddContribution(merchant, names[i], n);
                    if (!test)
                    {

                        state.RecordOwnedContribution(merchant.Id, player, merchant.Level, names[i], n);
                    }
                }
            }
            return refunds;
        }
    }
}
