using System;
using System.Linq;
using UnityEngine;

namespace ValeriusEconomy
{
    internal static partial class MailLocations
    {
        internal static bool TryPeerPosition(ZNetPeer peer, out Vector3 position)
        {
            position = Vector3.zero;
            if (peer == null || ZDOMan.instance == null || peer.m_characterID.IsNone())
                return false;
            ZDO character = ZDOMan.instance.GetZDO(peer.m_characterID);
            if (character == null)
                return false;
            position = character.GetPosition();
            return true;
        }

        /// <summary>
        /// Calculates postage or identifies why postal trading is unavailable.
        /// </summary>
        internal static Rejection? QuotePostage(EconomyState state, string merchant, Vector3 position,
            int minimumPostage, int postagePerKm, out float km, out int coins)
        {
            km = 0;
            coins = 0;
            Rejection? failure = CheckAccess(state, merchant, position, out var mailbox, out var target);
            if (failure.HasValue)
                return failure;
            km = new Vector2(mailbox.x - target.x, mailbox.z - target.z).magnitude / 1000f;
            coins = Math.Max(minimumPostage, Mathf.CeilToInt(km * postagePerKm));
            return null;
        }

        /// <summary>
        /// Validates remote merchant access independently of postage or parcel capacity.
        /// </summary>
        internal static Rejection? CheckAccess(EconomyState state, string merchant, Vector3 position,
            out Vector3 mailbox, out Vector3 target)
        {
            mailbox = target = Vector3.zero;
            if (state == null)
                return Rejection.EconomyLoading;
            if (!EconomyState.Types.Contains(merchant))
                return Rejection.UnknownMerchant;
            if (!Tuning.Progression.HasRemoteTrading(state.Tier(merchant)))
                return Rejection.MailOrdersUnavailable;
            if (!EnsureIndex())
                return Rejection.MailLocationIndexUnavailable;
            if (!NearMailbox(position, out mailbox))
                return Rejection.MailboxTooFar;
            if (!NearestMerchant(merchant, mailbox, out target))
                return Rejection.MerchantLocationMissing;
            return null;
        }

        internal static Rejection? CheckAccess(EconomyState state, string merchant, ZNetPeer peer)
        {
            if (!TryPeerPosition(peer, out var position))
                return Rejection.WaitingForCharacter;
            return CheckAccess(state, merchant, position, out _, out _);
        }
    }
}
