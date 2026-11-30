using System;

namespace ValeriusEconomy
{
    internal enum Rejection
    {
        TransactionExpired,
        MerchantTooFarRefunded,
        PostageChangedRefunded,
        ProgressionChangedRefunded,
        ContributionsChangedRefunded,
        AdminAuthorizationChanged,
        UnknownRequest,
        EconomyLoading,
        PeerNotRegistered,
        WaitingForCharacter,
        UnknownMerchant,
        MailAcknowledgementFailed,
        TransactionPending,
        Unauthorized,
        ResetTransactionsPending,
        ResetSaveFailed,
        MailOrdersUnavailable,
        MailChanged,
        NoCollectibleMail,
        MerchantTooFar,
        MailQuoteChanged,
        CartChanged,
        ItemUnavailable,
        BountyReserved,
        OutOfStock,
        PricesChanged,
        InvalidPrice,
        ContributionsUnavailable,
        InvalidContribution,
        NoMaterialsSupplied,
        ContributionSelectionChanged,
        MaterialsCommitted,
        WithdrawalExceedsContribution,
        NoMaterialsSelected,
        WithdrawalFailed,
        DevelopmentChanged,
        UpgradeRequirementsNotMet,
        StockReservationSaveFailed,
        SaveFailed,
        MailLocationIndexUnavailable,
        MailboxTooFar,
        MerchantLocationMissing,
        MailAccessChangedRefunded,
    }

    internal static class Rejections
    {
        internal static ErrorCode WireCode(Rejection reason) =>
            reason == Rejection.WaitingForCharacter ? ErrorCode.WaitingForCharacter : ErrorCode.General;

        internal static string Message(Rejection reason)
        {
            switch (reason)
            {
                case Rejection.TransactionExpired:
                    return "Transaction expired. Reopen the merchant.";
                case Rejection.MerchantTooFarRefunded:
                    return "Merchant is too far away; payment returned.";
                case Rejection.MailAccessChangedRefunded:
                    return "Mailbox access changed; materials returned.";
                case Rejection.PostageChangedRefunded:
                    return "Postage changed or mailbox full; payment returned.";
                case Rejection.ProgressionChangedRefunded:
                    return "Merchant progression changed; materials returned.";
                case Rejection.ContributionsChangedRefunded:
                    return "Contribution records changed; materials returned.";
                case Rejection.AdminAuthorizationChanged:
                    return "Admin test authorization changed. Review the bounty.";
                case Rejection.UnknownRequest:
                    return "Unknown request.";
                case Rejection.EconomyLoading:
                    return "World economy is still loading; retrying.";
                case Rejection.PeerNotRegistered:
                    return "Economy: network peer not registered.";
                case Rejection.WaitingForCharacter:
                    return "Economy: waiting for player character initialization.";
                case Rejection.UnknownMerchant:
                    return "Unknown merchant.";
                case Rejection.MailAcknowledgementFailed:
                    return "Mail acknowledgement could not be saved. Collection remains pending.";
                case Rejection.TransactionPending:
                    return "Finish the previous transaction first.";
                case Rejection.Unauthorized:
                    return "Not authorized.";
                case Rejection.ResetTransactionsPending:
                    return "Finish pending transactions before resetting.";
                case Rejection.ResetSaveFailed:
                    return "Reset could not be saved. No changes committed. Check server log.";
                case Rejection.MailOrdersUnavailable:
                    return "This merchant has not unlocked Mail Orders.";
                case Rejection.MailLocationIndexUnavailable:
                    return "Merchant and mailbox location lookup unavailable. Check the host log.";
                case Rejection.MailboxTooFar:
                    return "Move closer to the mailbox. If already beside it, the host cannot find its location.";
                case Rejection.MerchantLocationMissing:
                    return "No placed merchant of this type was found by the host.";
                case Rejection.MailChanged:
                    return "Mail changed or collection is pending. Review the mailbox.";
                case Rejection.NoCollectibleMail:
                    return "No collectible mail. Retry the previous selection or Select All; missing mods may also block collection.";
                case Rejection.MerchantTooFar:
                    return "Move closer to the merchant before continuing.";
                case Rejection.MailQuoteChanged:
                    return "Postage changed, merchant unavailable or mailbox full. Reopen mailbox.";
                case Rejection.CartChanged:
                    return "Cart or stock changed. Review purchase.";
                case Rejection.ItemUnavailable:
                    return "Item unavailable.";
                case Rejection.BountyReserved:
                    return "Requested by your current bounty. Temporarily unavailable.";
                case Rejection.OutOfStock:
                    return "OUT OF STOCK.";
                case Rejection.PricesChanged:
                    return "Prices changed. Review your cart.";
                case Rejection.InvalidPrice:
                    return "Invalid price.";
                case Rejection.ContributionsUnavailable:
                    return "Merchant cannot accept contributions.";
                case Rejection.InvalidContribution:
                    return "Invalid contribution amount.";
                case Rejection.NoMaterialsSupplied:
                    return "No materials supplied.";
                case Rejection.ContributionSelectionChanged:
                    return "Invalid or stale contribution selection.";
                case Rejection.MaterialsCommitted:
                    return "Materials already committed to construction or selection changed.";
                case Rejection.WithdrawalExceedsContribution:
                    return "Withdrawal quantity exceeds the available contribution.";
                case Rejection.NoMaterialsSelected:
                    return "No materials selected.";
                case Rejection.WithdrawalFailed:
                    return "Withdrawal failed; retry.";
                case Rejection.DevelopmentChanged:
                    return "Merchant development changed. Review the current upgrade.";
                case Rejection.UpgradeRequirementsNotMet:
                    return "Upgrade prerequisites not met.";
                case Rejection.StockReservationSaveFailed:
                    return "Stock reservation could not be saved.";
                case Rejection.SaveFailed:
                    return "Economy change could not be saved. No change committed.";
                default:
                    throw new ArgumentOutOfRangeException(nameof(reason));
            }
        }
    }
}
