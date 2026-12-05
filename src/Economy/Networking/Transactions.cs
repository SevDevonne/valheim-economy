using System;
using System.Linq;
using System.Collections.Generic;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private void CommitOutcome(PendingMerchantTransaction tx, Func<TransactionReceipt> apply)
        {
            TransactionReceipt receipt = null;
            Action rollback = null;
            if (tx.Kind == Request.Buy)
            {
                // Stock is already reserved; do not deduct it again.
                EconomyState state = State;
                Action restore = state.ReceiptCheckpoint();
                Action restoreMarket = state.MarketSaleCheckpoint(tx.Prefab);
                rollback = () =>
                {
                    restore();
                    restoreMarket();
                };
            }
            if (!TryPersist(() => receipt = apply(), rollback))
            {
                CancelReservation(tx);
                Reject(tx.Peer, tx.Token, "Economy change could not be saved. No change committed.");
                return;
            }
            SendTransactionReceipt(tx.Peer, receipt);
            if (tx.Postage > 0)
            {
                SendState(tx.Peer, tx.Token);
            }
        }

        private void CommitMerchantRequest(long sender, long token, ZNetPeer peer)
        {
            var existing = State.Receipt(peer.m_playerID, token);
            if (existing != null)
            {
                SendTransactionReceipt(sender, existing);
                return;
            }
            if (!_pending.TryGetValue(sender, out var tx) || tx.Token != token || tx.Player != peer.m_playerID)
            {
                Reject(sender, token, "Transaction expired. Reopen the merchant.");
                return;
            }
            if (tx.Expires < DateTime.UtcNow.Ticks)
            {
                CancelReservation(tx);
                _pending.Remove(sender);
                Reject(sender, token, "Transaction expired. Reopen the merchant.");
                return;
            }
            _pending.Remove(sender); // at-most-once server commit
            if (tx.Free && !ServerAllowsAdminTest(peer))
            {
                CancelReservation(tx);
                Reject(sender, token, "Restriction override authorization changed. Review the transaction.");
                return;
            }
            if (tx.ViaMailbox && MailLocations.CheckAccess(State, tx.Merchant, peer, tx.Free) != null)
            {
                CancelReservation(tx);
                Reject(sender, token, "Mailbox access changed; materials returned.");
                return;
            }
            if (!tx.ViaMailbox && tx.Postage == 0 && MerchantAccess.IsDirect(tx.Kind) && !MerchantAccess.CanInteract(peer, tx.Merchant, tx.Kind))
            {
                CancelReservation(tx);
                Reject(sender, token, "Merchant is too far away; payment returned.");
                return;
            }
            if (tx.Postage > 0 && (!ValidatePostalRequest(peer, tx.Merchant, tx.Postage, out _) || !CanQueueMail(tx.Player)))
            {
                CancelReservation(tx);
                Reject(sender, token, "Postage changed or mailbox full; payment returned.");
                return;
            }
            if (tx.Kind == Request.MailCart)
            {
                CommitOutcome(tx, () =>
                {
                    CompleteMailCart(tx.Player, tx.Cart, tx.Coins, tx.Free);
                    return RecordReceipt(tx);
                });
            }
            else if (tx.Kind == Request.Buy)
            {
                CommitOutcome(tx, () =>
                {
                    if (!tx.Free)
                    {

                        State.RecordShopSale(tx.Merchant, tx.Prefab, tx.Quantity);
                    }

                    return RecordReceipt(tx, tx.Prefab, tx.Quantity, tx.Free ? 0 : tx.Coins, new[] { tx.Prefab }, new[] { tx.Quantity });
                });
            }
            else if (tx.Kind == Request.AdjustUpgrade)
            {
                MerchantState m = State.FindMerchant(tx.Merchant);
                bool valid = UpgradeContributions.Validate(State, m, tx.Player, tx.Tier, tx.Items, tx.Amounts, tx.Free);
                if ((tx.Free && !ServerAllowsAdminTest(peer)) || !valid)
                {
                    Reject(sender, token, "Contribution records changed; materials returned.");
                    return;
                }
                CommitOutcome(tx, () =>
                {
                    int[] refunds = UpgradeContributions.Apply(State, m, tx.Player, tx.Items, tx.Amounts, tx.Free);
                    return RecordReceipt(tx, items: tx.Items, amounts: refunds);
                });
            }
            else if (tx.Kind == Request.DepositCommission)
            {
                bool adminTest = ServerAllowsAdminTest(peer);
                var assignment = ActivePurchaseCommission(tx.Merchant, tx.Player, DateTime.UtcNow.Ticks, adminTest);
                var contract = BountyCatalog.FromAssignment(assignment);
                if (tx.Free != adminTest || !BountyOffer.Matches(contract, tx.ContractFingerprint) ||
                    !BountyValidation.CanAdjustDeposit(assignment, contract, tx.Amounts, tx.Free) || !contract.Items.Select(i => i.Prefab).SequenceEqual(tx.Items))
                {
                    RejectChangedCommission(sender, token, tx.Merchant);
                    return;
                }
                CommitOutcome(tx, () =>
                {
                    int[] refunds = State.AdjustDeposit(assignment, contract, tx.Amounts, peer.m_playerName, tx.Free);
                    return RecordReceipt(tx, items: tx.Items, amounts: refunds);
                });
            }
            else if (tx.Kind == Request.Trade)
            {
                bool adminTest = ServerAllowsAdminTest(peer);
                AssignedContract assignment = ActivePurchaseCommission(tx.Merchant, tx.Player, DateTime.UtcNow.Ticks, adminTest);
                BountySpec contract = BountyCatalog.FromAssignment(assignment);
                if (!BountyOffer.Matches(contract, tx.ContractFingerprint) ||
                    !BountyValidation.HasExactPayment(assignment, contract, tx.Amounts) || tx.Amounts.Any(n => n != 0) ||
                    !contract.Items.Select(i => i.Prefab).SequenceEqual(tx.Items))
                {
                    RejectChangedCommission(sender, token, tx.Merchant);
                    return;
                }
                if (tx.Free != adminTest)
                {
                    Reject(sender, token, "Admin test authorization changed. Review the bounty.");
                    return;
                }
                CommitOutcome(tx, () =>
                {
                    BountySpec payout = BountyOffer.Copy(contract);
                    State.SettleBounty(assignment, payout, peer.m_playerName, tx.Free, DateTime.UtcNow.Ticks);
                    if (tx.Postage > 0)
                    {
                        QueueMail(tx.Player, BountyOffer.AllRewards(payout), adminTest);
                    }
                    return RecordReceipt(tx, "", payout.Grand ? 1 : 0, tx.Postage > 0 ? 0 : payout.RewardCoins,
                        tx.Postage > 0 ? Array.Empty<string>() : payout.RewardItems.Select(r => r.Prefab).ToArray(),
                        tx.Postage > 0 ? Array.Empty<int>() : payout.RewardItems.Select(r => r.Amount).ToArray());
                });
            }
        }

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
            {
                return;
            }

            foreach (MailItem item in reservation.Items)
            {
                BuyListing listing = MerchantBuyCatalog.Find(reservation.Merchant, item.Prefab);
                if (listing == null)
                {
                    continue;
                }

                State.SetStock(listing.Merchant, listing.Prefab, (int)Math.Min(
                    State.StockCapacity(listing.Merchant, listing.Prefab, listing.BaseStock),
                    (long)State.Stock(listing.Merchant, listing.Prefab, listing.BaseStock) + item.Amount));
            }
        }

        private void CancelReservation(PendingMerchantTransaction tx)
        {
            var reservation = State.Reservation(tx.Player, tx.Token);
            if (reservation == null)
            {
                return;
            }

            ReleaseReservation(reservation);
            State.RemoveReservation(tx.Player, tx.Token);
            Save();
        }

        private bool RestoreAbandonedReservations()
        {
            var reservations = State.StockReservations;
            if (reservations.Length == 0)
            {

                return false;
            }

            foreach (var reservation in reservations)
            {

                if (reservation != null)
                {
                    ReleaseReservation(reservation);
                }
            }

            State.ClearReservations();
            return true;
        }

        private TransactionReceipt RecordReceipt(PendingMerchantTransaction tx, string prefab = "", int count = 0,
            int coins = 0, string[] items = null, int[] amounts = null)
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
                Items = items ?? Array.Empty<string>(),
                Amounts = amounts ?? Array.Empty<int>()
            };
            State.RemoveReservation(tx.Player, tx.Token);
            State.AddReceipt(receipt);
            return receipt;
        }

        private void SendTransactionReceipt(long peer, TransactionReceipt receipt)
        {
            if (Protocol.ReadRequest(receipt.Kind) == Request.MailCart)
            {
                Respond(peer, Reply.MailSent, receipt.Token);
            }
            else
            {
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
        }

        // Replays the saved result of a transaction instead of charging again.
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
            {
                return true;
            }

            State.RemoveReceipt(player, token);
            // Receipts are excluded from snapshots, so acknowledging one changes no visible state.
            if (SaveJournal())
            {

                return true;
            }

            State.AddReceipt(receipt);
            return false;
        }

        private void AcknowledgeTransaction(long peer, long player, long token)
        {
            if (AcknowledgeReceipt(player, token))
            {

                Respond(peer, Reply.TxAcked, token);
            }
        }
    }
}
