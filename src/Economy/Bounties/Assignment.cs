using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    internal static partial class BountyCatalog
    {
        internal static int EligibleTier(int level) => Math.Max(1, Math.Min(Progression.MaximumTier, Math.Min(level, Plugin.MaxUnlockedTier())));

        // Every new bounty uses the highest eligible tier.
        /// <summary>
        /// Generates a bounty from commodities and rewards eligible for the merchant tier.
        /// </summary>
        internal static AssignedContract Assign(EconomyState state, string merchant, long player, int level, bool forceGrand = false)
        {
            if (!TierLists.TryGetValue(merchant, out Commodity[][] bands))
                return null;
            int tier = EligibleTier(level);
            FindEligibleCommodities(state, merchant, tier, bands, out var normalPool, out var grandOnlyPool);
            bool grand = Tuning.Progression.HasGrandBounties(tier) && (forceGrand || Random.Next(100) < GrandChance.Value);
            var settings = Tuning.BountyRewards.ByTier[tier];
            int slots = grand ? settings.GrandSlots : settings.StandardSlots;
            if (normalPool.Count < slots)
                return null;
            var items = new BountyItem[slots];
            var unitValues = new int[slots];
            var quantityCaps = new int[slots];
            bool hasTrophy = false;
            bool hasBulkItem = false;
            for (int i = 0; i < slots; ++i)
            {
                bool preferredSlot = grand && i == slots - 1;
                bool needsBulk = (grand ? i == slots - 2 : i == slots - 1) && !hasBulkItem;
                Commodity selected = ChooseCommodity(state, normalPool, grandOnlyPool, preferredSlot, hasTrophy, needsBulk);
                string item = selected.Prefab;
                int unitValue = selected.CoinsPerUnit;
                hasTrophy |= IsTrophy(selected);
                hasBulkItem |= unitValue <= Tuning.BountyRewards.BulkValueLimit;
                bool hasGrandCap = IsTrophy(selected) || unitValue >= Tuning.BountyRewards.RareValueThreshold;
                bool limitedQuantity = hasGrandCap || unitValue >= Tuning.BountyRewards.VeryRareValueThreshold;
                int required = limitedQuantity ? RareQuantity(selected, tier, preferredSlot) : 1;
                unitValues[i] = unitValue;
                // Preserve strict Grand caps on trophies/expensive rare drops, not on renewable bulk goods that the tier buckets must scale.
                quantityCaps[i] = preferredSlot && hasGrandCap
                    ? selected.GrandQuantityCap : MaximumBountyQuantity;
                items[i] = new BountyItem { Prefab = item, Amount = required };
            }
            AllocateRewardBudget(items, unitValues, quantityCaps, tier, grand);
            double rewardTotal = 0;
            // Allocate the original tier budget first, then scale quantities inversely to the live unit value.
            for (int i = 0; i < items.Length; i++)
            {
                double value = state?.MarketValue(items[i].Prefab, unitValues[i]) ?? unitValues[i];
                items[i].Amount = EconomyState.PositiveInt(items[i].Amount * (double)unitValues[i] / value, quantityCaps[i]);
                rewardTotal += items[i].Amount * value;
                unitValues[i] = EconomyState.PositiveInt(value);
            }
            // A bounty must fit the existing integer coin reward format.
            if (rewardTotal > int.MaxValue)
                return null;
            int coins = EconomyState.PositiveInt(rewardTotal);
            long now = DateTime.UtcNow.Ticks;
            string id = merchant + "_Random_" + Guid.NewGuid().ToString("N");
            var contract = new BountySpec
            {
                Id = id,
                Tier = tier,
                Grand = grand,
                Items = items,
                RewardCoins = coins,
                PreferredPrefab = grand ? items[slots - 1].Prefab : null
            };
            return new AssignedContract
            {
                Merchant = merchant,
                Player = player,
                ContractId = id,
                Grand = grand,
                RequirementsSnapshot = FormatRequirements(contract),
                RewardSnapshot = coins,
                ItemRewardsSnapshot = FormatRewards(MakeEnchantingRewards(tier, grand,
                    items.Length + (grand ? 1 : 0))),
                CommodityValuesSnapshot = string.Join(",", unitValues.Select(x => x.ToString())),
                Tier = tier,
                PreferredPrefab = contract.PreferredPrefab,
                AssignedUtcTicks = now,
                ExpiresUtcTicks = now + TimeSpan.FromMinutes(RefreshMinutes.Value).Ticks
            };
        }

        private static void FindEligibleCommodities(EconomyState state, string merchant, int tier, Commodity[][] bands,
            out List<Commodity> normal, out List<Commodity> grandOnly)
        {
            normal = new List<Commodity>();
            grandOnly = new List<Commodity>();
            var seenPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int band = 0; band < Math.Min(tier, bands.Length); band++)
                foreach (Commodity commodity in bands[band])
                {
                    string prefab = commodity.Prefab;
                    if (!seenPrefabs.Add(prefab))
                        continue;
                    if (!Compatibility.Registered(prefab))
                    {
                        if (!commodity.Optional && MissingWarnings.Add(merchant + ":" + prefab) && Plugin.Log != null)
                            Plugin.Log.LogWarning(Diagnostics.Message(Diagnostic.BountyItemUnavailable, merchant, (band + 1), prefab));
                        continue;
                    }
                    double marketValue = state?.MarketValue(prefab, commodity.CoinsPerUnit) ?? commodity.CoinsPerUnit;
                    if (marketValue < 1 || marketValue > int.MaxValue)
                        continue;
                    if (commodity.GrandOnly)
                        grandOnly.Add(commodity);
                    else
                        normal.Add(commodity);
                }
        }

        private static bool IsTrophy(Commodity commodity) =>
            Prefabs.IsTrophy(commodity.Prefab);

        private static Commodity ChooseCommodity(EconomyState state, List<Commodity> normal, List<Commodity> grandOnly,
            bool preferredSlot, bool hasTrophy, bool needsBulk)
        {
            // Leave rare trophies for the preferred slot and try to include at least one bulk material.
            List<Commodity> candidates = hasTrophy ? normal.Where(item => !IsTrophy(item)).ToList() : normal;
            if (needsBulk)
            {
                var bulk = candidates.Where(item => !IsTrophy(item) && item.CoinsPerUnit <= Tuning.BountyRewards.BulkValueLimit).ToList();
                if (bulk.Count > 0)
                    candidates = bulk;
            }
            if (candidates.Count == 0)
                candidates = normal;

            int index = SelectWeighted(state, candidates, preferredSlot ? grandOnly : null);
            if (index >= candidates.Count)
            {
                int grandIndex = index - candidates.Count;
                Commodity selected = grandOnly[grandIndex];
                grandOnly.RemoveAt(grandIndex);
                return selected;
            }
            Commodity item = candidates[index];
            normal.Remove(item);
            return item;
        }

        private static int SelectWeighted(EconomyState state, List<Commodity> normal, List<Commodity> special)
        {
            int count = normal.Count + (special?.Count ?? 0);
            if (state == null)
                return Random.Next(count);
            var weights = new double[count];
            double max = 0;
            for (int i = 0; i < count; i++)
            {
                weights[i] = state.MarketFactor((i < normal.Count ? normal[i] : special[i - normal.Count]).Prefab);
                max = Math.Max(max, weights[i]);
            }
            double total = 0;
            for (int i = 0; i < count; i++)
                total += weights[i] / max;
            double roll = Random.NextDouble() * total;
            for (int i = 0; i < count; i++)
            {
                roll -= weights[i] / max;
                if (roll < 0)
                    return i;
            }
            return count - 1;
        }
    }
}
