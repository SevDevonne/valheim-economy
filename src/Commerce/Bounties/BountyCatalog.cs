using System.Collections.Generic;
using System.Linq;
using System;

namespace ValeriusYAMM
{
    internal static partial class BountyCatalog
    {
        // Catalogue initialization must occur after the integration settings are bound.
        static BountyCatalog() { }
        internal sealed class Commodity
        {
            internal readonly string Merchant, Prefab;
            internal readonly int UnlockTier, BaseQuantity, MaxTierQuantity, GrandQuantityCap, CoinsPerUnit;
            internal readonly bool GrandOnly, Optional;

            internal Commodity(string merchant, string prefab, int tier, int baseQuantity, int maxTierQuantity,
                int grandQuantityCap, int coinsPerUnit, bool grandOnly, bool optional = false)
            {
                Merchant = merchant;
                Prefab = prefab;
                UnlockTier = tier;
                BaseQuantity = baseQuantity;
                MaxTierQuantity = maxTierQuantity;
                GrandQuantityCap = grandQuantityCap;
                CoinsPerUnit = coinsPerUnit;
                GrandOnly = grandOnly;
                Optional = optional;
            }
        }

        private static readonly Commodity[] Commodities = BountyTuning.Commodities
            .Select(x => new Commodity(MerchantIdentity.Name(x.Merchant), x.Prefab,
                x.UnlockTier, x.BaseQuantity, x.MaxTierQuantity,
                x.GrandQuantityCap, x.CoinsPerUnit, x.GrandOnly))
            .Concat(Monstrum.Commodities()).ToArray();

