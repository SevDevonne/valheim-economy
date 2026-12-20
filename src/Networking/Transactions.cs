using System;
using System.Linq;
using System.Collections.Generic;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private static bool DeliverTransactionRewards(Player player, IEnumerable<RewardItemSpec> rewards, string failure)
        {
            bool delivered = true;
            foreach (var reward in rewards)
            {

                if (reward.Amount > 0 && !DeliverReward(player, reward))
                {
                    delivered = false;
                    Log.LogError(string.Format(failure, reward.Prefab));
                }
            }

            return delivered;
        }

        private static void TransactionPayment(PendingMerchantTransaction tx, out string[] names, out int[] amounts)
        {
            var items = new List<string>();
            var payment = new List<int>();
            if (!tx.Free)
            {
                if (tx.Kind != Request.MailCart && tx.Kind != Request.BuyCart)
                {
                    for (int i = 0; i < tx.Items.Length; i++)
                    {
                        if (tx.Amounts[i] <= 0)
                            continue;
                        items.Add(tx.Items[i]);
                        payment.Add(tx.Amounts[i]);
                    }
                }
                int fee = tx.Kind == Request.MailCart || tx.Kind == Request.BuyCart ? tx.Coins : tx.Postage;
                if (fee > 0)
                {
                    int coins = items.IndexOf(Prefabs.Coins);
                    if (coins >= 0)
                        payment[coins] += fee;
                    else
                    {
                        items.Add(Prefabs.Coins);
                        payment.Add(fee);
                    }
                }
            }
            names = items.ToArray();
            amounts = payment.ToArray();
        }

        private void PreparePendingTransaction(PendingMerchantTransaction tx)
        {
            _pending[tx.Peer] = tx;
            Respond(tx.Peer, Reply.Prepared, tx.Token, p =>
            {
                p.Write((int)tx.Kind);
                TransactionPayment(tx, out var names, out var payment);
                Packet.WriteAmounts(p, names, payment);
            });
        }

        private bool CommitOutcome(PendingMerchantTransaction tx, Func<TransactionReceipt> apply, Action onSaved = null)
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
                Reject(tx.Peer, tx.Token, SaveRejected);
                return false;
            }
            onSaved?.Invoke();
            SendTransactionReceipt(tx.Peer, receipt);
            if (tx.Postage > 0)
            {
                SendState(tx.Peer, tx.Token);
            }
            return true;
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
            if (tx.Kind == Request.Shopkeeper)
            {
                CommitShopkeeper(tx, peer);
                return;
            }
            string rejection = null;
            if (tx.Free && !ServerAllowsAdminTest(peer))
                rejection = "Restriction override authorization changed. Review the transaction.";
            else if (tx.ViaMailbox && MailboxLocations.CheckAccess(State, tx.Merchant, peer, tx.Free) != null)
                rejection = "Mailbox access changed; materials returned.";
            else if (!tx.ViaMailbox && tx.Postage == 0 && MerchantAccess.IsDirect(tx.Kind) && !MerchantAccess.CanInteract(peer, tx.Merchant, tx.Kind))
                rejection = "Merchant is too far away; payment returned.";
            else if (tx.Postage > 0 && (!ValidatePostalRequest(peer, tx.Merchant, tx.Postage, out _) || !CanQueueMail(tx.Player)))
                rejection = "Postage changed or mailbox full; payment returned.";
            if (rejection != null)
            {
                CancelReservation(tx);
                Reject(sender, token, rejection);
                return;
            }
            if (tx.Kind == Request.MailCart)
            {
                CommitOutcome(tx, () =>
                {
                    CompleteMailCart(tx.Player, tx.Cart, tx.Free);
                    return RecordReceipt(tx);
                });
            }
            else if (tx.Kind == Request.BuyCart)
            {
                CommitOutcome(tx, () => RecordCartPurchase(tx));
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
            else if (tx.Kind == Request.DepositCommission || tx.Kind == Request.Trade)
            {
                bool deposit = tx.Kind == Request.DepositCommission;
                bool adminTest = ServerAllowsAdminTest(peer);
                var assignment = ActivePurchaseCommission(tx.Merchant, tx.Player, DateTime.UtcNow.Ticks, adminTest);
                var contract = BountyCatalog.FromAssignment(assignment);
                if ((deposit && tx.Free != adminTest) ||
                    !BountyValidation.CanSubmit(assignment, contract, tx.ContractFingerprint, tx.Amounts, deposit, tx.Free) ||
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
                    if (deposit)
                    {
                        int[] refunds = State.AdjustDeposit(assignment, contract, tx.Amounts, peer.m_playerName, tx.Free);
                        return RecordReceipt(tx, items: tx.Items, amounts: refunds);
                    }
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
            int coins = 0, string[] items = null, int[] amounts = null, ShopkeeperSale[] shopkeeperSales = null,
            long previouslyCollected = 0, int remainingCoins = 0)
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
                Amounts = amounts ?? Array.Empty<int>(),
                ShopkeeperSales = shopkeeperSales,
                ShopkeeperPreviouslyCollected = shopkeeperSales == null ? 0 : previouslyCollected,
                ShopkeeperRemainingCoins = remainingCoins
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
                var p = Packet.Create(Reply.Completed, receipt.Token);
                p.Write((int)Protocol.ReadRequest(receipt.Kind));
                p.Write(receipt.Merchant);
                p.Write(receipt.Prefab);
                p.Write(receipt.Count);
                p.Write(receipt.Coins);
                Packet.WriteAmounts(p, receipt.Items, receipt.Amounts);
                if (receipt.ShopkeeperSales != null)
                {
                    p.Write(receipt.ShopkeeperPreviouslyCollected);
                    p.Write(receipt.ShopkeeperRemainingCoins);
                    WriteShopkeeperSales(p, receipt.ShopkeeperSales);
                    _snapshotRpc.SendPackage(peer, p);
                }
                else ZRoutedRpc.instance.InvokeRoutedRPC(peer, ReplyRpc, p);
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

namespace ValeriusYAMM
{
    using global::System;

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

        // Applies a host-side change and rolls it back if saving fails.
        private bool TryPersist(Action change, Action rollback = null)
        {
            if (ZNet.instance == null || RemoteClient || !World.IsHost(WorldUid))
            {

                return false;
            }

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
                    _menuUpdatePending = true;
                });
            }
            catch (Exception ex)
            {
                Log.LogError(string.Format("Could not save the merchant transaction: {0}", ex));
                return false;
            }
        }

        private const string PaymentChanged = "Inventory changed; transaction cancelled.";

        private PaymentResult TakePayment(string[] prefabs, int[] amounts)
        {
            try
            {
                return ConsumeNetworkItems(prefabs, amounts) ? PaymentResult.Paid : PaymentResult.Changed;
            }
            catch (Exception ex)
            {
                Log.LogError(string.Format("Could not take the payment from inventory: {0}", ex));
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

        // Tries to restore payment and reports whether manual recovery is needed.
        private string ReturnPayment(string[] prefabs, int[] amounts)
        {
            try
            {
                return ReturnNetworkItems(prefabs, amounts)
                    ? PaymentReturned : RefundInterrupted;
            }
            catch (Exception ex)
            {
                Log.LogError(string.Format("The trade failed, and the payment could not be returned: {0}", ex));
                return RefundInterrupted;
            }
        }
    }
}

