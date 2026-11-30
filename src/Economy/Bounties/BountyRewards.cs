using System;
using System.Collections.Generic;
using System.Linq;
using Random = System.Random;

namespace ValeriusEconomy
{
    internal static partial class BountyCatalog
    {
        private const int MaximumAllocationPasses = 16;

        private static void AllocateRewardBudget(BountyItem[] items, int[] unitValues,
            int[] itemCaps, int tier, bool grand)
        {
            if (items == null || items.Length == 0)
                return;
            int safeTier = Math.Max(1, Math.Min(Progression.MaximumTier, tier));
            var settings = Tuning.BountyRewards.ByTier[safeTier];
            long budget = Random.Next(settings.MinimumReward + Tuning.BountyRewards.BudgetPadding, settings.MaximumReward + 1);
            if (grand)
                budget = Tuning.GrandAmount(budget);
            int count = items.Length;
            int[] caps = new int[count];
            double[] weights = new double[count];
            long total = 0L;
            for (int i = 0; i < count; i++)
            {
                int value = Math.Max(1, unitValues[i]);
                int original = Math.Max(1, items[i].Amount);
                long maximum = Math.Max(1, Math.Min(MaximumBountyQuantity, itemCaps[i]));
                // Do not turn trophy and exceptional drops into bulk-farming tasks.
                if (Prefabs.IsTrophy(items[i].Prefab))
                    maximum = Math.Min(maximum, original);
                else if (value >= Tuning.BountyRewards.VeryRareValueThreshold)
                    maximum = Math.Min(maximum, (long)original * Tuning.BountyRewards.VeryRareQuantityMultiplier);
                else if (value >= Tuning.BountyRewards.RareValueThreshold)
                    maximum = Math.Min(maximum, (long)original * Tuning.BountyRewards.RareQuantityMultiplier);
                caps[i] = (int)Math.Max(1L, maximum);
                items[i].Amount = 1;
                weights[i] = (grand && i == count - 1 ? Tuning.BountyRewards.PreferredWeight : 1.0) / Math.Sqrt(value);
                total += value;
            }
            // A single exceptionally valuable drop may exceed its bucket. Never underpay relative to the sum of the actual item values.
            for (int pass = 0; pass < MaximumAllocationPasses && total < budget; pass++)
            {
                long left = budget - total;
                double weightTotal = 0d;
                for (int i = 0; i < count; i++)
                    if (items[i].Amount < caps[i] && unitValues[i] <= left)
                        weightTotal += weights[i];
                if (weightTotal <= 0d)
                    break;
                long addedValue = 0L;
                for (int i = 0; i < count; i++)
                {
                    int value = Math.Max(1, unitValues[i]);
                    if (items[i].Amount >= caps[i] || value > left)
                        continue;
                    long allowance = (long)Math.Floor(left * weights[i] / weightTotal);
                    long units = Math.Min((long)caps[i] - items[i].Amount, allowance / value);
                    if (units <= 0L)
                        continue;
                    items[i].Amount += (int)units;
                    addedValue += units * value;
                }
                if (addedValue == 0L)
                {
                    // Spend the remainder on the lowest-valued eligible good.
                    int cheapest = -1;
                    for (int i = 0; i < count; i++)
                        if (items[i].Amount < caps[i] && unitValues[i] <= left &&
                            (cheapest < 0 || unitValues[i] < unitValues[cheapest]))
                            cheapest = i;
                    if (cheapest < 0)
                        break;
                    int value = Math.Max(1, unitValues[cheapest]);
                    long units = Math.Min((long)caps[cheapest] - items[cheapest].Amount, left / value);
                    if (units <= 0L)
                        break;
                    items[cheapest].Amount += (int)units;
                    addedValue = units * value;
                }
                total += addedValue;
            }
        }

        internal static string[] ListedCommodities() => Commodities
            .Where(x => !x.Optional || Compatibility.Registered(x.Prefab)).Select(x => x.Prefab)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToArray();

        // Only the definitive commission catalogues qualify for leaderboard filters.
        internal static bool IsListedCommodity(string merchant, string prefab)
        {
            if (string.IsNullOrEmpty(merchant) || string.IsNullOrEmpty(prefab) ||
                !TierLists.ContainsKey(merchant))
                return false;
            return Balance.TryGetValue(merchant + ":" + prefab, out Commodity entry) &&
                (!entry.Optional || Compatibility.Registered(entry.Prefab));
        }

