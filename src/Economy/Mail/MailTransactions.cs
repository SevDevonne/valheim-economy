using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private static readonly int MinimumPostage = Tuning.Mail.MinimumPostage;
        private static readonly int PostagePerKilometre = Tuning.Mail.PostagePerKilometre;

        /// <summary>
        /// Validates postal quantities, prices, stock and the total payment.
        /// </summary>
        private bool TryMailCart(string merchant, long player, string[] names, int[] input, int fee,
            bool test, out CartOrder[] orders, out int total)
        {
            orders = null;
            total = 0;
            if (!CanQueueMail(player) || names.Length == 0 || names.Length > TransferLimits.MaximumItemTypes ||
                names.Distinct(StringComparer.Ordinal).Count() != names.Length || input.Length != names.Length * 2)
                return false;
            var cart = new List<CartOrder>();
            long price = fee;
            int tier = State.Tier(merchant);
            for (int i = 0; i < names.Length; i++)
            {
                BuyListing listing = MerchantBuyCatalog.Find(merchant, names[i]);
                int quantity = input[i * 2], expected = input[i * 2 + 1];
                if (listing == null || !MerchantBuyCatalog.IsRegistered(listing) || listing.BaseStock <= 0 ||
                    !MerchantBuyCatalog.IsUnlocked(listing, tier, State) ||
                    ItemRequestedByActiveCommission(merchant, player, names[i], test) || quantity <= 0 || quantity > TransferLimits.MaximumCartQuantity ||
                    State.AvailableStock(merchant, names[i], listing.BaseStock) < quantity)
                    return false;
                int unit = MerchantBuyCatalog.DiscountedUnitPrice(listing, tier, State);
                if (expected != unit)
                    return false;
                price += (long)quantity * unit;
                if (price > TransferLimits.MaximumItemAmount)
                    return false; // Existing inventory RPC amount limit.
                cart.Add(new CartOrder { Listing = listing, Quantity = quantity, UnitPrice = unit });
            }
            orders = cart.ToArray();
            total = (int)price;
            return true;
        }

        private void ReserveMailCart(IEnumerable<CartOrder> orders)
        {
            foreach (var order in orders)
                State.SetStock(order.Listing.Merchant, order.Listing.Prefab,
                    State.Stock(order.Listing.Merchant, order.Listing.Prefab, order.Listing.BaseStock) - order.Quantity);
        }

        private void CompleteMailCart(long player, IEnumerable<CartOrder> orders, int total, bool instant)
        {
            QueueMail(player, orders.Select(o => new RewardItemSpec { Prefab = o.Listing.Prefab, Amount = o.Quantity }), instant);
            if (!instant)
                State.RecordCoinSpend(total);
        }

        /// <summary>
        /// Submits a postal cart or processes it on the local host.
        /// </summary>
        private void StartMailCheckout()
        {
            if (_mailCartToken != 0 || _cartOrders.Count == 0 || _cartTotal + Postage > MenuInventoryAmount(Prefabs.Coins))
                return;
            string[] names = _cartOrders.Select(o => o.Listing.Prefab).ToArray();
            int[] amounts = _cartOrders.SelectMany(o => new[] { o.Quantity, o.UnitPrice }).ToArray();
            if (names.Length > TransferLimits.MaximumItemTypes || _cartTotal + Postage > TransferLimits.MaximumItemAmount)
            {
                BuyFeedback("Postal cart is too large. Split your order.");
                return;
            }
            if (RemoteClient)
            {
                if (!NetworkReady)
                    return;
                SendMerchantRequest(Request.MailCart, _merchant, string.Join("|", names), Postage, amounts);
                _mailCartToken = _requestSequence;
                _cartActive = true;
                return;
            }
            if (!ValidateLocalPostage(out int fee))
                return;
            long player = Player.m_localPlayer.GetPlayerID();
            if (!TryMailCart(_merchant, player, names, amounts, fee, TestModeActive, out var orders, out int total))
            {
                BuyFeedback("Cart or stock changed. Review purchase.");
                return;
            }
            PaymentResult payment = TakePayment(new[] { Prefabs.Coins }, new[] { total });
            if (payment != PaymentResult.Paid)
            {
                BuyFeedback(PaymentMessage(payment));
                return;
            }
            if (!TryPersist(() =>
            {
                ReserveMailCart(orders);
                CompleteMailCart(player, orders, total, TestModeActive);
            }))
            {
                BuyFeedback(ReturnPayment(new[] { Prefabs.Coins }, new[] { total }));
                return;
            }
            MailboxTerminal.Dispatch();
            FinishMailCheckout();
        }

        /// <summary>
        /// Clears the completed postal order and its selected quantities.
        /// </summary>
        private void FinishMailCheckout()
        {
            _mailCartToken = 0;
            foreach (CartOrder order in _cartOrders)
                _shopAmounts[order.Listing.Key] = 0;
            StopCartCheckout();
            _buyFeedback = _tradeMessage = null;
            _nativeDirty = true;
        }

        private static Rejection? QuotePostage(string merchant, Vector3 position, out float km, out int coins) =>
            MailLocations.QuotePostage(State, merchant, position, MinimumPostage, PostagePerKilometre, out km, out coins);

        private bool ValidateLocalPostage(out int fee)
        {
            fee = 0;
            if (!MailMode)
                return true;
            if (Player.m_localPlayer == null || QuotePostage(_merchant, Player.m_localPlayer.transform.position, out _, out fee).HasValue || fee != _mailFee)
            {
                BuyFeedback("Postage changed or merchant unavailable. Reopen mailbox.");
                return false;
            }
            return true;
        }

        private bool ValidatePostalRequest(ZNetPeer peer, string merchant, int quoted, out int fee)
        {
            fee = 0;
            return MailLocations.TryPeerPosition(peer, out var point) && !QuotePostage(merchant, point, out _, out fee).HasValue && fee == quoted;
        }

        /// <summary>
        /// Builds the payment quantities for a prepared merchant transaction.
        /// </summary>
        private static void TransactionPayment(PendingMerchantTransaction tx, out string[] names, out int[] amounts)
        {
            var payment = new Dictionary<string, int>(StringComparer.Ordinal);
            if (!tx.Free && tx.Kind != Request.MailCart)
                for (int i = 0; i < tx.Items.Length; i++)
                    if (tx.Amounts[i] > 0)
                        payment[tx.Items[i]] = tx.Amounts[i];
            int fee = tx.Kind == Request.MailCart ? tx.Coins : tx.Postage;
            if (fee > 0)
                payment[Prefabs.Coins] = (payment.TryGetValue(Prefabs.Coins, out int old) ? old : 0) + fee;
            names = payment.Keys.ToArray();
            amounts = names.Select(n => payment[n]).ToArray();
        }
    }
}