namespace ValeriusYAMM
{
    public sealed class TransactionReceipt
    {
        public long Player
        {
            get; set;
        }
        public long Token
        {
            get; set;
        }
        public string Kind
        {
            get; set;
        }
        public string Merchant
        {
            get; set;
        }
        public string Prefab
        {
            get; set;
        }
        public int Count
        {
            get; set;
        }
        public int Coins
        {
            get; set;
        }
        public string[] Items
        {
            get; set;
        }
        public int[] Amounts
        {
            get; set;
        }

        public ShopkeeperSale[] ShopkeeperSales { get; set; }
        public long ShopkeeperPreviouslyCollected { get; set; }
        public int ShopkeeperRemainingCoins { get; set; }

        internal TransactionReceipt Copy()
        {
            var copy = (TransactionReceipt)MemberwiseClone();
            copy.Items = Items == null ? null : (string[])Items.Clone();
            copy.Amounts = Amounts == null ? null : (int[])Amounts.Clone();
            return copy;
        }
    }

    public sealed class StockReservation
    {
        public long Player
        {
            get; set;
        }
        public long Token
        {
            get; set;
        }
        public long Epoch
        {
            get; set;
        }
        public string Merchant
        {
            get; set;
        }
        public List<MailItem> Items { get; set; } = new List<MailItem>();

