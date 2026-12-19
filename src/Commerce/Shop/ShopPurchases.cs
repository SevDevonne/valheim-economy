using System;
using UnityEngine;

namespace ValeriusYAMM
{
    internal enum PurchaseStatus
    {
        Waiting, InvalidListing, NotOffered, BountyReserved, OutOfStock, QuantityTooLarge, MissingCoins, InsufficientCoins, Ready
    }

    public partial class Plugin
    {
        private static string PurchaseMessage(PurchaseStatus status)
        {
            switch (status)
            {
                case PurchaseStatus.Waiting:
                    return "Waiting for server economy state.";
                case PurchaseStatus.InvalidListing:
                    return "Invalid or unavailable listing.";
                case PurchaseStatus.NotOffered:
                    return "Item not offered this refresh.";
                case PurchaseStatus.BountyReserved:
                    return "Requested by your current bounty. Temporarily unavailable.";
                case PurchaseStatus.OutOfStock:
                    return "OUT OF STOCK: Restocks hourly.";
                case PurchaseStatus.QuantityTooLarge:
                    return "Quantity too large.";
                case PurchaseStatus.MissingCoins:
                    return "Coins item unavailable.";
                case PurchaseStatus.InsufficientCoins:
                    return "Not enough Coins.";
                case PurchaseStatus.Ready:
                    return "Ready to purchase.";
                default:
                    throw new ArgumentOutOfRangeException(nameof(status));
            }
        }

        private bool TryPreparePurchase(PendingMerchantTransaction tx, string prefab, int count, int[] amounts)
        {
            BuyListing listing = MerchantBuyCatalog.Find(tx.Merchant, prefab);
            PurchaseStatus status = ValidateOrder(listing, count, tx.Player, tx.Free, out int unit);
            if (status != PurchaseStatus.Ready)
            {
                string message = status switch
                {
                    PurchaseStatus.BountyReserved => "Requested by your current bounty. Temporarily unavailable.",
                    PurchaseStatus.OutOfStock => "OUT OF STOCK.",
                    _ => "Item unavailable."
                };
                Reject(tx.Peer, tx.Token, message);
                return false;
            }
            int stock = State.Stock(tx.Merchant, prefab, listing.BaseStock);
            if (amounts.Length != 1 || amounts[0] != unit)
            {
                Reject(tx.Peer, tx.Token, "Prices changed. Review your cart.");
                return false;
            }
            long price = (long)unit * count;
            if (price <= 0 || price > int.MaxValue)
            {
                Reject(tx.Peer, tx.Token, "Invalid price.");
                return false;
            }
            tx.Prefab = prefab;
            tx.Quantity = count;
            tx.Coins = (int)price;
            tx.StockEpoch = State.NextGlobalOfferRefreshUtcTicks;
            tx.Items = new[] { Prefabs.Coins };
            tx.Amounts = new[] { (int)price };
            State.SetStock(tx.Merchant, prefab, stock - count);
            return true;
        }

        private bool MatchesPurchasePayment(string[] items, int[] amounts, long expected)
        {
            if (items.Length == 0)
            {
                return RestrictionsRemoved && amounts.Length == 0;
            }
            return items.Length == 1 && amounts.Length == 1 &&
                items[0] == Prefabs.Coins && amounts[0] == expected;
        }

        private void StartCartCheckout()
        {
            if (CheckoutBusy)
            {
                return;
            }

            _navigation.Set(MenuDialog.Cart, false);
            if (_cartOrders.Count == 0 || (!RestrictionsRemoved && _cartTotal + Postage > InventoryAmount(Prefabs.Coins)))
            {
                _menuUpdatePending = true;
                return;
            }
            if (MailMode)
            {
                StartMailCheckout();
                return;
            }
            if (!CanFitCart(_cartOrders)) { BuyFeedback(InventorySpaceMessage); _menuUpdatePending = true; return; }
            _cartIndex = 0;
            _cartActive = true;
            _cartAwaiting = false;
            AdvanceCartCheckout();
        }

        // Processes one order at a time, waiting for remote replies.
        private void AdvanceCartCheckout()
        {
            while (_cartActive && !_cartAwaiting && _cartIndex < _cartOrders.Count)
            {
                CartOrder order = _cartOrders[_cartIndex];
                if (!ExecutePurchase(order.Listing, order.Quantity, order.UnitPrice))
                {
                    StopCartCheckout();
                    return;
                }
                if (RemoteClient)
                {
                    _cartAwaiting = true;
                    _cartRequestToken = _requestSequence;
                    return;
                }
                _shopAmounts[order.Listing.Key] = 0;
                _cartIndex++;
            }
            if (!_cartActive || _cartIndex < _cartOrders.Count)
            {
                return;
            }

            BuyFeedback("Cart purchase complete.", false);
            StopCartCheckout();
        }

