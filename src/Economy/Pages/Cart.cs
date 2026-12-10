using ValeriusUI;
using static ValeriusUI.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private sealed class CartOrder
        {
            internal BuyListing Listing;
            internal int Quantity, UnitPrice;
        }

        private bool _cartActive;
        private bool _cartAwaiting;
        private long _cartRequestToken;
        private int _cartIndex;
        private long _cartTotal;
        private readonly List<CartOrder> _cartOrders = new List<CartOrder>();

        private List<CartOrder> SelectedCart(out long total)
        {
            var orders = new List<CartOrder>();
            ReadCart(orders, out _, out total);
            return orders;
        }

        // Reads cart totals without creating orders unless requested.
        private void ReadCart(List<CartOrder> orders, out int count, out long total)
        {
            count = 0;
            total = 0L;
            if (MenuState == null || string.IsNullOrEmpty(_merchant))
            {
                return;
            }

            int tier = MenuState.Tier(_merchant);
            BountySpec contract = null;
            bool readContract = false;
            foreach (BuyListing listing in MerchantBuyCatalog.Eligible(_merchant, tier, MenuState))
            {
                if (!_shopAmounts.TryGetValue(listing.Key, out int amount) || amount <= 0)
                {
                    continue;
                }

                if (!readContract)
                {
                    contract = MenuPurchaseContract(_merchant);
                    readContract = true;
                }
                if (MenuItemRequested(contract, listing.Prefab))
                {
                    continue;
                }

                int unit = MerchantBuyCatalog.DiscountedUnitPrice(listing, tier, MenuState);
                int stock = MenuState.AvailableStock(listing.Merchant, listing.Prefab, listing.BaseStock);
                int limit = StockLimit(stock, unit);
                if (limit <= 0)
                {
                    continue;
                }

                int quantity = Math.Min(amount, limit);
                count = checked(count + quantity);
                total += (long)unit * quantity;
                orders?.Add(new CartOrder { Listing = listing, Quantity = quantity, UnitPrice = unit });
            }
        }

        private Button _nativeCartReset;
        private Button _nativeCartConfirm;
        private bool CheckoutBusy => _cartActive || _cartAwaiting || _mailCartToken != 0;

        private void ResetCartSelection()
        {
            if (CheckoutBusy || _navigation.Has(MenuDialog.Cart) || GalleryActive)
            {
                return;
            }

            foreach (NativeStockRow row in _nativeStockRows)
            {
                _shopAmounts[row.Key] = 0;
            }

            RefreshShopStock(forceText: true);
        }

        private void RefreshCartFooter()
        {
            if (_nativeCartButton == null || MenuState == null)
            {
                return;
            }

            ReadCart(null, out int amount, out long cost);
            int balance = MenuInventoryAmount(Prefabs.Coins);
            if (amount > 0)
            {
                cost += Postage;
            }

            bool enabled = amount > 0 && cost > 0 && (MenuRestrictionsRemoved || cost <= balance) && cost <= int.MaxValue && !CheckoutBusy && !_navigation.Has(MenuDialog.Cart);
            SetNativeButtonState(_nativeCartButton, enabled);
            SetNativeButtonState(_nativeCartReset, amount > 0 && !CheckoutBusy && !_navigation.Has(MenuDialog.Cart));
            _nativeWallet?.Set(MenuRestrictionsRemoved ? balance : (long)balance - cost);
            if (_navigation.Has(MenuDialog.Cart))
            {
                RefreshPrimaryConfirm(_nativeCartConfirm, (MenuRestrictionsRemoved || _cartTotal + Postage <= balance) && !CheckoutBusy && CanPayPostage);
            }

            _nativeCartSummary?.Set(MenuRestrictionsRemoved ? 0 : cost);
        }

        private void OpenCartConfirmation()
        {
            if (CheckoutBusy || _navigation.Has(MenuDialog.Cart) || (RemoteClient && !NetworkReady))
            {
                return;
            }

            List<CartOrder> selected = SelectedCart(out long total);
            if (selected.Count == 0)
            {
                return;
            }

            if (total <= 0 || total > int.MaxValue)
            {
                BuyFeedback("Cart total is too large.");
                return;
            }
            if (!MenuRestrictionsRemoved && total + Postage > MenuInventoryAmount(Prefabs.Coins))
            {
                RefreshCartFooter();
                return;
            }
            foreach (CartOrder order in selected)
            {
                PurchaseStatus status = CheckPurchase(order.Listing, order.Quantity, out _);
                if (status != PurchaseStatus.Ready)
                {
                    BuyFeedback(PurchaseMessage(status));
                    return;
                }
            }
            GameObject coin = ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(Prefabs.Coins);
            ItemDrop drop = coin == null ? null : coin.GetComponent<ItemDrop>();
            if (!MenuRestrictionsRemoved && (drop == null || drop.m_itemData == null || Player.m_localPlayer == null ||
                CountLocal(Player.m_localPlayer.GetInventory(), drop.m_itemData.m_shared.m_name) < total))
            {
                RefreshCartFooter();
                return;
            }
            SetCartConfirmation(selected, total);
        }

        private void SetCartConfirmation(List<CartOrder> selected, long total)
        {
            _cartOrders.Clear();
            _cartOrders.AddRange(selected);
            _cartTotal = total;
            _navigation.Set(MenuDialog.Cart, selected.Count > 0);
        }

        private void BuildNativeCartConfirmation(Transform root)
        {
            bool affordable = MenuRestrictionsRemoved || _cartTotal + Postage <= MenuInventoryAmount(Prefabs.Coins);
            var changes = _cartOrders.Select(x => new KeyValuePair<string, long>(x.Listing.Prefab, x.Quantity)).ToList();
            changes.Add(new KeyValuePair<string, long>(Prefabs.Coins, MenuRestrictionsRemoved ? 0 : -_cartTotal));
            _nativeCartConfirm = NativeAccountingConfirmation(root, "Purchase", changes,
                () => _navigation.Set(MenuDialog.Cart, false), StartCartCheckout, affordable && !CheckoutBusy, includePostage: true);
        }

        private void StartCartCheckout()
        {
            if (GalleryActive || CheckoutBusy)
            {
                return;
            }

            _navigation.Set(MenuDialog.Cart, false);
            if (_cartOrders.Count == 0 || (!MenuRestrictionsRemoved && _cartTotal + Postage > MenuInventoryAmount(Prefabs.Coins)))
            {
                _nativeDirty = true;
                return;
            }
            if (MailMode)
            {
                StartMailCheckout();
                return;
            }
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

            _nativeDirty = true;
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
            _nativeDirty = true;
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
            _nativeDirty = true;
        }
    }
}