        internal StockReservation Copy()
        {
            var copy = (StockReservation)MemberwiseClone();
            copy.Items = Items?.Where(item => item != null).Select(item => item.Copy()).ToList() ?? new List<MailItem>();
            return copy;
        }
    }

    public partial class EconomyState
    {
        private RecordIndex<(long Player, long Token), TransactionReceipt> _receipts =
            new RecordIndex<(long Player, long Token), TransactionReceipt>(entry => (entry.Player, entry.Token));
        private RecordIndex<(long Player, long Token), StockReservation> _reservations =
            new RecordIndex<(long Player, long Token), StockReservation>(entry => (entry.Player, entry.Token));

        public TransactionReceipt[] TransactionReceipts
        {
            get => _receipts.Export(entry => entry.Copy());
            set => _receipts = RecordIndex<(long Player, long Token), TransactionReceipt>.Import(value,
                entry => (entry.Player, entry.Token), entry => entry.Copy());
        }

        public StockReservation[] StockReservations
        {
            get => _reservations.Export(entry => entry.Copy());
            set => _reservations = RecordIndex<(long Player, long Token), StockReservation>.Import(value,
                entry => (entry.Player, entry.Token), entry => entry.Copy());
        }

        internal TransactionReceipt Receipt(long player, long token) =>
            _receipts.Find((player, token));

        internal void AddReceipt(TransactionReceipt receipt) => _receipts.Add(receipt.Copy());

        internal void RemoveReceipt(long player, long token) =>
            _receipts.Remove((player, token));

        internal StockReservation Reservation(long player, long token) =>
            _reservations.Find((player, token));

        internal void AddReservation(StockReservation reservation) => _reservations.Add(reservation.Copy());

        internal void RemoveReservation(long player, long token) =>
            _reservations.Remove((player, token));

        internal void ClearReservations() => _reservations.Clear();

        internal EconomyState Checkpoint()
        {
            var copy = (EconomyState)MemberwiseClone();
            copy._contributions = _contributions.Copy(entry => entry.Copy());
            copy._stocks = _stocks.Copy(entry => entry.Copy());
            copy._leaders = _leaders.Copy(entry => entry.Copy());
            copy._completed = _completed.Copy(entry => entry);
            copy._assignments = _assignments.Copy(entry => entry.Copy());
            copy._market = _market.Copy(entry => entry.Copy());
            copy._merchants = _merchants.ToDictionary(entry => entry.Key, entry => entry.Value.Copy(), StringComparer.Ordinal);
            copy._mail = _mail.Select(entry => entry.Copy()).ToList();
            copy._claims = _claims.Copy(entry => entry);
            copy._acknowledgements = _acknowledgements.Copy(entry => entry);
            copy._shopkeeperLedgers = new Dictionary<string, ShopkeeperLedgerRecord>(_shopkeeperLedgers, StringComparer.Ordinal);
            copy._receipts = _receipts.Copy(entry => entry);
            copy._reservations = _reservations.Copy(entry => entry);
            return copy;
        }

        // A shallow copy is safe because receipt records are replaced, not edited.
        internal Action ReceiptCheckpoint()
        {
            var receipts = _receipts.Copy(entry => entry);
            var reservations = _reservations.Copy(entry => entry);
            return () =>
            {
                _receipts = receipts;
                _reservations = reservations;
            };
        }
    }
}