        private void CartPurchaseComplete(long token, string prefab, bool delivered)
        {
            if (!_cartAwaiting || token != _cartRequestToken)
            {
                return;
            }

            _cartAwaiting = false;
            if (_cartIndex < _cartOrders.Count)
            {
                CartOrder order = _cartOrders[_cartIndex];
                if (order.Listing.Prefab != prefab)
                {
                    BuyFeedback("Cart response does not match the selected item.");
                    StopCartCheckout();
                    return;
                }
                if (!delivered)
                {
                    BuyFeedback("An item could not be delivered. Stop checkout and contact the server admin.");
                    StopCartCheckout();
                    return;
                }
                _shopAmounts[order.Listing.Key] = 0;
                _cartIndex++;
            }
            if (_cartActive)
            {
                if (_paymentJournal != null)
                {
                    _resumeCartAfterRecovery = true;
                }
                else
                {
                    AdvanceCartCheckout();
                }
            }
            else
            {
                StopCartCheckout();
            }

            _menuUpdatePending = true;
        }

        private void CartPurchaseError(long token)
        {
            if (!_cartAwaiting || token != _cartRequestToken)
            {
                return;
            }

            StopCartCheckout();
        }

        private void StopCartCheckout()
        {
            _cartActive = false;
            _cartAwaiting = false;
            _cartOrders.Clear();
            _cartIndex = 0;
            _menuUpdatePending = true;
        }

        // Stops checkout without losing data needed by a pending reply.
        private void CancelCart()
        {
            _navigation.Set(MenuDialog.Cart, false);
            _cartActive = false;
            if (!_cartAwaiting && _mailCartToken == 0)
            {
                _cartOrders.Clear();
                _cartIndex = 0;
            }
            _menuUpdatePending = true;
        }

        // Commits stock, spending and the purchase receipt together.
        private bool PersistPurchase(BuyListing listing, TransactionReceipt receipt)
        {
            if (ZNet.instance == null || RemoteClient || !World.IsHost(WorldUid))
            {

                return false;
            }

            Action restore = State.PurchaseCheckpoint(listing.Merchant, listing.Prefab);
            return XmlFiles.Commit(() =>
            {
                int remaining = State.Stock(listing.Merchant, listing.Prefab, listing.BaseStock);
                State.SetStock(listing.Merchant, listing.Prefab, remaining - receipt.Count);
                if (!RestrictionsRemoved)
                {
                    State.RecordShopSale(listing.Merchant, listing.Prefab, receipt.Count);
                }

                State.AddReceipt(receipt);
            }, Save, () =>
            {
                State.RemoveReceipt(receipt.Player, receipt.Token);
                restore();
                _menuUpdatePending = true;
            });
        }

        private string _buyFeedback;
        private const float ErrorFeedbackSeconds = 2f;
        private const float SuccessFeedbackSeconds = 4.5f;
        private float _buyFeedbackUntil;
        private bool _buyError;

        private void BuyFeedback(string message, bool error = true)
        {
            _buyFeedback = message;
            _buyError = error;
            _buyFeedbackUntil = Time.unscaledTime + (error ? ErrorFeedbackSeconds : SuccessFeedbackSeconds);
        }

        private bool CanBuyHere => State != null && Player.m_localPlayer != null && ZNet.instance != null;

        private void EnsurePlayerCommissionAssignments()
        {
            if (!CanBuyHere || RemoteClient)
            {
                return;
            }

            if (BountyOffers.RefreshOffers(State, Player.m_localPlayer.GetPlayerID(), ContractCooldownMinutes.Value, requireRefreshSchedule: true, restrictionsRemoved: RestrictionsRemoved))
            {
                Save();
            }
        }

        private bool ItemRequestedByCurrentCommission(string merchant, string prefab)
        {
            return State != null && Player.m_localPlayer != null &&
                ItemRequestedByActiveCommission(merchant, Player.m_localPlayer.GetPlayerID(), prefab, RestrictionsRemoved);
        }

