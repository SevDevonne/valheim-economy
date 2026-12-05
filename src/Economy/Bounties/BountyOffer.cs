using System;

namespace ValeriusYAMM
{
    using global::System.IO;
    using global::System.Linq;

    internal sealed class BountyItem
    {
        public string Prefab;
        public int Amount;
    }
    internal sealed class RewardItemSpec
    {
        public string Prefab;
        public int Amount;
    }
    internal sealed class BountySpec
    {
        public string Id;
        public long AssignedUtcTicks;
        public int Tier;
        public bool Grand;
        public BountyItem[] Items;
        public int RewardCoins;
        public RewardItemSpec[] RewardItems = System.Array.Empty<RewardItemSpec>();
        public string PreferredPrefab;
    }
    internal static class BountyOffer
    {
        internal static BountySpec Copy(BountySpec spec)
        {
            if (spec == null || spec.Items == null)
            {

                return null;
            }

            var copy = new BountySpec
            {
                Id = spec.Id,
                AssignedUtcTicks = spec.AssignedUtcTicks,
                Tier = spec.Tier,
                Grand = spec.Grand,
                RewardCoins = spec.RewardCoins,
                PreferredPrefab = spec.PreferredPrefab,
                Items = new BountyItem[spec.Items.Length],
                RewardItems = spec.RewardItems == null ? Array.Empty<RewardItemSpec>() : spec.RewardItems
                    .Select(reward => new RewardItemSpec { Prefab = reward.Prefab, Amount = reward.Amount }).ToArray()
            };
            for (int i = 0; i < spec.Items.Length; i++)
            {
                if (spec.Items[i] == null)
                {

                    return null;
                }

                copy.Items[i] = new BountyItem
                {
                    Prefab = spec.Items[i].Prefab,
                    Amount = spec.Items[i].Amount
                };
            }
            return copy;
        }

        internal static string Fingerprint(BountySpec spec)
        {
            if (spec == null || spec.Items == null || spec.RewardItems == null || string.IsNullOrEmpty(spec.Id))
            {

                return "";
            }

            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(spec.Id);
                writer.Write(spec.AssignedUtcTicks);
                writer.Write(spec.Tier);
                writer.Write(spec.Grand);
                writer.Write(spec.PreferredPrefab ?? "");
                writer.Write(spec.RewardCoins);
                writer.Write(spec.Items.Length);
                foreach (var item in spec.Items)
                {
                    if (item == null)
                    {

                        return "";
                    }

                    writer.Write(item.Prefab ?? "");
                    writer.Write(item.Amount);
                }
                writer.Write(spec.RewardItems.Length);
                foreach (var reward in spec.RewardItems)
                {
                    if (reward == null)
                    {

                        return "";
                    }

                    writer.Write(reward.Prefab ?? "");
                    writer.Write(reward.Amount);
                }
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {

                    return Convert.ToBase64String(sha.ComputeHash(stream.ToArray()));
                }
            }
        }

        internal static bool Matches(BountySpec contract, string expected)
        {
            return !string.IsNullOrEmpty(expected) &&
                string.Equals(Fingerprint(contract), expected, StringComparison.Ordinal);
        }

        internal static bool SameContract(BountySpec a, BountySpec b)
        {
            if (a?.Items == null || b?.Items == null || a.RewardItems == null || b.RewardItems == null ||
                string.IsNullOrEmpty(a.Id) || a.Id != b.Id || a.AssignedUtcTicks != b.AssignedUtcTicks ||
                a.Tier != b.Tier || a.Grand != b.Grand || a.RewardCoins != b.RewardCoins ||
                (a.PreferredPrefab ?? "") != (b.PreferredPrefab ?? ""))
            {
                return false;
            }

            if (a.Items.Length != b.Items.Length || a.RewardItems.Length != b.RewardItems.Length)
            {

                return false;
            }

            for (int i = 0; i < a.Items.Length; i++)
            {

                if (a.Items[i] == null || b.Items[i] == null ||
                    (a.Items[i].Prefab ?? "") != (b.Items[i].Prefab ?? "") || a.Items[i].Amount != b.Items[i].Amount)
                {

                    return false;
                }
            }

            for (int i = 0; i < a.RewardItems.Length; i++)
            {

                if (a.RewardItems[i] == null || b.RewardItems[i] == null ||
                    (a.RewardItems[i].Prefab ?? "") != (b.RewardItems[i].Prefab ?? "") || a.RewardItems[i].Amount != b.RewardItems[i].Amount)
                {

                    return false;
                }
            }

            return true;
        }

        internal static void AppendContent(System.Collections.Generic.List<object> content, BountySpec spec)
        {
            bool valid = spec?.Items != null && spec.RewardItems != null && !string.IsNullOrEmpty(spec.Id) &&
                spec.Items.All(item => item != null) && spec.RewardItems.All(reward => reward != null);
            content.Add(valid);
            if (!valid)
            {
                return;
            }

            content.Add(spec.Id);
            content.Add(spec.AssignedUtcTicks);
            content.Add(spec.Tier);
            content.Add(spec.Grand);
            content.Add(spec.PreferredPrefab ?? "");
            content.Add(spec.RewardCoins);
            content.Add(spec.Items.Length);
            foreach (var item in spec.Items)
            {
                content.Add(item.Prefab ?? "");
                content.Add(item.Amount);
            }
            content.Add(spec.RewardItems.Length);
            foreach (var reward in spec.RewardItems)
            {
                content.Add(reward.Prefab ?? "");
                content.Add(reward.Amount);
            }
        }

