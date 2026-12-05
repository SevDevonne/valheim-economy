namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Linq;
    using global::System;

    internal enum Request
    {
        Unknown,
        Sync,
        Check,
        TxRecover,
        TxAck,
        Commit,
        Abort,
        ResetUpgrades,
        ViewBounty,
        MailAck,
        MailQuote,
        MailDiscard,
        MailClaim,
        MailCart,
        MailDepositCommission,
        MailTrade,
        Buy,
        DepositCommission,
        Trade,
        AdjustUpgrade,
        Upgrade
    }

    internal enum Reply
    {
        Unknown,
        State,
        MailQuote,
        TxAcked,
        TxNotCommitted,
        MailSent,
        MailDiscarded,
        MailOffer,
        MailAcked,
        Unchanged,
        Revision,
        StockRefreshNotice,
        MerchantNotice,
        ContractChanged,
        Error,
        Prepared,
        UpgradesReset,
        Upgraded,
        Completed
    }

    internal enum ErrorCode
    {
        General = 0, WaitingForCharacter = 1
    }

    internal static class Protocol
    {
        private static readonly Dictionary<Request, string> RequestNames = new Dictionary<Request, string>
        {
            { Request.Sync, "SYNC" },
            { Request.Check, "CHECK" },
            { Request.TxRecover, "TX_RECOVER" },
            { Request.TxAck, "TX_ACK" },
            { Request.Commit, "COMMIT" },
            { Request.Abort, "ABORT" },
            { Request.ResetUpgrades, "RESET_UPGRADES" },
            { Request.ViewBounty, "VIEW_BOUNTY" },
            { Request.MailAck, "MAIL_ACK" },
            { Request.MailQuote, "MAIL_QUOTE" },
            { Request.MailDiscard, "MAIL_DISCARD" },
            { Request.MailClaim, "MAIL_CLAIM" },
            { Request.MailCart, "MAIL_CART" },
            { Request.MailDepositCommission, "MAIL_DEPOSIT_COMMISSION" },
            { Request.MailTrade, "MAIL_TRADE" },
            { Request.Buy, "BUY" },
            { Request.DepositCommission, "DEPOSIT_COMMISSION" },
            { Request.Trade, "TRADE" },
            { Request.AdjustUpgrade, "ADJUST_UPGRADE" },
            { Request.Upgrade, "UPGRADE" },
        };

        private static readonly Dictionary<string, Request> RequestValues = RequestNames
            .ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

        internal static bool IsPostal(Request action) => action == Request.MailCart || action == Request.MailTrade;

        internal static Request ReadRequest(string name) =>
            name != null && RequestValues.TryGetValue(name, out Request value) ? value : Request.Unknown;

        internal static string Name(Request value) => RequestNames.TryGetValue(value, out string name)
            ? name : throw new ArgumentOutOfRangeException(nameof(value));

        private static readonly Dictionary<Reply, string> ReplyNames = new Dictionary<Reply, string>
        {
            { Reply.State, "STATE" },
            { Reply.MailQuote, "MAIL_QUOTE" },
            { Reply.TxAcked, "TX_ACKED" },
            { Reply.TxNotCommitted, "TX_NOT_COMMITTED" },
            { Reply.MailSent, "MAIL_SENT" },
            { Reply.MailDiscarded, "MAIL_DISCARDED" },
            { Reply.MailOffer, "MAIL_OFFER" },
            { Reply.MailAcked, "MAIL_ACKED" },
            { Reply.Unchanged, "UNCHANGED" },
            { Reply.Revision, "REVISION" },
            { Reply.StockRefreshNotice, "STOCK_REFRESH_NOTICE" },
            { Reply.MerchantNotice, "MERCHANT_NOTICE" },
            { Reply.ContractChanged, "CONTRACT_CHANGED" },
            { Reply.Error, "ERROR" },
            { Reply.Prepared, "PREPARED" },
            { Reply.UpgradesReset, "UPGRADES_RESET" },
            { Reply.Upgraded, "UPGRADED" },
            { Reply.Completed, "COMPLETED" },
        };

        private static readonly Dictionary<string, Reply> ReplyValues = ReplyNames
            .ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

        internal static Reply ReadReply(string name) =>
            name != null && ReplyValues.TryGetValue(name, out Reply value) ? value : Reply.Unknown;

        internal static string Name(Reply value) => ReplyNames.TryGetValue(value, out string name)
            ? name : throw new ArgumentOutOfRangeException(nameof(value));

    }
}

namespace ValeriusYAMM
{
    internal static class Packet
    {
        internal static void WriteAmounts(ZPackage pkg, string[] names, int[] amounts)
        {
            pkg.Write(names == null ? 0 : names.Length);
            if (names == null)
            {
                return;
            }

            for (int i = 0; i < names.Length; i++)
            {
                pkg.Write(names[i]);
                pkg.Write(amounts[i]);
            }
        }
        internal static void ReadAmounts(ZPackage pkg, out string[] names, out int[] amounts, int maxItems = TransferLimits.MaximumItemTypes, int maxAmount = TransferLimits.MaximumItemAmount)
        {
            int length = pkg.ReadInt();
            if (length < 0 || length > maxItems)
            {

                throw new System.IO.InvalidDataException("Invalid item count");
            }

            names = new string[length];
            amounts = new int[length];
            for (int i = 0; i < length; i++)
            {
                names[i] = pkg.ReadString();
                amounts[i] = pkg.ReadInt();
                if (names[i].Length > 100 || amounts[i] < 0 || amounts[i] > maxAmount)
                {

                    throw new System.IO.InvalidDataException("Invalid item amount");
                }
            }
        }
        internal static ZPackage Create(Request request, long token) => Create(Protocol.Name(request), token);
        internal static ZPackage Create(Reply reply, long token) => Create(Protocol.Name(reply), token);

        private static ZPackage Create(string name, long token)
        {
            var packet = new ZPackage();
            packet.Write(name);
            packet.Write(token);
            return packet;
        }
    }

    internal static class TransferLimits
    {
        internal const int MaximumRequestBytes = 1024 * 1024;
        internal const int MaximumItemAmount = 1000000;
        internal const int MaximumItemTypes = 24;
        internal const int MaximumCartQuantity = 10000;
    }

    internal static class ShopLimits
    {
        internal const int MaximumUnitPrice = 1000000;
        internal const int MaximumBaseStock = 10000;

        internal static bool Valid(int price, int stock) =>
            price > 0 && price <= MaximumUnitPrice && stock >= 0 && stock <= MaximumBaseStock;
    }
}