        private PurchaseStatus CheckPurchase(BuyListing listing, int quantity, out int unitPrice)
        {
            unitPrice = 0;
            if (!CanBuyHere)
            {

                return PurchaseStatus.Waiting;
            }

            if (listing == null || listing.Merchant != _merchant || quantity <= 0 ||
                !MerchantBuyCatalog.IsRegistered(listing))
            {

                return PurchaseStatus.InvalidListing;
            }

            int level = State.Tier(_merchant);
            if (!MerchantBuyCatalog.IsUnlocked(listing, level, State))
            {

                return PurchaseStatus.NotOffered;
            }

            if (ItemRequestedByCurrentCommission(listing.Merchant, listing.Prefab))
            {

                return PurchaseStatus.BountyReserved;
            }

            if (State.AvailableStock(listing.Merchant, listing.Prefab, listing.BaseStock) < quantity)
            {

                return PurchaseStatus.OutOfStock;
            }

            unitPrice = MerchantBuyCatalog.DiscountedUnitPrice(listing, level, State);
            long cost = (long)unitPrice * quantity;
            if (cost > int.MaxValue)
            {

                return PurchaseStatus.QuantityTooLarge;
            }

            if (RestrictionsRemoved)
            {
                return PurchaseStatus.Ready;
            }

            GameObject coinPrefab = ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(Prefabs.Coins);
            ItemDrop coins = coinPrefab == null ? null : coinPrefab.GetComponent<ItemDrop>();
            if (coins == null || coins.m_itemData == null)
            {

                return PurchaseStatus.MissingCoins;
            }

            if (CountLocal(Player.m_localPlayer.GetInventory(), coins.m_itemData.m_shared.m_name) < cost)
            {

                return PurchaseStatus.InsufficientCoins;
            }

            return PurchaseStatus.Ready;
        }

        private PurchaseStatus ValidateOrder(BuyListing listing, int quantity, long player, bool unrestricted, out int unit)
        {
            unit = 0;
            if (listing == null || quantity <= 0 || quantity > TransferLimits.MaximumCartQuantity ||
                !MerchantBuyCatalog.IsRegistered(listing) || listing.BaseStock <= 0)
            {
                return PurchaseStatus.InvalidListing;
            }

            int tier = State.Tier(listing.Merchant);
            if (!MerchantBuyCatalog.IsUnlocked(listing, tier, State))
            {
                return PurchaseStatus.NotOffered;
            }
            if (ItemRequestedByActiveCommission(listing.Merchant, player, listing.Prefab, unrestricted))
            {
                return PurchaseStatus.BountyReserved;
            }
            if (State.AvailableStock(listing.Merchant, listing.Prefab, listing.BaseStock) < quantity)
            {
                return PurchaseStatus.OutOfStock;
            }

            unit = MerchantBuyCatalog.DiscountedUnitPrice(listing, tier, State);
            return PurchaseStatus.Ready;
        }

        private bool CanFitCart(System.Collections.Generic.IEnumerable<CartOrder> orders) => MailMode || CanFitInventoryChanges(
            System.Linq.Enumerable.SelectMany(orders, order => new[]
            {
                new System.Collections.Generic.KeyValuePair<string, long>(Prefabs.Coins, RestrictionsRemoved ? 0 : -(long)order.UnitPrice * order.Quantity),
                new System.Collections.Generic.KeyValuePair<string, long>(order.Listing.Prefab, order.Quantity)
            }));

