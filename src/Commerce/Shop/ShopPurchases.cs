using System;
using System.Linq;
using System.Collections.Generic;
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

        private bool TryPrepareCart(PendingMerchantTransaction tx, int postage, string prefab, int[] amounts)
        {
            if (!TryPurchaseCart(tx.Merchant, tx.Player, prefab.Split('|'), amounts, postage, tx.Free, tx.Kind == Request.MailCart, out var orders, out int total))
            {
                Reject(tx.Peer, tx.Token, "Cart or stock changed. Review purchase.");
                return false;
            }
            tx.Coins = total;
            tx.Cart = orders;
            tx.StockEpoch = State.NextGlobalOfferRefreshUtcTicks;
            return true;
        }

        private bool TryPurchaseCart(string merchant, long player, string[] names, int[] input, int fee,
            bool test, bool postal, out CartOrder[] orders, out int total)
        {
            orders = null;
            total = 0;
            if ((postal && !CanQueueMail(player)) || input.Length != names.Length * 2)
                return false;

            int[] quantities = names.Select((name, i) => input[i * 2]).ToArray();
            int[] prices = names.Select((name, i) => input[i * 2 + 1]).ToArray();
            if (!TryCartQuote(names, quantities, prices,
                postal ? TransferLimits.MaximumItemTypes : TransferLimits.MaximumMerchantCartTypes,
                TransferLimits.MaximumCartQuantity, int.MaxValue, out long price))
                return false;

            price += fee;
            if (price > (postal ? TransferLimits.MaximumItemAmount : int.MaxValue))
                return false;

            var cart = new List<CartOrder>();
            for (int i = 0; i < names.Length; i++)
            {
                BuyListing listing = MerchantBuyCatalog.Find(merchant, names[i]);
                if (ValidateOrder(listing, quantities[i], player, test, out int unit) != PurchaseStatus.Ready ||
                    prices[i] != unit)
                    return false;

                cart.Add(new CartOrder { Listing = listing, Quantity = quantities[i], UnitPrice = unit });
            }
            orders = cart.ToArray();
            total = (int)price;
            return true;
        }

        private void ReserveCartStock(IEnumerable<CartOrder> orders)
        {
            foreach (var order in orders)
            {
                State.SetStock(order.Listing.Merchant, order.Listing.Prefab,
                    State.Stock(order.Listing.Merchant, order.Listing.Prefab, order.Listing.BaseStock) - order.Quantity);
            }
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

        private bool MatchesCartPayment(string[] items, int[] amounts) =>
            MatchesPurchasePayment(items, amounts, _cartTotal) &&
            (items.Length == 0) == RestrictionsRemoved;

        private void StartCartCheckout()
        {
            if (CheckoutBusy || !CanBuyHere)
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
            EnsurePlayerCommissionAssignments();
            string[] names = _cartOrders.Select(o => o.Listing.Prefab).ToArray();
            int[] amounts = _cartOrders.SelectMany(o => new[] { o.Quantity, o.UnitPrice }).ToArray();
            if (names.Length > TransferLimits.MaximumMerchantCartTypes || _cartTotal > int.MaxValue)
            {
                BuyFeedback("Cart is too large. Split your order.");
                return;
            }
            if (RemoteClient)
            {
                if (!NetworkReady || WorldUid == 0 || !_paymentLoaded || _paymentBlocked || _paymentJournal != null)
                {
                    BuyFeedback("Previous transaction pending or network unavailable.");
                    return;
                }
                _cartActive = _cartAwaiting = true;
                _cartRequestToken = ++_requestSequence;
                _cartDeadline = Time.unscaledTime + 35f;
                SendRequestPacket(Request.BuyCart, _cartRequestToken, _merchant, string.Join("|", names), 0, amounts);
                BuyFeedback("Cart submitted to server.", false);
                return;
            }

            if (!TryPurchaseCart(_merchant, Player.m_localPlayer.GetPlayerID(), names, amounts, 0,
                RestrictionsRemoved, false, out var orders, out int total))
            {
                BuyFeedback("Cart or stock changed. Review purchase.");
                return;
            }
            HostPurchaseStatus result = PurchaseHostCart(orders, RestrictionsRemoved ? 0 : total);
            if (result == HostPurchaseStatus.Delivered)
                FinishCartPurchase();
            else
            {
                if (result != HostPurchaseStatus.Pending) StopCartCheckout();
                BuyFeedback(HostPurchaseMessage(result));
            }
        }

        private void FinishCartPurchase()
        {
            foreach (CartOrder order in _cartOrders)
                _shopAmounts[order.Listing.Key] = 0;
            BuyFeedback("Cart purchase complete.", false);
            StopCartCheckout();
        }

        private void CartPurchaseError(long token)
        {
            if (_cartAwaiting && token == _cartRequestToken)
                StopCartCheckout();
        }

        private void StopCartCheckout()
        {
            _cartActive = false;
            _cartAwaiting = false;
            _cartRequestToken = 0;
            _cartOrders.Clear();
            _menuUpdatePending = true;
        }

        // Keep the submitted cart available until its payment outcome is known.
        private void CancelCart()
        {
            _navigation.Set(MenuDialog.Cart, false);
            _cartActive = false;
            if (!_cartAwaiting && _mailCartToken == 0)
                _cartOrders.Clear();
            _menuUpdatePending = true;
        }

        private TransactionReceipt RecordCartPurchase(PendingMerchantTransaction tx)
        {
            if (!tx.Free)
            {
                foreach (CartOrder order in tx.Cart)
                    State.RecordShopSale(tx.Merchant, order.Listing.Prefab, order.Quantity);
            }
            return RecordReceipt(tx, coins: tx.Free ? 0 : tx.Coins,
                items: tx.Cart.Select(o => o.Listing.Prefab).ToArray(),
                amounts: tx.Cart.Select(o => o.Quantity).ToArray());
        }

        private static bool ValidPurchaseBatch(string[] items, int[] amounts, int maxTypes, int maxAmount,
            bool allowEmpty = false)
        {
            return items != null && amounts != null && (allowEmpty || items.Length > 0) &&
                items.Length <= maxTypes && items.Length == amounts.Length &&
                items.Distinct(StringComparer.Ordinal).Count() == items.Length &&
                items.All(name => !string.IsNullOrEmpty(name)) &&
                amounts.All(amount => amount > 0 && amount <= maxAmount);
        }

        private static bool TryCartQuote(string[] items, int[] amounts, int[] prices,
            int maxTypes, int maxQuantity, int maxPrice, out long total)
        {
            total = 0;
            if (!ValidPurchaseBatch(items, amounts, maxTypes, maxQuantity) ||
                items.Any(name => name.Length > 100) || prices == null || prices.Length != items.Length)
                return false;

            for (int i = 0; i < prices.Length; i++)
            {
                if (prices[i] <= 0 || prices[i] > maxPrice) return false;
                total += (long)amounts[i] * prices[i];
            }
            return true;
        }

        private static bool ValidCartOutcome(string[] items, int[] amounts) =>
            ValidPurchaseBatch(items, amounts, TransferLimits.MaximumMerchantCartTypes, TransferLimits.MaximumCartQuantity);

        private static bool CanDeliverCart(string[] items) =>
            Player.m_localPlayer?.GetInventory() != null && items.All(name => CreateInventoryTemplate(name) != null);

        // Shopkeepers require inventory space; ordinary merchants may drop overflow.
        // A partial delivery must never be retried automatically.
        private static bool DeliverPurchaseItems(string[] items, int[] amounts, bool shopkeeper)
        {
            try
            {
                if (shopkeeper && !CanReceiveShopkeeper(items, amounts)) return false;
                for (int i = 0; i < items.Length; i++)
                    if (DeliverItems(Player.m_localPlayer, items[i], amounts[i], dropOverflow: !shopkeeper) != amounts[i])
                        return false;
                return true;
            }
            catch (Exception error)
            {
                Log.LogError("Purchase delivery interrupted: " + error);
                return false;
            }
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

        private bool CanFitCart(IEnumerable<CartOrder> orders) => MailMode || CanFitDirectCart(orders, RestrictionsRemoved);

        private static bool CanFitDirectCart(IEnumerable<CartOrder> orders, bool free) => CanFitInventoryChanges(
            new[] { new KeyValuePair<string, long>(Prefabs.Coins,
                free ? 0 : -orders.Sum(order => (long)order.UnitPrice * order.Quantity)) }
            .Concat(orders.Select(order => new KeyValuePair<string, long>(order.Listing.Prefab, order.Quantity))));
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
                if ((_hostPurchase.Shopkeeper || _hostPurchase.MerchantCart) &&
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

        // A paid/applied journal is only durable once the corresponding character
        // inventory has been saved. Interrupted stages remain blocked for reconciliation.
        private static bool SaveTradeProfile()
        {
            try
            {
                if (Player.m_localPlayer == null || Game.instance == null ||
                    SaveSystem.HasSessionFlag(SaveSystemSessionFlags.DontSaveCharacter)) return false;
                var profile = Game.instance.GetPlayerProfile();
                if (profile == null) return false;
                profile.SavePlayerData(Player.m_localPlayer);
                return profile.Save();
            }
            catch (Exception ex) { Log.LogError("Could not save the player character after a merchant trade: " + ex); return false; }
        }

        // Persist character changes before advancing the recovery journal.
        private bool SaveHostPurchaseStage(PaymentStage stage, bool inventoryChanged)
        {
            if (inventoryChanged && !SaveTradeProfile())
            {
                BlockHostPurchase();
                return false;
            }
            _hostPurchase.Status = stage;
            return SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked);
        }

        // Pending means payment is durable and ready for server-side settlement.
        private HostPurchaseStatus BeginHostPayment(long token, string[] items, int[] amounts, bool shopkeeper, bool merchantCart = false)
        {
            _hostPurchase = new PaymentJournal
            {
                Token = token, Shopkeeper = shopkeeper, MerchantCart = merchantCart, Status = PaymentStage.TakingPayment,
                Prefabs = items, Amounts = amounts
            };
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
                return HostPurchaseStatus.Blocked;

            bool inventoryChanged = amounts.Length > 0;
            PaymentResult payment = shopkeeper
                ? TakeShopkeeperPayment(items, amounts, out inventoryChanged)
                : TakePayment(items, amounts);
            if (payment == PaymentResult.Interrupted)
            {
                BlockHostPurchase();
                return HostPurchaseStatus.Blocked;
            }
            if (payment == PaymentResult.Changed)
                return DeletePayment(HostPurchasePath, ref _hostPurchase, ref _hostPurchaseBlocked)
                    ? HostPurchaseStatus.PaymentChanged : HostPurchaseStatus.Blocked;

            return SaveHostPurchaseStage(PaymentStage.Paid, inventoryChanged)
                ? HostPurchaseStatus.Pending : HostPurchaseStatus.Blocked;
        }

        private HostPurchaseStatus PurchaseHostCart(CartOrder[] orders, int price)
        {
            if (!HasHostContext) return HostPurchaseStatus.Pending;
            _requestSequence = Math.Max(_requestSequence, DateTime.UtcNow.Ticks);
            long token = ++_requestSequence;
            while (State.Receipt(_mailPlayer, token) != null)
                token = ++_requestSequence;

            var tx = new PendingMerchantTransaction
            {
                Player = _mailPlayer, Token = token, Kind = Request.BuyCart,
                Merchant = orders[0].Listing.Merchant, Cart = orders, Coins = price, Free = RestrictionsRemoved
            };
            return ExecuteHostPurchase(tx, () =>
            {
                ReserveCartStock(tx.Cart);
                return RecordCartPurchase(tx);
            });
        }

        private HostPurchaseStatus ExecuteHostPurchase(PendingMerchantTransaction tx,
            Func<TransactionReceipt> apply, Action onSaved = null)
        {
            if (!HasHostContext) return HostPurchaseStatus.Pending;
            if (!LoadHostPurchase()) return HostPurchaseStatus.Blocked;
            if (_hostPurchase != null || World.SavePending) return HostPurchaseStatus.Pending;

            bool shopkeeper = tx.Kind == Request.Shopkeeper;
            TransactionPayment(tx, out var items, out var amounts);
            HostPurchaseStatus payment = BeginHostPayment(tx.Token, items, amounts, shopkeeper,
                merchantCart: tx.Kind == Request.BuyCart);
            if (payment != HostPurchaseStatus.Pending) return payment;

            if (tx.Kind == Request.BuyCart)
            {
                _cartAwaiting = true;
                _cartRequestToken = tx.Token;
            }
            try
            {
                if (!TryPersist(() => apply()))
                {
                    // Save the rollback before refunding payment.
                    return World.SavePending ? HostPurchaseStatus.Pending : FinishHostPurchase();
                }
            }
            catch (Exception error)
            {
                BlockHostPurchase();
                Log.LogError("Could not save the merchant transaction: " + error);
                return HostPurchaseStatus.Blocked;
            }
            onSaved?.Invoke();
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
            long token = _hostPurchase.Token;
            HostPurchaseStatus status = FinishHostPurchase();
            if (status == HostPurchaseStatus.Refunded || status == HostPurchaseStatus.Delivered)
            {
                if (_cartAwaiting && token == _cartRequestToken)
                {
                    if (status == HostPurchaseStatus.Delivered) FinishCartPurchase();
                    else StopCartCheckout();
                }
                BuyFeedback(status == HostPurchaseStatus.Delivered ? "Pending purchase delivered." : PaymentReturned,
                    status != HostPurchaseStatus.Delivered);
                _menuUpdatePending = true;
            }
            else if (status == HostPurchaseStatus.Blocked && _cartAwaiting && token == _cartRequestToken)
            {
                StopCartCheckout();
                BuyFeedback(HostPurchaseMessage(status));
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

            if (_hostPurchase.Shopkeeper || _hostPurchase.MerchantCart)
                return FinishHostBatch(State.Receipt(_mailPlayer, _hostPurchase.Token), _hostPurchase.Shopkeeper);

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
            if (!SaveHostPurchaseStage(PaymentStage.Applied, quantity > 0))
            {
                return HostPurchaseStatus.Blocked;
            }

            AcknowledgeHostPurchase();
            return receipt == null ? HostPurchaseStatus.Refunded : HostPurchaseStatus.Delivered;
        }

        private HostPurchaseStatus FinishHostBatch(TransactionReceipt receipt, bool shopkeeper)
        {
            string[] items = receipt == null ? _hostPurchase.Prefabs : receipt.Items;
            int[] amounts = receipt == null ? _hostPurchase.Amounts : receipt.Amounts;
            if (items == null || amounts == null || items.Length != amounts.Length ||
                (receipt != null && Protocol.ReadRequest(receipt.Kind) != (shopkeeper ? Request.Shopkeeper : Request.BuyCart)) ||
                (!shopkeeper && receipt != null &&
                    (receipt.Coins != (_hostPurchase.Amounts.Length == 0 ? 0 : _hostPurchase.Amounts[0]) ||
                     !ValidCartOutcome(items, amounts))))
            {
                BlockHostPurchase();
                return HostPurchaseStatus.Blocked;
            }
            if (shopkeeper ? !CanReceiveShopkeeper(items, amounts) : !CanDeliverCart(items))
                return HostPurchaseStatus.Pending;

            _hostPurchase.Status = PaymentStage.ApplyingOutcome;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
                return HostPurchaseStatus.Blocked;
            if (!DeliverPurchaseItems(items, amounts, shopkeeper))
            {
                BlockHostPurchase();
                return HostPurchaseStatus.Blocked;
            }
            if (!SaveHostPurchaseStage(PaymentStage.Applied, items.Length > 0))
                return HostPurchaseStatus.Blocked;
            AcknowledgeHostPurchase();
            if (shopkeeper && receipt?.ShopkeeperSales != null)
                ShowShopkeeperCollectionReceipt(receipt.Merchant, receipt.ShopkeeperSales, receipt.Coins,
                    receipt.ShopkeeperPreviouslyCollected, receipt.ShopkeeperRemainingCoins);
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
