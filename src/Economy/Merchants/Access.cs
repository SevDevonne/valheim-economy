using UnityEngine;
using ValeriusLocationGenerator;

namespace ValeriusEconomy
{
    internal static class MerchantAccess
    {
        internal const float InteractionRange = 5f;
        internal const float InteractionRangeSquared = InteractionRange * InteractionRange;
        // The root range is a broad-phase check only; final authorization uses the actual terminal marker.
        internal const float SiteRange = Definition.MaximumPlacementRadius + InteractionRange;
        internal const float SiteRangeSquared = SiteRange * SiteRange;

        private const float GroundHeightTolerance = 2f;

        internal static bool NearUnloadedTerminal(Vector3 position, Vector3 terminal)
        {
            // A trader can be grounded on the client's terrain or floor after blueprint placement.
            Vector3 difference = position - terminal;
            return difference.x * difference.x + difference.z * difference.z <= InteractionRangeSquared &&
                Mathf.Abs(difference.y) <= InteractionRange + GroundHeightTolerance;
        }

        internal static bool IsDirect(Request action)
        {
            switch (action)
            {
                case Request.Buy:
                case Request.DepositCommission:
                case Request.Trade:
                case Request.Contribute:
                case Request.AdjustUpgrade:
                case Request.Withdraw:
                case Request.Upgrade:
                    return true;
                default:
                    return false;
            }
        }

        internal static bool IsDevelopment(Request action) => action == Request.Contribute ||
            action == Request.AdjustUpgrade || action == Request.Withdraw || action == Request.Upgrade;

        /// <summary>
        /// Checks whether the requesting player may use the merchant terminal.
        /// </summary>
        internal static bool CanInteract(ZNetPeer peer, string merchant, Request action) =>
            MailLocations.TryPeerPosition(peer, out var position) &&
            MailLocations.NearMerchantTerminal(merchant, position, IsDevelopment(action));
    }
}