        public static int[] ParseCommodityValues(string value, int count)
        {
            if (string.IsNullOrWhiteSpace(value))
                return Enumerable.Repeat(1, count).ToArray();
            string[] values = value.Split(',');
            if (values.Length != count)
                return Enumerable.Repeat(1, count).ToArray();
            int[] result = new int[count];
            for (int i = 0; i < count; i++)
                if (!int.TryParse(values[i], out result[i]) || result[i] <= 0)
                    return Enumerable.Repeat(1, count).ToArray();
            return result;
        }

        // Rolled rewards are saved with the assigned contract.
        internal static RewardItemSpec[] MakeEnchantingRewards(int tier, bool grand,
            int rewardUnits, Random rng = null)
        {
            return Compatibility.Roll(tier, grand, rewardUnits, rng ?? Random);
        }

        internal static bool HasUnavailableOptionalContent(AssignedContract assignment)
        {
            if (assignment == null || ObjectDB.instance == null)
                return false;
            BountyItem[] items = ParseItems(assignment.RequirementsSnapshot);
            if (items != null && items.Any(item =>
                Balance.TryGetValue(assignment.Merchant + ":" + item.Prefab, out Commodity entry) &&
                entry.Optional && !Compatibility.Registered(item.Prefab)))
                return true;

            RewardItemSpec[] rewards = ParseRewards(assignment.ItemRewardsSnapshot);
            return rewards != null && rewards.Any(reward => !Compatibility.Registered(reward.Prefab));
        }

        public static string FormatRewards(RewardItemSpec[] items) => items == null ? "" :
            string.Join(",", items.Select(i => i.Prefab + ":" + i.Amount));
        public static RewardItemSpec[] ParseRewards(string snapshot)
        {
            if (string.IsNullOrWhiteSpace(snapshot))
                return new RewardItemSpec[0];
            var output = new List<RewardItemSpec>();
            foreach (string value in snapshot.Split(','))
            {
                string[] parts = value.Trim().Split(':');
                if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) ||
                    !int.TryParse(parts[1], out int amount) || amount <= 0)
                    return null;
                output.Add(new RewardItemSpec { Prefab = parts[0], Amount = amount });
            }
            return output.ToArray();
        }
        public static string FormatRequirements(BountySpec spec) =>
            spec == null ? "" : string.Join(",", spec.Items.Select(i => i.Prefab + ":" + i.Amount));
        public static BountySpec FromAssignment(AssignedContract assignment)
        {
            if (assignment == null)
                return null;
            var template = new BountySpec { Id = assignment.ContractId };
            BountyItem[] items = ParseItems(assignment.RequirementsSnapshot);
            if (items == null || assignment.RewardSnapshot <= 0)
                return null;
            template.AssignedUtcTicks = assignment.AssignedUtcTicks;
            template.Items = items;
            template.RewardCoins = assignment.RewardSnapshot;
            template.RewardItems = ParseRewards(assignment.ItemRewardsSnapshot);
            if (template.RewardItems == null)
                return null;
            template.RewardItems = Compatibility.Available(template.RewardItems);
            template.Grand = assignment.Grand;
            template.Tier = assignment.Tier;
            template.PreferredPrefab = assignment.PreferredPrefab;
            return template;
        }
        private static BountyItem[] ParseItems(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            string[] parts = value.Split(',');
            if (parts.Length < 2 || parts.Length > 6)
                return null;
            var items = new List<BountyItem>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in parts)
            {
                int split = part.LastIndexOf(':');
                if (split < 1)
                    return null;
                string prefab = part.Substring(0, split).Trim();
                if (!names.Add(prefab) || !int.TryParse(part.Substring(split + 1).Trim(), out int count) || count < 1)
                    return null;
                items.Add(new BountyItem { Prefab = prefab, Amount = count });
            }
            return items.ToArray();
        }
        internal static int CommodityCount(string merchant, int tier)
        {
            if (string.IsNullOrEmpty(merchant) ||
                !TierLists.TryGetValue(merchant, out Commodity[][] bands))
                return 0;
            return bands.Take(Math.Max(1, Math.Min(tier, bands.Length)))
                .SelectMany(band => band).Select(item => item.Prefab).Distinct(StringComparer.OrdinalIgnoreCase)
                .Count(prefab => IsListedCommodity(merchant, prefab));
        }

    }
}