        internal static IEnumerable<string> MarketPrefabs(EconomyState state) => Commodities
            .Where(x =>
            {
                int tier = state.Tier(x.Merchant);
                int eligible = HighestEligibleTier(tier);
                return state.MarketEnabled(eligible) && x.UnlockTier <= eligible &&
                    (x.Optional ? Monstrum.BountyOffered(x.Prefab) : VanillaBounties.Available(x.Merchant, x.Prefab, eligible)) &&
                    (!x.GrandOnly || DevelopmentTuning.HasGrandBounties(tier)) && Compatibility.Registered(x.Prefab);
            })
            .Select(x => x.Prefab).Distinct(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, Commodity> Balance = Commodities.ToDictionary(
            x => x.Merchant + ":" + x.Prefab, StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Commodity[][]> TierLists = Commodities.GroupBy(x => x.Merchant)
            .ToDictionary(group => group.Key, group => Enumerable.Range(1, Progression.MaximumTier)
                .Select(tier => group.Where(x => x.UnlockTier == tier).ToArray()).ToArray());
    }

    internal static partial class BountyCatalog
    {
        internal static int HighestEligibleTier(int level, bool restrictionsRemoved = false) => Math.Max(1, Math.Min(Progression.MaximumTier, Math.Min(level, Plugin.HighestUnlockedTier(restrictionsRemoved))));

        internal static AssignedContract GenerateBounty(EconomyState state, string merchant, long player, int tier, bool forceGrand = false)
        {
            if (!TierLists.TryGetValue(merchant, out Commodity[][] bands))
            {
                return null;
            }

            BuildEligibleCommodityPools(state, merchant, tier, bands, out var standardPool, out var grandOnlyPool);
            bool grand = DevelopmentTuning.HasGrandBounties(tier) && (forceGrand || Random.Next(100) < GrandChance.Value);
            var settings = BountyTuning.ByTier[tier];
            int slots = grand ? settings.GrandSlots : settings.StandardSlots;
            slots = Math.Min(slots, standardPool.Count);
            if (slots < 2)
            {

                return null;
            }

            var items = new BountyItem[slots];
            var unitValues = new int[slots];
            var quantityCaps = new int[slots];
            bool hasTrophy = false;
            bool hasBulkItem = false;
            for (int i = 0; i < slots; ++i)
            {
                bool preferredSlot = grand && i == slots - 1;
                bool needsBulk = (grand ? i == slots - 2 : i == slots - 1) && !hasBulkItem;
                Commodity selected = SelectBountyCommodity(state, tier, standardPool, grandOnlyPool, preferredSlot, hasTrophy, needsBulk);
                string item = selected.Prefab;
                int unitValue = selected.CoinsPerUnit;
                bool isTrophy = Prefabs.IsTrophy(selected.Prefab);
                hasTrophy |= isTrophy;
                hasBulkItem |= unitValue <= BountyTuning.BulkValueLimit;
                bool usesGrandQuantityCap = isTrophy || unitValue >= BountyTuning.RareValueThreshold;
                bool usesRareQuantity = usesGrandQuantityCap || unitValue >= BountyTuning.VeryRareValueThreshold;
                int requiredAmount = usesRareQuantity ? RareQuantity(selected, tier, preferredSlot) : 1;
                unitValues[i] = unitValue;
                quantityCaps[i] = preferredSlot && usesGrandQuantityCap
                    ? selected.GrandQuantityCap : MaximumBountyQuantity;
                items[i] = new BountyItem { Prefab = item, Amount = requiredAmount };
            }
            AllocateRewardBudget(items, unitValues, quantityCaps, tier, grand);
            double rewardTotal = 0;
            for (int i = 0; i < items.Length; i++)
            {
                int originalAmount = items[i].Amount;
                int originalValue = unitValues[i];
                if (Balance.TryGetValue(merchant + ":" + items[i].Prefab, out var commodity))
                {
                    double multiplier = commodity.Optional ? Monstrum.Quantity(commodity.Prefab) : VanillaBounties.Quantity(commodity.Prefab);
                    originalAmount = CompatibilitySettings.Scale(originalAmount, multiplier, MaximumBountyQuantity);
                    quantityCaps[i] = CompatibilitySettings.Scale(quantityCaps[i], multiplier, MaximumBountyQuantity);
                }
                double quantityFactor = state.BountyQuantityFactor(items[i].Prefab, tier, originalValue);
                double rewardFactor = state.MarketTuning.BountyPayoutFactor;
                items[i].Amount = EconomyState.PositiveInt(originalAmount * quantityFactor, quantityCaps[i]);
                rewardTotal += originalAmount * (double)originalValue * rewardFactor;
                unitValues[i] = EconomyState.PositiveInt(originalAmount * (double)originalValue * rewardFactor / items[i].Amount);
            }
            if (rewardTotal > int.MaxValue)
            {

                return null;
            }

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

        private static void BuildEligibleCommodityPools(EconomyState state, string merchant, int tier, Commodity[][] bands,
            out List<Commodity> standard, out List<Commodity> grandOnly)
        {
            standard = new List<Commodity>();
            grandOnly = new List<Commodity>();
            var seenPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int band = 0; band < tier; band++)
            {

                foreach (Commodity commodity in bands[band])
                {
                    string prefab = commodity.Prefab;
                    if (commodity.Optional ? !Monstrum.BountyOffered(prefab) : !VanillaBounties.Available(merchant, prefab, tier)) continue;
                    if (!seenPrefabs.Add(prefab))
                    {
                        continue;
                    }

                    if (!Compatibility.Registered(prefab))
                    {
                        if (!commodity.Optional && MissingWarnings.Add(merchant + ":" + prefab) && Plugin.Log != null)
                        {
                            Plugin.Log.LogWarning(string.Format("Contract item not registered in ObjectDB (no substitution): {0} tier {1} {2}", merchant, (band + 1), prefab));
                        }

                        continue;
                    }
                    double marketValue = state.MarketValue(prefab, commodity.CoinsPerUnit, tier);
                    if (marketValue < 1 || marketValue > int.MaxValue)
                    {
                        continue;
                    }

                    if (commodity.GrandOnly)
                    {
                        grandOnly.Add(commodity);
                    }
                    else
                    {
                        standard.Add(commodity);
                    }
                }
            }
        }

        private static Commodity SelectBountyCommodity(EconomyState state, int tier, List<Commodity> standard, List<Commodity> grandOnly,
            bool preferredSlot, bool hasTrophy, bool needsBulk)
        {
            List<Commodity> candidates = hasTrophy ? standard.Where(item => !Prefabs.IsTrophy(item.Prefab)).ToList() : standard;
            if (needsBulk)
            {
                var bulk = candidates.Where(item => !Prefabs.IsTrophy(item.Prefab) && item.CoinsPerUnit <= BountyTuning.BulkValueLimit).ToList();
                if (bulk.Count > 0)
                {
                    candidates = bulk;
                }
            }
            if (candidates.Count == 0)
            {
                candidates = standard;
            }

            int index = SelectMarketWeightedIndex(state, tier, candidates, preferredSlot ? grandOnly : null);
            if (index >= candidates.Count)
            {
                int grandIndex = index - candidates.Count;
                Commodity selected = grandOnly[grandIndex];
                grandOnly.RemoveAt(grandIndex);
                return selected;
            }
            Commodity item = candidates[index];
            standard.Remove(item);
            return item;
        }

        private static int SelectMarketWeightedIndex(EconomyState state, int tier, List<Commodity> standard, List<Commodity> grandCandidates)
        {
            int count = standard.Count + (grandCandidates?.Count ?? 0);
            var weights = new double[count];
            double maxWeight = 0;
            for (int i = 0; i < count; i++)
            {
                Commodity candidate = i < standard.Count ? standard[i] : grandCandidates[i - standard.Count];
                weights[i] = state.MarketFactor(candidate.Prefab, tier) *
                    (candidate.Optional ? Monstrum.Weight(candidate.Prefab) : VanillaBounties.Weight(candidate.Prefab));
                maxWeight = Math.Max(maxWeight, weights[i]);
            }
            double total = 0;
            for (int i = 0; i < count; i++)
            {
                total += weights[i] / maxWeight;
            }

            double remainingWeight = Random.NextDouble() * total;
            for (int i = 0; i < count; i++)
            {
                remainingWeight -= weights[i] / maxWeight;
                if (remainingWeight < 0)
                {
                    return i;
                }
            }
            return count - 1;
        }
    }
}

namespace ValeriusYAMM
{
    using Random = global::System.Random;