        private bool ExecutePurchase(BuyListing listing, int count, int expectedUnit)
        {

            EnsurePlayerCommissionAssignments();
            PurchaseStatus status = CheckPurchase(listing, count, out int unit);
            if (status != PurchaseStatus.Ready)
            {
                BuyFeedback(PurchaseMessage(status));
                return false;
            }
            if (unit != expectedUnit)
            {
                BuyFeedback("Prices changed. Review your cart.");
                return false;
            }
            if (!CanFitCart(new[] { new CartOrder { Listing = listing, Quantity = count, UnitPrice = unit } }))
            { BuyFeedback(InventorySpaceMessage); return false; }
            if (RemoteClient)
            {
                if (!NetworkReady)
                {
                    BuyFeedback(PurchaseMessage(PurchaseStatus.Waiting));
                    return false;
                }
                SendMerchantRequest(Request.Buy, listing.Merchant, listing.Prefab, count, new[] { expectedUnit });
                BuyFeedback("Purchase submitted to server.", false);
                return true;
            }
            int price = RestrictionsRemoved ? 0 : checked(unit * count);
            HostPurchaseStatus result = PurchaseHost(listing, count, price);
            if (result == HostPurchaseStatus.Delivered)
            {
                BuyFeedback("Purchased " + count + " × " + listing.Prefab + " for " + price + " Coins.", false);
            }
            else
            {

                BuyFeedback(HostPurchaseMessage(result));
            }

            return result == HostPurchaseStatus.Delivered;
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.IO;
    using global::System;

    internal enum HostPurchaseStatus
    {
        Pending, Delivered, Refunded, PaymentChanged, Blocked
    }

    public partial class Plugin
    {
        private PaymentJournal _hostPurchase;
        private bool _hostPurchaseLoaded;
        private bool _hostPurchaseBlocked;
        private float _nextHostRecovery;
        private string HostPurchasePath => Path.Combine(WorldStorage.Root, "purchase_" + _mailWorld + "_" + _mailPlayer + ".xml");

        private bool HasHostContext => ZNet.instance != null && ZNet.instance.IsServer() &&
            _mailWorld != 0 && _mailWorld == WorldUid && World.IsHost(_mailWorld) &&
            Player.m_localPlayer != null && _mailPlayer != 0 && _mailPlayer == Player.m_localPlayer.GetPlayerID();

        private void ResetHostPurchase()
        {
            _hostPurchase = null;
            _hostPurchaseLoaded = false;
            _hostPurchaseBlocked = false;
            _nextHostRecovery = 0f;
        }

        // Loads unfinished payments and blocks unsafe recovery across sessions.
        private bool LoadHostPurchase()
        {
            if (!HasHostContext || _hostPurchaseBlocked)
            {
                return false;
            }

            if (_hostPurchaseLoaded)
            {

                return true;
            }

            _hostPurchaseLoaded = true;
            try
            {
                if (!File.Exists(HostPurchasePath))
                {

                    return true;
                }

                _hostPurchase = XmlFiles.Read<PaymentJournal>(HostPurchasePath, PaymentXml);
                if (_hostPurchase.Shopkeeper &&
                    (_hostPurchase.Status == PaymentStage.Paid || _hostPurchase.Status == PaymentStage.Applied)) return true;
                // Valheim saves inventory and drops separately from the economy.
                // Old journals cannot prove which changes were saved.
                BlockHostPurchase();
                return false;
            }
            catch (Exception error)
            {
                _hostPurchaseBlocked = true;
                Log.LogError(string.Format("Could not read the payment recovery file: {0}", error));
                return false;
            }
        }

        private void BlockHostPurchase()
        {
            _hostPurchaseBlocked = true;
            Log.LogWarning(string.Format("A purchase was interrupted. Check the saved trade and character inventory before changing the recovery file at {0} (step {1}). Repeating the purchase automatically could lose or duplicate items.", HostPurchasePath, _hostPurchase?.Stage));
        }

        private HostPurchaseStatus PurchaseHost(BuyListing listing, int quantity, int price)
        {
            if (!HasHostContext)
            {
                return HostPurchaseStatus.Pending;
            }

            if (!LoadHostPurchase())
            {
                return HostPurchaseStatus.Blocked;
            }

            if (_hostPurchase != null || World.SavePending)
            {

                return HostPurchaseStatus.Pending;
            }

            _requestSequence = Math.Max(_requestSequence, DateTime.UtcNow.Ticks);
            long token = ++_requestSequence;
            while (State.Receipt(_mailPlayer, token) != null)
            {
                token = ++_requestSequence;
            }

            _hostPurchase = new PaymentJournal
            {
                Token = token,
                Status = PaymentStage.TakingPayment,
                Prefabs = price == 0 ? Array.Empty<string>() : new[] { Prefabs.Coins },
                Amounts = price == 0 ? Array.Empty<int>() : new[] { price }
            };
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
            {
                return HostPurchaseStatus.Blocked;
            }

            PaymentResult payment = TakePayment(_hostPurchase.Prefabs, _hostPurchase.Amounts);
            if (payment == PaymentResult.Interrupted)
            {
                BlockHostPurchase();
                return HostPurchaseStatus.Blocked;
            }
            if (payment == PaymentResult.Changed)
            {
                return DeletePayment(HostPurchasePath, ref _hostPurchase, ref _hostPurchaseBlocked)
                    ? HostPurchaseStatus.PaymentChanged : HostPurchaseStatus.Blocked;
            }

            _hostPurchase.Status = PaymentStage.Paid;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
            {

                return HostPurchaseStatus.Blocked;
            }

            var receipt = new TransactionReceipt
            {
                Player = _mailPlayer,
                Token = token,
                Kind = Protocol.Name(Request.Buy),
                Merchant = listing.Merchant,
                Prefab = listing.Prefab,
                Count = quantity,
                Coins = price,
                Items = new[] { listing.Prefab },
                Amounts = new[] { quantity }
            };
            try
            {
                if (!PersistPurchase(listing, receipt))
                {
                    // Save the rollback before refunding payment.
                    return World.SavePending ? HostPurchaseStatus.Pending : FinishHostPurchase();
                }
            }
            catch (Exception error)
            {
                BlockHostPurchase();
                Log.LogError(string.Format("Could not save the merchant transaction: {0}", error));
                return HostPurchaseStatus.Blocked;
            }
            return FinishHostPurchase();
        }

        private void RecoverHostPurchase()
        {
            if (!LoadHostPurchase() || _hostPurchase == null || World.SavePending ||
                Time.unscaledTime < _nextHostRecovery)
            {
                return;
            }

            _nextHostRecovery = Time.unscaledTime + PaymentRecoverySeconds;
            if (_hostPurchase.Status == PaymentStage.Applied)
            {
                AcknowledgeHostPurchase();
                return;
            }
            HostPurchaseStatus status = FinishHostPurchase();
            if (status == HostPurchaseStatus.Refunded || status == HostPurchaseStatus.Delivered)
            {
                BuyFeedback(status == HostPurchaseStatus.Delivered ? "Pending purchase delivered." : PaymentReturned,
                    status != HostPurchaseStatus.Delivered);
                _menuUpdatePending = true;
            }
        }

        // Delivers a committed purchase or refunds payment if no receipt exists.
        private HostPurchaseStatus FinishHostPurchase()
        {
            if (!HasHostContext || World.SavePending || _hostPurchase == null)
            {
                return HostPurchaseStatus.Pending;
            }

            if (_hostPurchaseBlocked || _hostPurchase.Status != PaymentStage.Paid)
            {

                return HostPurchaseStatus.Blocked;
            }

            if (_hostPurchase.Shopkeeper) return FinishHostShopkeeper(State.Receipt(_mailPlayer, _hostPurchase.Token));

            int paidCoins = _hostPurchase.Amounts.Length == 0 ? 0 : _hostPurchase.Amounts[0];
            TransactionReceipt receipt = State.Receipt(_mailPlayer, _hostPurchase.Token);
            if (receipt != null && (Protocol.ReadRequest(receipt.Kind) != Request.Buy || receipt.Coins != paidCoins ||
                string.IsNullOrEmpty(receipt.Prefab) || receipt.Count <= 0))
            {
                BlockHostPurchase();
                return HostPurchaseStatus.Blocked;
            }

            string prefab = receipt == null ? Prefabs.Coins : receipt.Prefab;
            int quantity = receipt == null ? paidCoins : receipt.Count;
            if (!Compatibility.Registered(prefab) || Player.m_localPlayer.GetInventory() == null)
            {
                return HostPurchaseStatus.Pending;
            }

            _hostPurchase.Status = PaymentStage.ApplyingOutcome;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
            {
                return HostPurchaseStatus.Blocked;
            }

            try
            {
                if (quantity > 0 && !DeliverReward(Player.m_localPlayer, prefab, quantity))
                {
                    // False means delivery never started; keep the journal for recovery.
                    _hostPurchase.Status = PaymentStage.Paid;
                    _nextHostRecovery = Time.unscaledTime + PaymentRecoverySeconds;
                    return SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked) ? HostPurchaseStatus.Pending : HostPurchaseStatus.Blocked;
                }
            }
            catch (Exception error)
            {
                BlockHostPurchase();
                Log.LogError(string.Format("Payment was taken, but item delivery was interrupted. Check the inventory and nearby dropped items before recovering the purchase: {0}", error));
                return HostPurchaseStatus.Blocked;
            }
            _hostPurchase.Status = PaymentStage.Applied;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
            {
                return HostPurchaseStatus.Blocked;
            }

            AcknowledgeHostPurchase();
            return receipt == null ? HostPurchaseStatus.Refunded : HostPurchaseStatus.Delivered;
        }

        private void AcknowledgeHostPurchase()
        {
            if (!AcknowledgeReceipt(_mailPlayer, _hostPurchase.Token))
            {
                return;
            }

            DeletePayment(HostPurchasePath, ref _hostPurchase, ref _hostPurchaseBlocked);
        }

        private static string HostPurchaseMessage(HostPurchaseStatus status)
        {
            switch (status)
            {
                case HostPurchaseStatus.Refunded:
                    return PaymentReturned;
                case HostPurchaseStatus.PaymentChanged:
                    return PaymentChanged;
                case HostPurchaseStatus.Blocked:
                    return "Purchase recovery requires attention. Check the log before retrying.";
                default:
                    return "Purchase recovery pending. Wait for the previous transaction to finish.";
            }
        }
    }
}
