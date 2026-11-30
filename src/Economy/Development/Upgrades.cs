using System;
using System.Linq;

namespace ValeriusEconomy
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
            Stages[Math.Max(0, Math.Min(Stages.Length - 1, currentTier - 1))];

        internal static int RequiredAmount(int tier, string prefab) =>
            ForLevel(tier).FirstOrDefault(resource => resource.Prefab == prefab)?.Amount ?? 0;

        internal static int RemainingAmount(EconomyState state, MerchantState merchant, string prefab)
        {
            int required = RequiredAmount(merchant.Level, prefab);
            return required == 0 ? 0 : Math.Max(0, required - state.Contributed(merchant, prefab));
        }

        internal static bool HasRequiredMaterials(EconomyState state, MerchantState merchant) =>
            ForLevel(merchant.Level).All(resource => state.Contributed(merchant, resource.Prefab) >= resource.Amount);

        /// <summary>
        /// Builds the list of materials the player can contribute or withdraw.
        /// </summary>
        internal static MerchantUpgradeResource[] AdjustmentItems(EconomyState state, string merchant, long player, int tier, bool test)
        {
            var required = ForLevel(tier);
            return required.Concat(WithdrawalItems(state, merchant, player, tier, test)
                .Where(x => !required.Any(r => r.Prefab == x.Prefab))).ToArray();
        }

        // Include legacy owned deposits so contributors can withdraw materials removed from newer requirements.
        internal static MerchantUpgradeResource[] WithdrawalItems(EconomyState state, string merchant, long player, int currentTier,
            bool includeUnowned = false)
        {
            if (state == null)
                return new MerchantUpgradeResource[0];
            MerchantState m = state.Get(merchant);
            if (m.Level != currentTier || m.Contributions == null)
                return new MerchantUpgradeResource[0];
            return m.Contributions.Where(x => x != null && !string.IsNullOrEmpty(x.Prefab) &&
                    state.WithdrawableAmount(m, player, x.Prefab, includeUnowned) > 0)
                .Select(x => x.Prefab).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal)
                .Select(prefab => new MerchantUpgradeResource(prefab,
                    ForLevel(currentTier).FirstOrDefault(x => x.Prefab == prefab)?.Name ?? prefab, 0))
                .ToArray();
        }
    }
}