    internal static partial class BountyCatalog
    {
        private const int MaximumAllocationPasses = 16;

        private static void AllocateRewardBudget(BountyItem[] items, int[] unitValues,
            int[] itemCaps, int tier, bool grand)
        {
            var settings = BountyTuning.ByTier[tier];
            long budget = Random.Next(settings.MinimumReward + BountyTuning.BudgetPadding, settings.MaximumReward + 1);
            if (grand)
            {
                budget = BountyTuning.GrandAmount(budget);
            }

            int count = items.Length;
            int[] caps = new int[count];
            double[] weights = new double[count];
            long total = 0L;
            for (int i = 0; i < count; i++)
            {
                int value = unitValues[i];
                int original = items[i].Amount;
                long maximum = Math.Min(MaximumBountyQuantity, itemCaps[i]);
                // Keep rare drops from becoming bulk requests.
                if (Prefabs.IsTrophy(items[i].Prefab))
                {
                    maximum = Math.Min(maximum, original);
                }
                else if (value >= BountyTuning.VeryRareValueThreshold)
                {
                    maximum = Math.Min(maximum, (long)original * BountyTuning.VeryRareQuantityMultiplier);
                }
                else if (value >= BountyTuning.RareValueThreshold)
                {
                    maximum = Math.Min(maximum, (long)original * BountyTuning.RareQuantityMultiplier);
                }

                caps[i] = (int)maximum;
                itemCaps[i] = caps[i]; // Retain rarity caps when applying live market scaling.
                items[i].Amount = 1;
                weights[i] = (grand && i == count - 1 ? BountyTuning.PreferredWeight : 1.0) / Math.Sqrt(value);
                total += value;
            }
            // Pay the full value of rare drops even if they exceed the budget.
            for (int pass = 0; pass < MaximumAllocationPasses && total < budget; pass++)
            {
                long left = budget - total;
                double weightTotal = 0d;
                for (int i = 0; i < count; i++)
                {
                    if (items[i].Amount < caps[i] && unitValues[i] <= left)
                    {
                        weightTotal += weights[i];
                    }
                }

                if (weightTotal <= 0d)
                {
                    break;
                }

                long addedValue = 0L;
                for (int i = 0; i < count; i++)
                {
                    int value = unitValues[i];
                    if (items[i].Amount >= caps[i] || value > left)
                    {
                        continue;
                    }

                    long allowance = (long)Math.Floor(left * weights[i] / weightTotal);
                    long units = Math.Min((long)caps[i] - items[i].Amount, allowance / value);
                    if (units <= 0L)
                    {
                        continue;
                    }

                    items[i].Amount += (int)units;
                    addedValue += units * value;
                }
                if (addedValue == 0L)
                {
                    int cheapest = -1;
                    for (int i = 0; i < count; i++)
                    {
                        if (items[i].Amount < caps[i] && unitValues[i] <= left &&
                            (cheapest < 0 || unitValues[i] < unitValues[cheapest]))
                        {
                            cheapest = i;
                        }
                    }

                    if (cheapest < 0)
                    {
                        break;
                    }

                    int value = unitValues[cheapest];
                    long units = Math.Min((long)caps[cheapest] - items[cheapest].Amount, left / value);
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

        // Only catalogue items count towards leaderboard filters.
        internal static bool IsListedCommodity(string merchant, string prefab)
        {
            if (string.IsNullOrEmpty(merchant) || string.IsNullOrEmpty(prefab) ||
                !TierLists.ContainsKey(merchant))
            {
                return false;
            }

            return Balance.TryGetValue(merchant + ":" + prefab, out Commodity entry) &&
                (!entry.Optional || Compatibility.Registered(entry.Prefab));
        }

        public static int[] ParseCommodityValues(string value, int count)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return Enumerable.Repeat(1, count).ToArray();
            }

            string[] values = value.Split(',');
            if (values.Length != count)
            {
                return Enumerable.Repeat(1, count).ToArray();
            }

            int[] result = new int[count];
            for (int i = 0; i < count; i++)
            {
                if (!int.TryParse(values[i], out result[i]) || result[i] <= 0)
                {
                    return Enumerable.Repeat(1, count).ToArray();
                }
            }

            return result;
        }

        internal static RewardItemSpec[] MakeEnchantingRewards(int tier, bool grand,
            int rewardUnits, Random rng = null)
        {
            return Compatibility.Roll(tier, grand, rewardUnits, rng ?? Random);
        }

        internal static bool HasUnavailableOptionalContent(AssignedContract assignment)
        {
            if (assignment == null || ObjectDB.instance == null)
            {
                return false;
            }

            BountyItem[] items = ParseItems(assignment.RequirementsSnapshot);
            if (items != null && items.Any(item =>
                Balance.TryGetValue(assignment.Merchant + ":" + item.Prefab, out Commodity entry) &&
                entry.Optional && !Compatibility.Registered(item.Prefab)))
            {
                return true;
            }

            RewardItemSpec[] rewards = ParseRewards(assignment.ItemRewardsSnapshot);
            return rewards != null && rewards.Any(reward => !Compatibility.Registered(reward.Prefab));
        }

        public static string FormatRewards(RewardItemSpec[] items) => items == null ? "" :
            string.Join(",", items.Select(i => i.Prefab + ":" + i.Amount));
        public static RewardItemSpec[] ParseRewards(string snapshot)
        {
            if (string.IsNullOrWhiteSpace(snapshot))
            {
                return System.Array.Empty<RewardItemSpec>();
            }

            var output = new List<RewardItemSpec>();
            foreach (string value in snapshot.Split(','))
            {
                string[] parts = value.Trim().Split(':');
                if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) ||
                    !int.TryParse(parts[1], out int amount) || amount <= 0)
                {
                    return null;
                }

                output.Add(new RewardItemSpec { Prefab = parts[0], Amount = amount });
            }
            return output.ToArray();
        }
        public static string FormatRequirements(BountySpec spec) =>
            spec == null ? "" : string.Join(",", spec.Items.Select(i => i.Prefab + ":" + i.Amount));
        public static BountySpec FromAssignment(AssignedContract assignment)
        {
            if (assignment == null)
            {
                return null;
            }

            var template = new BountySpec { Id = assignment.ContractId };
            BountyItem[] items = ParseItems(assignment.RequirementsSnapshot);
            if (items == null || assignment.RewardSnapshot <= 0)
            {
                return null;
            }

            template.AssignedUtcTicks = assignment.AssignedUtcTicks;
            template.Items = items;
            template.RewardCoins = assignment.RewardSnapshot;
            template.RewardItems = ParseRewards(assignment.ItemRewardsSnapshot);
            if (template.RewardItems == null)
            {
                return null;
            }

            template.RewardItems = Compatibility.Available(template.RewardItems);
            template.Grand = assignment.Grand;
            template.Tier = assignment.Tier;
            template.PreferredPrefab = assignment.PreferredPrefab;
            return template;
        }
        private static BountyItem[] ParseItems(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            string[] parts = value.Split(',');
            if (parts.Length < 2 || parts.Length > 6)
            {
                return null;
            }

            var items = new List<BountyItem>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in parts)
            {
                int split = part.LastIndexOf(':');
                if (split < 1)
                {
                    return null;
                }

                string prefab = part.Substring(0, split).Trim();
                if (!names.Add(prefab) || !int.TryParse(part.Substring(split + 1).Trim(), out int count) || count < 1)
                {
                    return null;
                }

                items.Add(new BountyItem { Prefab = prefab, Amount = count });
            }
            return items.ToArray();
        }
        internal static int CommodityCount(string merchant, int tier)
        {
            if (string.IsNullOrEmpty(merchant) ||
                !TierLists.TryGetValue(merchant, out Commodity[][] bands))
            {
                return 0;
            }

            return bands.SelectMany(band => band)
                .Where(item => item.Optional ? Monstrum.BountyAvailable(item.Prefab, item.UnlockTier, tier) : VanillaBounties.Available(merchant, item.Prefab, tier))
                .Select(item => item.Prefab).Distinct(StringComparer.OrdinalIgnoreCase)
                .Count(prefab => IsListedCommodity(merchant, prefab));
        }
    }
}

