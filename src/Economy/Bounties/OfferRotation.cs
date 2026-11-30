using System;

namespace ValeriusEconomy
{
    internal static class BountyOffers
    {
        /// <summary>
        /// Maintains eligible offers without replacing assignments that contain deposits.
        /// </summary>
        internal static bool Ensure(EconomyState state, long player, int cooldownMinutes, bool requireRefreshSchedule = false)
        {
            if (state == null || player <= 0)
                return false;
            bool changed = false;
            long now = DateTime.UtcNow.Ticks;
            foreach (string merchant in EconomyState.Types)
                changed |= Ensure(state, merchant, player, cooldownMinutes, now, requireRefreshSchedule);
            return changed;
        }

        /// <summary>
        /// Maintains eligible offers without replacing assignments that contain deposits.
        /// </summary>
        internal static bool Ensure(EconomyState state, string merchant, long player, int cooldownMinutes,
            long now, bool requireRefreshSchedule)
        {
            if (state == null || player <= 0)
                return false;
            bool changed = false;
            MerchantState merchantState = state.Get(merchant);
            int eligibleTier = BountyCatalog.EligibleTier(merchantState.Level);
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
            if (existing != null || state.CooldownRemainingTicks(merchant, player, now, cooldownMinutes) > 0)
                return changed;
            bool grand = merchantState.GuaranteeNextGrandCommission && Tuning.Progression.HasGrandBounties(eligibleTier);
            AssignedContract offer = BountyCatalog.Assign(state, merchant, player, merchantState.Level, grand);
            if (offer == null)
                return changed;
            offer.ExpiresUtcTicks = state.NextGlobalOfferRefreshUtcTicks;
            state.AddAssignment(offer);
            if (grand && offer.Grand)
                state.ConsumeGrandGuarantee(merchant);
            changed = true;
            return changed;
        }
    }
}
