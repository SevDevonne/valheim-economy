using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private void RecordStockReservation(PendingMerchantTransaction tx)
        {
            var items = tx.Kind == Request.Buy
                ? new List<MailItem> { new MailItem { Prefab = tx.Prefab, Amount = tx.Quantity } }
                : tx.Cart.Select(o => new MailItem { Prefab = o.Listing.Prefab, Amount = o.Quantity }).ToList();
            State.AddReservation(new StockReservation
            {
                Player = tx.Player,
                Token = tx.Token,
                Merchant = tx.Merchant,
                Epoch = tx.StockEpoch,
                Items = items
            });
        }

        private void ReleaseReservation(StockReservation reservation)
        {
            if (reservation.Epoch != State.NextGlobalOfferRefreshUtcTicks)
                return;
            foreach (MailItem item in reservation.Items)
            {
                BuyListing listing = MerchantBuyCatalog.Find(reservation.Merchant, item.Prefab);
                if (listing == null)
                    continue;
                State.SetStock(listing.Merchant, listing.Prefab, (int)Math.Min(
                    State.StockCapacity(listing.Merchant, listing.Prefab, listing.BaseStock),
                    (long)State.Stock(listing.Merchant, listing.Prefab, listing.BaseStock) + item.Amount));
            }
        }

        private void CancelReservation(PendingMerchantTransaction tx)
        {
            var reservation = State.Reservation(tx.Player, tx.Token);
            if (reservation == null)
                return;
            ReleaseReservation(reservation);
            State.RemoveReservation(tx.Player, tx.Token);
            Save();
        }

        /// <summary>
        /// Restores stock reserved by transactions left incomplete in a previous session.
        /// </summary>
        private bool RestoreAbandonedReservations()
        {
            var reservations = State.StockReservations;
            if (reservations.Length == 0)
                return false;
            foreach (var reservation in reservations)
                if (reservation != null)
                    ReleaseReservation(reservation);
            State.ClearReservations();
            return true;
        }

        private TransactionReceipt RecordReceipt(PendingMerchantTransaction tx, string prefab, int count, int coins, string[] items, int[] amounts)
        {
            var receipt = new TransactionReceipt
            {
                Player = tx.Player,
                Token = tx.Token,
                Kind = Protocol.Name(tx.Kind),
                Merchant = tx.Merchant,
                Prefab = prefab ?? "",
                Count = count,
                Coins = coins,
                Items = items,
                Amounts = amounts
            };
            State.RemoveReservation(tx.Player, tx.Token);
            State.AddReceipt(receipt);
            return receipt;
        }

        /// <summary>
        /// Returns a persisted transaction outcome to the requesting client.
        /// </summary>
        private void SendTransactionReceipt(long peer, TransactionReceipt receipt)
        {
            if (Protocol.ReadRequest(receipt.Kind) == Request.MailCart)
                Respond(peer, Reply.MailSent, receipt.Token);
            else
                Respond(peer, Reply.Completed, receipt.Token, p =>
            {
                p.Write(receipt.Kind);
                p.Write(receipt.Merchant);
                p.Write(receipt.Prefab);
                p.Write(receipt.Count);
                p.Write(receipt.Coins);
                Packet.WriteAmounts(p, receipt.Items, receipt.Amounts);
            });
        }

        /// <summary>
        /// Replays the recorded outcome of a transaction instead of charging again.
        /// </summary>
        private void RecoverTransaction(long peer, long player, long token)
        {
            var receipt = State.Receipt(player, token);
            if (receipt != null)
            {
                SendTransactionReceipt(peer, receipt);
                return;
            }
            foreach (var pending in _pending.Values.Where(t => t.Player == player && t.Token == token).ToArray())
            {
                CancelReservation(pending);
                _pending.Remove(pending.Peer);
            }
            Respond(peer, Reply.TxNotCommitted, token);
        }

        private bool AcknowledgeReceipt(long player, long token)
        {
            var receipt = State.Receipt(player, token);
            if (receipt == null)
                return true;
            State.RemoveReceipt(player, token);
            // Receipts are excluded from snapshots, so acknowledging one changes no visible state.
            if (SaveJournal())
                return true;
            State.AddReceipt(receipt);
            return false;
        }

        private void AcknowledgeTransaction(long peer, long player, long token)
        {
            if (AcknowledgeReceipt(player, token))
                Respond(peer, Reply.TxAcked, token);
        }
    }
}