namespace ValeriusYAMM
{
    using global::BepInEx.Configuration;
    using Random = global::System.Random;

    internal static partial class BountyCatalog
    {
        internal static ConfigEntry<int> GrandChance;
        internal static ConfigEntry<int> RefreshMinutes;
        private static readonly Random Random = new Random();
        private const int MaximumBountyQuantity = 100000;

        private static readonly HashSet<string> MissingWarnings = new HashSet<string>();

        private static int ScaledQuantity(Commodity entry, int merchantTier)
        {
            int tiersSinceUnlock = Math.Max(0, Math.Min(Progression.MaximumTier, merchantTier) - entry.UnlockTier);
            int tiersToMaximum = Math.Max(1, Progression.MaximumTier - entry.UnlockTier);
            long quantityIncrease = (long)entry.MaxTierQuantity - entry.BaseQuantity;
            int amount = entry.UnlockTier == Progression.MaximumTier ? entry.BaseQuantity :
                entry.BaseQuantity + (int)Math.Round((double)quantityIncrease * tiersSinceUnlock / tiersToMaximum,
                    MidpointRounding.AwayFromZero);
            return Math.Max(1, Math.Min(MaximumBountyQuantity, amount));
        }

        private static int RareQuantity(Commodity entry, int merchantTier, bool grand)
        {
            int standard = ScaledQuantity(entry, merchantTier);
            if (!grand)
            {
                return standard;
            }

            return Math.Max(1, Math.Min(MaximumBountyQuantity, (int)Math.Min((long)entry.GrandQuantityCap,
                BountyTuning.GrandAmount(standard))));
        }