        internal static RewardItemSpec[] AllRewards(BountySpec spec)
        {
            if (spec == null)
            {

                return System.Array.Empty<RewardItemSpec>();
            }

            var list = new System.Collections.Generic.List<RewardItemSpec> {
                new RewardItemSpec { Prefab = Prefabs.Coins, Amount = spec.RewardCoins } };
            if (spec.RewardItems != null)
            {

                list.AddRange(spec.RewardItems);
            }

            return list.ToArray();
        }
    }
}

namespace ValeriusYAMM
{
    internal static class BountyOffers
    {
        internal static bool RefreshOffers(EconomyState state, long player, int cooldownMinutes, bool requireRefreshSchedule = false, bool restrictionsRemoved = false)
        {
            if (state == null || player <= 0)
            {

                return false;
            }

            bool changed = false;
            long now = DateTime.UtcNow.Ticks;
            foreach (string merchant in EconomyState.Types)
            {
                changed |= RefreshOffer(state, merchant, player, cooldownMinutes, now, requireRefreshSchedule, restrictionsRemoved);
            }

            return changed;
        }

        // Refreshes offers without replacing bounties with deposits.
        internal static bool RefreshOffer(EconomyState state, string merchant, long player, int cooldownMinutes,
            long now, bool requireRefreshSchedule, bool restrictionsRemoved = false)
        {
            if (state == null || player <= 0)
            {

                return false;
            }

            bool changed = false;
            MerchantState merchantState = state.FindMerchant(merchant);
            int eligibleTier = BountyCatalog.HighestEligibleTier(merchantState.Level, restrictionsRemoved);
            AssignedContract existing = state.Assigned(merchant, player);
            if (existing != null && !existing.HasDeposits &&
                (BountyCatalog.HasUnavailableOptionalContent(existing) ||
                 (existing.Grand && !Tuning.Progression.HasGrandBounties(eligibleTier))))
            {
                state.ClearAssignment(merchant, player);
                existing = null;
                changed = true;
            }
            if (existing != null && !existing.HasDeposits && (!requireRefreshSchedule || state.NextGlobalOfferRefreshUtcTicks > 0) &&
                existing.ExpiresUtcTicks != state.NextGlobalOfferRefreshUtcTicks)
            {
                state.RecordExpiredOffer(existing, now);
                state.ClearAssignment(merchant, player);
                existing = null;
                changed = true;
            }
            if (existing != null && !existing.HasDeposits && existing.Tier != eligibleTier)
            {
                state.ClearAssignment(merchant, player);
                existing = null;
                changed = true;
            }
            if (existing != null || (!restrictionsRemoved && state.CooldownRemainingTicks(merchant, player, now, cooldownMinutes) > 0))
            {
                return changed;
            }

            bool grand = merchantState.GuaranteeNextGrandCommission && Tuning.Progression.HasGrandBounties(eligibleTier);
            AssignedContract offer = BountyCatalog.GenerateBounty(state, merchant, player, eligibleTier, grand);
            if (offer == null)
            {

                return changed;
            }

            offer.ExpiresUtcTicks = state.NextGlobalOfferRefreshUtcTicks;
            state.AddAssignment(offer);
            if (grand && offer.Grand)
            {

                state.ConsumeGrandGuarantee(merchant);
            }

            return true;
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Linq;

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
        internal static int Outstanding(BountyItem item, AssignedContract assignment) =>
            Math.Max(0, item.Amount - (assignment?.Deposited(item.Prefab) ?? 0));

        internal static bool HasExactPayment(AssignedContract assignment, BountySpec contract, int[] amounts)
        {
            if (assignment == null || contract?.Items == null || amounts == null ||
                contract.Items.Length == 0 || amounts.Length != contract.Items.Length)
            {

                return false;
            }

            for (int i = 0; i < amounts.Length; i++)
            {
                var item = contract.Items[i];
                if (item == null || amounts[i] != Outstanding(item, assignment))
                {

                    return false;
                }
            }
            return true;
        }

        internal static bool CanAdjustDeposit(AssignedContract assignment, BountySpec contract, int[] amounts, bool test)
        {
            if (assignment == null || contract?.Items == null || amounts == null ||
                amounts.Length != contract.Items.Length || !amounts.Any(amount => amount != 0))
            {
                return false;
            }

            if (contract.Items.Any(item => item == null) ||
                contract.Items.Select(item => item.Prefab).Distinct(StringComparer.Ordinal).Count() != contract.Items.Length)
            {

                return false;
            }

            for (int i = 0; i < amounts.Length; i++)
            {
                var item = contract.Items[i];
                if (amounts[i] < -TransferLimits.MaximumItemAmount || amounts[i] > TransferLimits.MaximumItemAmount ||
                    amounts[i] < -assignment.WithdrawableDeposit(item.Prefab, test) ||
                    amounts[i] > Outstanding(item, assignment))
                {

                    return false;
                }
            }
            return true;
        }
    }
}
