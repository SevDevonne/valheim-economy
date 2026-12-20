namespace ValeriusYAMM
{
    using global::System;

    internal enum Request
    {
        Unknown = 0,
        Sync = 1,
        Check = 2,
        TxRecover = 3,
        TxAck = 4,
        Commit = 5,
        Abort = 6,
        ResetUpgrades = 7,
        ViewBounty = 8,
        MailAck = 9,
        MailQuote = 10,
        MailDiscard = 11,
        MailClaim = 12,
        MailCart = 13,
        MailDepositCommission = 14,
        MailTrade = 15,
        Buy = 16,
        DepositCommission = 17,
        Trade = 18,
        AdjustUpgrade = 19,
        Upgrade = 20,
        Shopkeeper = 21,
        ShopkeeperPlacement = 22,
        ShopkeeperName = 23,
        BuyCart = 24,
    }

    internal enum Reply
    {
        Unknown = 0,
        State = 1,
        MailQuote = 2,
        TxAcked = 3,
        TxNotCommitted = 4,
        MailSent = 5,
        MailDiscarded = 6,
        MailOffer = 7,
        MailAcked = 8,
        Unchanged = 9,
        Revision = 10,
        StockRefreshNotice = 11,
        MerchantNotice = 12,
        ContractChanged = 13,
        Error = 14,
        Prepared = 15,
        UpgradesReset = 16,
        Upgraded = 17,
        Completed = 18,
        ShopkeeperLedger = 19,
        // 20 reserved (obsolete claim reply).
        ShopkeeperPlacement = 21,
        ShopkeeperName = 22,
        ShopkeeperHistory = 23,
    }

    internal enum ErrorCode
    {
        General = 0, WaitingForCharacter = 1
    }

    internal static class Protocol
    {
        // Stable string identifiers are retained only for existing saved transaction receipts.
        private static readonly string[] ReceiptKinds =
        {
            "", "SYNC", "CHECK", "TX_RECOVER", "TX_ACK", "COMMIT", "ABORT", "RESET_UPGRADES",
            "VIEW_BOUNTY", "MAIL_ACK", "MAIL_QUOTE", "MAIL_DISCARD", "MAIL_CLAIM", "MAIL_CART",
            "MAIL_DEPOSIT_COMMISSION", "MAIL_TRADE", "BUY", "DEPOSIT_COMMISSION", "TRADE",
            "ADJUST_UPGRADE", "UPGRADE", "SHOPKEEPER", "SHOPKEEPER_PLACEMENT", "SHOPKEEPER_NAME", "BUY_CART"
        };

        internal static bool IsPostal(Request action) => action == Request.MailCart || action == Request.MailTrade;
        internal static Request ReadRequest(string name) => ReadRequest(Array.IndexOf(ReceiptKinds, name));
        internal static string Name(Request value) => ReceiptKinds[(int)value];

        internal static Request ReadRequest(int value) => value > 0 && value <= (int)Request.BuyCart
            ? (Request)value : Request.Unknown;

        internal static Reply ReadReply(int value) => value > 0 && value <= (int)Reply.ShopkeeperHistory
            ? (Reply)value : Reply.Unknown;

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
        internal static ZPackage Create(Request request, long token) => Create((int)request, token);
        internal static ZPackage Create(Reply reply, long token) => Create((int)reply, token);

        private static ZPackage Create(int id, long token)
        {
            var packet = new ZPackage();
            packet.Write(id);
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
        internal const int MaximumMerchantCartTypes = 256;
    }

    internal static class ShopLimits
    {
        internal const int MaximumUnitPrice = 1000000;
        internal const int MaximumBaseStock = 10000;

        internal static bool Valid(int price, int stock) =>
            price > 0 && price <= MaximumUnitPrice && stock >= 0 && stock <= MaximumBaseStock;
    }
}