        private static readonly Lazy<Dictionary<string, int>> BaseValues = new Lazy<Dictionary<string, int>>(() => Commodities
            .GroupBy(x => x.Prefab, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.First().CoinsPerUnit, StringComparer.OrdinalIgnoreCase));

        internal static int BaseUnitValue(string prefab) => BaseValues.Value.TryGetValue(prefab, out int value) ? value : 0;

    }
}

namespace ValeriusYAMM
{
    using global::Jotunn.Utils;
    using global::BepInEx.Configuration;

    public partial class Plugin
    {
        private void InitializeCatalogs()
        {
            BountyCatalog.GrandChance = Config.Bind(GeneralSection, "GrandCommissionChancePercent", 25,
                new ConfigDescription("Chance of a Grand Bounty when assigning a new offer at merchant tier " + DevelopmentTuning.GrandTier + " or higher.",
                    new AcceptableValueRange<int>(0, 100), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            BountyCatalog.RefreshMinutes = Config.Bind(GeneralSection, "OfferRefreshMinutes", 60,
                new ConfigDescription("Minutes between global offer refreshes.", new AcceptableValueRange<int>(1, 1440), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            MerchantBuyCatalog.Initialize();
            BountyCatalog.RefreshMinutes.SettingChanged += (_, __) =>
            {
                if (State == null || ZNet.instance == null || !ZNet.instance.IsServer())
                {
                    return;
                }

                State.NextGlobalOfferRefreshUtcTicks = DateTime.UtcNow.AddMinutes(BountyCatalog.RefreshMinutes.Value).Ticks;
                State.DropUnstarted();
                State.RefillBuyStock();
                Save();
                PushNotice(Notice.OrdersRefreshed, "Bounty refresh interval updated.", 5f);
                BroadcastStockRefresh();
            };
        }
    }
}
