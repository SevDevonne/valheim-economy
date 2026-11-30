using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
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
        Contribute,
        AdjustUpgrade,
        Withdraw,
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
        // Older sync requests put the admin preference in the merchant field.
        private const string AdminEnabled = "ADMIN_TEST_ON";
        private const string AdminDisabled = "ADMIN_TEST_OFF";
        internal static string AdminPreference(bool enabled) => enabled ? AdminEnabled : AdminDisabled;
        internal static bool ReadAdminPreference(string value) => value == AdminEnabled;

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
            { Request.Contribute, "CONTRIBUTE" },
            { Request.AdjustUpgrade, "ADJUST_UPGRADE" },
            { Request.Withdraw, "WITHDRAW" },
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
