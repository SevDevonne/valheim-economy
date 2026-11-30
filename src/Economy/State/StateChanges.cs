using System;

namespace ValeriusEconomy
{
    internal enum PaymentResult
    {
        Paid, Changed, Interrupted
    }

    public partial class Plugin
    {
        private const string SaveRejected = "Economy change could not be saved. No change committed.";
        private const string PaymentReturned = "Economy change could not be saved. Payment returned.";
        private const string RefundInterrupted = "Payment return interrupted. Contact admin; do not retry.";
        private const string PaymentInterrupted = "Inventory payment interrupted. Contact admin; do not retry.";

        /// <summary>
        /// Applies a host mutation and rolls it back if saving fails.
        /// </summary>
        private bool TryPersist(Action change, Action rollback = null)
        {
            if (ZNet.instance == null || RemoteClient || !World.IsHost(WorldUid))
                return false;
            try
            {
                if (rollback == null)
                {
                    EconomyState checkpoint = State.Checkpoint();
                    rollback = () => World.Restore(checkpoint);
                }
                return XmlFiles.Commit(change, Save, () =>
                {
                    rollback();
                    _nativeDirty = true;
                });
            }
            catch (Exception ex)
            {
                Log.LogError(Diagnostics.Message(Diagnostic.StateChangeFailed, ex));
                return false;
            }
        }

        /// <summary>
        /// Commits stock, spending and the purchase receipt together.
        /// </summary>
        private bool PersistPurchase(BuyListing listing, TransactionReceipt receipt)
        {
            if (ZNet.instance == null || RemoteClient || !World.IsHost(WorldUid))
                return false;
            Action restore = State.PurchaseCheckpoint(listing.Merchant, listing.Prefab);
            return XmlFiles.Commit(() =>
            {
                int remaining = State.Stock(listing.Merchant, listing.Prefab, listing.BaseStock);
                State.SetStock(listing.Merchant, listing.Prefab, remaining - receipt.Count);
                if (!TestModeActive)
                    State.RecordCoinSpend(receipt.Coins);
                State.AddReceipt(receipt);
            }, Save, () =>
            {
                State.RemoveReceipt(receipt.Player, receipt.Token);
                restore();
                _nativeDirty = true;
            });
        }

        private const string PaymentChanged = "Inventory changed; transaction cancelled.";

        /// <summary>
        /// Consumes inventory payment and distinguishes a changed inventory from an interrupted mutation.
        /// </summary>
        private PaymentResult TakePayment(string[] prefabs, int[] amounts)
        {
            try
            {
                return ConsumeNetworkItems(prefabs, amounts) ? PaymentResult.Paid : PaymentResult.Changed;
            }
            catch (Exception ex)
            {
                Log.LogError(Diagnostics.Message(Diagnostic.StateChangeFailed, ex));
                return PaymentResult.Interrupted;
            }
        }

        private static string PaymentMessage(PaymentResult result)
        {
            switch (result)
            {
                case PaymentResult.Paid:
                    return null;
                case PaymentResult.Changed:
                    return PaymentChanged;
                case PaymentResult.Interrupted:
                    return PaymentInterrupted;
                default:
                    throw new ArgumentOutOfRangeException(nameof(result));
            }
        }

        /// <summary>
        /// Attempts to restore payment and reports whether reconciliation is needed.
        /// </summary>
        private string ReturnPayment(string[] prefabs, int[] amounts)
        {
            try
            {
                return ReturnNetworkItems(prefabs, amounts)
                    ? PaymentReturned : RefundInterrupted;
            }
            catch (Exception ex)
            {
                Log.LogError(Diagnostics.Message(Diagnostic.ChangeRefundFailed, ex));
                return RefundInterrupted;
            }
        }
    }
}
